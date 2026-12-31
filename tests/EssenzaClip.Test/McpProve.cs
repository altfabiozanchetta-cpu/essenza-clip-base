using System.Net;
using System.Net.Sockets;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Fase 2: Claude monta un video usando solo gli strumenti MCP, come farà davvero.</summary>
public class McpProve
{
    private static int PortaLibera()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var porta = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return porta;
    }

    private sealed class Prova : IAsyncDisposable
    {
        public Banco Banco = null!;
        public int Porta;
        private ServerMcp _server = null!;
        public McpClient Claude = null!;

        public static async Task<Prova> Crea()
        {
            _ = Campioni.Cartella;
            var p = new Prova { Banco = new Banco(Campioni.Copie), Porta = PortaLibera() };
            p._server = new ServerMcp(p.Banco, p.Porta);
            await p._server.AvviaAsync();
            p.Claude = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri($"http://127.0.0.1:{p.Porta}/mcp") }));
            return p;
        }

        public async Task<CallToolResult> Chiama(string nome, params (string, object?)[] argomenti) =>
            await Claude.CallToolAsync(nome, argomenti.ToDictionary(a => a.Item1, a => a.Item2), cancellationToken: TestContext.Current.CancellationToken);

        public async Task<string> Testo(string nome, params (string, object?)[] argomenti) =>
            string.Join("\n", (await Chiama(nome, argomenti)).Content.OfType<TextContentBlock>().Select(t => t.Text));

        public async ValueTask DisposeAsync()
        {
            await Claude.DisposeAsync();
            _server.FermaInSottofondo();
            Banco.Dispose();
        }
    }

    /// <summary>Una cartella con tre clip numerate, anche «10» dopo «2», e un file che non c'entra.</summary>
    private static string CartellaClip()
    {
        var c = Campioni.File("clip da montare");
        if (Directory.Exists(c)) return c;
        var provvisoria = Directory.CreateDirectory(c + " " + Guid.NewGuid().ToString("N")).FullName;
        string[] nomi = ["clip 1.mp4", "clip 2.mp4", "clip 10.mp4"];
        SKColor[] colori = [new(160, 50, 50), new(50, 140, 60), new(50, 60, 170)];
        for (var i = 0; i < 3; i++) File.Copy(Campioni.Video($"mcp{i}.mp4", 640, 360, 30, 180, colori[i], audio: Campioni.Bip("bip-mcp.wav", 6, "-c:a", "pcm_s16le")), Path.Combine(provvisoria, nomi[i]));
        File.WriteAllText(Path.Combine(provvisoria, "appunti.txt"), "niente");
        Directory.Move(provvisoria, c);
        return c;
    }

    [Fact]
    public async Task LaPrimaFraseDiUtente()
    {
        // «Assembla tutte le clip nella cartella X, tra loro metti una dissolvenza incrociata, togli l'audio
        //  e sostituiscilo con un altro mp3 adattando i tempi.»
        await using var t = await Prova.Crea();
        var mp3 = Campioni.Nota("canzone.mp3", 12);
        var risposta = await t.Testo("montaggio_assembla", ("clip", new[] { CartellaClip() }), ("musica", mp3), ("dissolvenza", 1.0), ("togli_audio", true), ("logo", "anello"));
        Assert.Contains("3 clip", risposta);
        Assert.DoesNotContain("ERRORE", risposta);

        var p = t.Banco.Montaggio.Progetto;
        Assert.Equal(["clip 1.mp4", "clip 2.mp4", "clip 10.mp4"], p.Video.Select(c => p.Materiale(c.Materiale).NomeFile));
        Assert.All(p.Video, c => Assert.True(c.Muta));
        Assert.Equal([0, 30, 30], new LineaTempo(p).Tratti.Select(x => x.Dissolvenza));
        Assert.Equal(p.Audio[0].Durata, new LineaTempo(p).DurataVideo);
        Assert.Single(p.Grafica);

        var foglio = await t.Chiama("anteprima_foglio", ("quanti", 12));
        var immagine = Assert.Single(foglio.Content.OfType<ImageContentBlock>());
        File.WriteAllBytes(Campioni.Foto("fase2-foglio.jpg"), immagine.DecodedData.ToArray());
        using (var b = SKBitmap.Decode(immagine.DecodedData.ToArray())) Assert.InRange(b.Width, 600, Foglio.LarghezzaMassima);
        Assert.Contains("2 fotogrammi", string.Join("", (await t.Chiama("anteprima_foglio", ("punti", "dissolvenze"))).Content.OfType<TextContentBlock>().Select(x => x.Text)));

        var uscita = Path.Combine(Campioni.File("uscita mcp"), "video.mp4");
        Assert.Contains("partita", await t.Testo("esporta", ("file", uscita), ("qualita", "veloce")));
        Assert.Contains("FINITA", await t.Testo("esporta_stato", ("aspetta", 50)));
        var m = InfoMedia.Leggi(uscita);
        Assert.Equal((1920, 1080, p.Audio[0].Durata), (m.Larghezza, m.Altezza, m.Fotogrammi(30)));

        // Si può annullare tutto in un colpo.
        Assert.Contains("Assembla 3 clip", await t.Testo("annulla"));
        Assert.Empty(t.Banco.Montaggio.Progetto.Video);
    }

    [Fact]
    public async Task ClipCorteSiFermaENonToccaIlProgettoAperto()
    {
        await using var t = await Prova.Crea();
        await t.Testo("progetto_crea", ("nome", "Lavoro aperto"));
        var lunga = Campioni.Nota("lunga.mp3", 40);
        var r = await t.Testo("montaggio_assembla", ("clip", new[] { CartellaClip() }), ("musica", lunga));
        Assert.StartsWith("FERMO", r);
        Assert.Contains("ripetere le clip", r);
        Assert.Equal("Lavoro aperto", t.Banco.Montaggio.Progetto.Nome);

        Assert.DoesNotContain("FERMO", await t.Testo("montaggio_assembla", ("clip", new[] { CartellaClip() }), ("musica", lunga), ("se_corte", "ripeti")));
        Assert.Equal(t.Banco.Montaggio.Progetto.Audio[0].Durata, new LineaTempo(t.Banco.Montaggio.Progetto).DurataVideo);
    }

    [Fact]
    public async Task UnMontaggioPassoPasso()
    {
        await using var t = await Prova.Crea();
        await t.Testo("progetto_crea", ("nome", "A mano"), ("formato", "1:1"));
        Assert.Contains("clip 10.mp4", await t.Testo("materiali_importa", ("percorsi", new[] { CartellaClip(), Campioni.Nota("nota.wav", 12) })));
        Assert.Contains("v", await t.Testo("clip_aggiungi", ("materiale", "m1")));
        await t.Testo("clip_aggiungi", ("materiale", "m2"), ("inizio", 1.0), ("durata", 2.0));
        var p = t.Banco.Montaggio.Progetto;
        Assert.Equal((30, 60), (p.Video[1].Inizio, p.Video[1].Durata));
        await t.Testo("clip_dividi", ("id", p.Video[0].Id), ("secondo", 2.0));
        await t.Testo("clip_sposta", ("id", p.Video[1].Id), ("posizione", 0));
        await t.Testo("audio_clip", ("muta", true));
        await t.Testo("audio_aggiungi", ("materiale", "m4"), ("durata", 6.0), ("uscita", 1.0));
        await t.Testo("tempi_adatta");
        await t.Testo("logo_metti", ("posizione", "alto_destra"));
        p = t.Banco.Montaggio.Progetto;
        Assert.Equal(3, p.Video.Count);
        Assert.Equal(180, new LineaTempo(p).DurataVideo);
        Assert.Equal(Angolo.AltoDestra, p.Grafica[0].Posizione);
        await t.Testo("logo_metti", ("file", "Anello doppio"));
        p = t.Banco.Montaggio.Progetto;
        Assert.Equal("anello-doppio.png", p.Materiale(p.Grafica[1].Materiale).NomeFile);

        // Il logo di un'altra persona: si carica, si chiama per nome, si toglie dall'elenco.
        var mio = LoghiProve.Immagine("logo-mcp.png", new SKColor(40, 90, 200), pieno: true);
        Assert.Contains("non è trasparente", await t.Testo("logo_carica", ("file", mio), ("nome", "Prova MCP")));
        await t.Testo("logo_metti", ("file", "prova mcp"));
        p = t.Banco.Montaggio.Progetto;
        Assert.NotEqual(mio, p.Materiale(p.Grafica[2].Materiale).Percorso);
        Assert.Contains("predefinito", await t.Testo("loghi_elenco"));
        Assert.DoesNotContain("Prova MCP", await t.Testo("logo_cambia", ("nome", "Prova MCP"), ("azione", "togli")));
        Assert.StartsWith("ERRORE", await t.Testo("logo_metti", ("file", "Prova MCP")));

        // Al contrario, partendo piano: quello che non si scrive resta com'è.
        await t.Testo("clip_velocita", ("id", p.Video[0].Id), ("al_contrario", true));
        Assert.Contains("al contrario", await t.Testo("clip_velocita", ("id", p.Video[0].Id), ("accelerazione", 0.65)) + await t.Testo("progetto_stato"));
        Assert.Equal((1, true, 0.65), (t.Banco.Montaggio.Progetto.Video[0].Velocita, t.Banco.Montaggio.Progetto.Video[0].AlContrario, t.Banco.Montaggio.Progetto.Video[0].Accelerazione));
        p = t.Banco.Montaggio.Progetto;

        // Super still: la sagoma la prima volta, poi un ritocco alla volta.
        await t.Testo("super_still", ("id", p.Video[0].Id), ("sagoma", new[] { new[] { 0.3, 0.2 }, [0.6, 0.2], [0.6, 1], [0.3, 1] }), ("istante", 0.5));
        await t.Testo("super_still", ("id", p.Video[0].Id), ("fermo", "sfondo"));
        var still = t.Banco.Montaggio.Progetto.Video[0].Still!;
        Assert.Equal((15, true, 4), (still.Istante, still.SfondoFermo, still.Sagoma.Count));
        Assert.True(still.Sagoma[2].Y > 1);
        Assert.Contains("super still: fermo lo sfondo", await t.Testo("progetto_stato"));
        await t.Testo("super_still", ("id", p.Video[0].Id), ("togli", true));
        p = t.Banco.Montaggio.Progetto;

        // Gli errori tornano in parole semplici e non cambiano nulla.
        Assert.StartsWith("ERRORE", await t.Testo("clip_togli", ("id", new[] { p.Video[0].Id, "v99" })));
        Assert.StartsWith("ERRORE", await t.Testo("clip_inquadra", ("modo", "storto")));
        Assert.StartsWith("ERRORE", await t.Testo("esporta", ("file", "video.mp4")));
        Assert.True((await t.Chiama("materiale_fotogrammi", ("materiale", "m4"))).IsError);
        Assert.Same(p, t.Banco.Montaggio.Progetto);
        Assert.Contains("Claude", await t.Testo("registro_leggi"));

        var file = Campioni.File("a mano.eclip");
        Assert.Contains(file, await t.Testo("progetto_salva", ("file", file)));
        await t.Testo("progetto_crea", ("nome", "Altro"));
        Assert.Contains("«A mano»", await t.Testo("progetto_apri", ("file", file)));
    }

    [Fact]
    public async Task ClaudeScriveSulVideo()
    {
        await using var t = await Prova.Crea();
        await t.Testo("montaggio_assembla", ("clip", new[] { CartellaClip() }), ("logo", "anello"));
        Progetto P() => t.Banco.Montaggio.Progetto;

        Assert.Contains("Nuovi id: t", await t.Testo("testo_aggiungi", ("testo", "Sera d'inverno"), ("da", 0.5), ("durata", 3.0), ("aspetto", new { colore = "#E0A83A", posto = "alto" })));
        var titolo = P().Testi[0];
        Assert.Equal(("#E0A83A", Ancora.Alto, 15, 90), (titolo.Aspetto.Colore, titolo.Aspetto.Ancora, titolo.Da, titolo.Durata));
        Assert.Equal("Georgia", titolo.Aspetto.Carattere); // il resto viene dallo stile

        // Uno stile solo di questa prova: quelli salvati li vedono anche le altre prove.
        await t.Testo("stile_imposta", ("nome", "Coro di prova"), ("aspetto", new { grandezza = 0.05, posto = "basso" }));
        Assert.DoesNotContain("ERRORE", await t.Testo("testi_incolla", ("stile", "coro di prova"), ("testo", "[Verse]\nCade la neve\nsopra i tetti\n\ne la luce resta accesa"), ("da", 4.0)));
        Assert.Equal(["Cade la neve", "sopra i tetti", "e la luce resta accesa"], P().Testi.Skip(1).Select(x => x.Testo));
        Assert.StartsWith("ERRORE", await t.Testo("testi_traduzione", ("righe", new[] { "solo una" })));
        await t.Testo("testi_traduzione", ("righe", new[] { "Snow is falling", "over the roofs", "and the light stays on" }), ("originali", P().Testi.Skip(1).Select(x => x.Id).ToArray()));
        Assert.Equal(7, P().Testi.Count);
        Assert.Equal(P().Testi[2].Da, P().Testi[5].Da);

        await t.Testo("testi_tempi", ("tempi", new[] { new { id = P().Testi[1].Id, da = 5.0, durata = 2.0 } }));
        Assert.Equal((150, 60), (P().Testi[1].Da, P().Testi[1].Durata));
        var prima = P().Testi[1].Da;
        await t.Testo("testi_sposta", ("secondi", -1.0));
        Assert.Equal(0, P().Testi[0].Da); // si ferma all'inizio, tutti insieme
        Assert.Equal(prima - 15, P().Testi[1].Da);

        // Cambiare lo stile cambia tutti i testi che lo usano.
        Assert.DoesNotContain("ERRORE", await t.Testo("stile_imposta", ("nome", "Coro di prova"), ("aspetto", new { grandezza = 0.07 })));
        Assert.All(P().Testi.Where(x => x.Stile == "Coro di prova"), x => Assert.Equal(0.07, x.Aspetto.Grandezza));
        Assert.Contains("Coro di prova", await t.Testo("stili_elenco"));
        Assert.True(StiliTesto.Dimentica("Coro di prova")); // era stato salvato per gli altri progetti

        await t.Testo("clip_movimento", ("tipo", "alterna"));
        Assert.Equal([TipoMovimento.Avvicina, TipoMovimento.Allontana, TipoMovimento.Avvicina], P().Video.Select(c => c.Movimento.Tipo));
        await t.Testo("grafica_modifica", ("id", P().Grafica[0].Id), ("posizione", "alto_destra"), ("durata", 2.0));
        Assert.Equal((Angolo.AltoDestra, 60), (P().Grafica[0].Posizione, P().Grafica[0].Durata));

        var stato = await t.Testo("progetto_stato");
        Assert.Contains("Sera d'inverno", stato);
        Assert.Contains("si avvicina", stato);
        Assert.Single((await t.Chiama("anteprima_foglio", ("punti", "testi"))).Content.OfType<ImageContentBlock>());

        var ora = P();
        Assert.Contains("non è installato", await t.Testo("testo_modifica", ("id", new[] { ora.Testi[0].Id }), ("aspetto", new { carattere = "Carattere Inventato" })));
        Assert.StartsWith("ERRORE", await t.Testo("testo_modifica", ("id", new[] { "t999" }), ("testo", "x")));
        Assert.Same(ora, P());
        await t.Testo("testo_togli", ("id", ora.Testi.Select(x => x.Id).ToArray()));
        Assert.Empty(P().Testi);
    }

    [Fact]
    public async Task ClaudeFaIlCopione()
    {
        await using var t = await Prova.Crea();
        Progetto P() => t.Banco.Montaggio.Progetto;
        await t.Testo("progetto_crea", ("nome", "Copione"));
        await t.Testo("materiali_importa", ("percorsi", new[] { Campioni.Nota("copione-mcp.wav", 24) }));
        await t.Testo("audio_aggiungi", ("materiale", "m1"));
        Assert.Contains("non ha ancora", await t.Testo("copione_leggi"));
        await t.Testo("testi_incolla", ("testo", "[00:05.00]cade la neve\n[00:07.00]sopra i tetti\n[00:15.00]torna la luce\n[00:17.00]sopra il mare"));
        var proposta = await t.Testo("copione_proponi", ("testo", "[Verse]\ncade la neve\nsopra i tetti\n\n[Chorus]\ntorna la luce\nsopra il mare"));
        Assert.Contains("Ritornello", proposta);
        Assert.Contains("versi: torna la luce / sopra il mare", proposta);
        Assert.StartsWith("ERRORE", await t.Testo("copione_proponi"));

        var s = P().Copione!.Scene;
        await t.Testo("copione_scheda", ("testo", "Acquerello, luce fredda."));
        await t.Testo("scena_modifica", ("scene", new object[] { new { id = s[0].Id, cosa_si_vede = "Un paese vuoto" }, new { id = s[1].Id, titolo = "Neve", cosa_si_vede = "Tetti bianchi" } }));
        Assert.Equal(["Un paese vuoto", "Tetti bianchi"], P().Copione!.Scene.Take(2).Select(x => x.CosaSiVede));
        await t.Testo("annulla"); // tutte le scene scritte insieme sono un passo solo
        Assert.All(P().Copione!.Scene, x => Assert.Equal("", x.CosaSiVede));
        await t.Testo("ripeti");

        Assert.StartsWith("ERRORE", await t.Testo("storyboard_monta"));
        Assert.Contains("Nuovi id: r", await t.Testo("ripresa_metti", ("id", s[0].Id), ("immagine", Campioni.LogoDiProva), ("movimento", "avvicina")));
        var r = P().Copione!.Scene[0].Riprese[0];
        Assert.Equal(("anello.png", TipoMovimento.Avvicina), (P().Materiale(r.Materiale!).NomeFile, r.Movimento.Tipo));
        await t.Testo("ripresa_metti", ("id", r.Id), ("nota", "da lontano"));
        // Una clip al posto dell'immagine: se è corta, la risposta lo dice.
        var clip = await t.Testo("ripresa_metti", ("id", r.Id), ("immagine", Campioni.Video("copione-mcp.mp4", 640, 360, 30, 60)), ("inizio", 0.5));
        Assert.Contains("resta ferma", clip);
        Assert.Equal(15, P().Copione!.Scene[0].Riprese[0].Inizio);
        await t.Testo("ripresa_metti", ("id", r.Id), ("immagine", r.Materiale));
        Assert.Equal("da lontano", P().Copione!.Scene[0].Riprese[0].Nota);
        var foglio = await t.Chiama("anteprima_foglio", ("punti", "scene"));
        Assert.Single(foglio.Content.OfType<ImageContentBlock>());
        Assert.Single((await t.Chiama("anteprima_fotogramma", ("secondo", 8.0), ("storyboard", true))).Content.OfType<ImageContentBlock>());

        // Il confine fra due riprese, al fotogramma.
        await t.Testo("ripresa_metti", ("id", s[0].Id), ("immagine", r.Materiale));
        var seconda = P().Copione!.Scene[0].Riprese[1].Id;
        Assert.Contains("Fatto", await t.Testo("ripresa_confine", ("id", seconda), ("secondo", 1.5)));
        Assert.Equal(45, Storyboard.Quadri(P())[1].Da);
        Assert.StartsWith("ERRORE", await t.Testo("ripresa_confine", ("id", seconda), ("secondo", 0.1)));
        await t.Testo("riprese_uguali", ("scena", s[0].Id));
        Assert.Null(P().Copione!.Scene[0].Riprese[1].Da);
        await t.Testo("ripresa_togli", ("id", seconda));

        // Un'altra versione da confrontare: il file si importa nello stesso passo.
        await t.Testo("alternativa_metti", ("ripresa", r.Id), ("immagine", Campioni.Video("copione-mcp-alt.mp4", 640, 360, 30, 240)), ("nota", "di notte"));
        var alternativa = P().Copione!.Scene[0].Riprese[0].Alternative.Single().Ripresa;
        await t.Testo("alternativa_accendi", ("id", alternativa.Id));
        Assert.Contains("ACCESA", await t.Testo("copione_leggi"));
        Assert.Contains("alternativa", await t.Testo("storyboard_monta"));
        await t.Testo("alternativa_scambia", ("id", alternativa.Id));
        Assert.Equal(alternativa.Materiale, P().Copione!.Scene[0].Riprese[0].Materiale);
        await t.Testo("alternativa_scambia", ("id", alternativa.Id));
        Assert.Contains("Fatto", await t.Testo("ripresa_togli", ("id", alternativa.Id)));
        Assert.Empty(P().Copione!.Scene[0].Riprese[0].Alternative);

        await t.Testo("scena_dividi", ("secondo", 20.0));
        Assert.Contains(P().Copione!.Scene, x => x.Da == 600);
        await t.Testo("scena_unisci", ("id", s[^1].Id));
        await t.Testo("scena_confine", ("id", s[1].Id), ("secondo", 4.0));
        Assert.Equal(120, P().Copione!.Scene[1].Da);
        await t.Testo("scena_scambia", ("id", s[0].Id), ("altra", s[1].Id));
        Assert.Equal("Tetti bianchi", P().Copione!.Scene[0].CosaSiVede);
        foreach (var x in P().Copione!.Scene.Where(x => x.Riprese.Count == 0)) await t.Testo("ripresa_metti", ("id", x.Id), ("immagine", r.Materiale));
        var entra = P().Copione!.Scene[1].Riprese[0].Id;
        await t.Testo("transizione_imposta", ("tipo", "nero"), ("secondi", 0.4), ("colore", "#0A1222"));
        await t.Testo("transizione_imposta", ("tipo", "scivola"), ("id", entra), ("verso", "sinistra"), ("secondi", 0.2));
        Assert.Contains("entra con scivola verso sinistra 0,2 s", await t.Testo("copione_leggi"));
        Assert.StartsWith("ERRORE", await t.Testo("transizione_imposta", ("tipo", "cubo")));
        Assert.Contains("Fatto", await t.Testo("storyboard_monta"));
        Assert.Contains("dal nero #0A1222 0,4 s", await t.Testo("progetto_stato"));
        Assert.Equal((TipoTransizione.Scivola, Verso.Sinistra, 6), (P().Video[1].Transizione.Tipo, P().Video[1].Transizione.Verso, P().Video[1].Dissolvenza));
        await t.Testo("dissolvenza_imposta", ("secondi", 0.0), ("id", P().Video[1].Id));
        Assert.Equal(720, new LineaTempo(P()).DurataVideo);
        Assert.Contains("sì dell'utente", await t.Testo("storyboard_monta"));
        await t.Testo("testi_guida", ("guida", true));
        Assert.Contains("solo da guida", await t.Testo("progetto_stato"));
        await t.Testo("ripresa_togli", ("id", r.Id));
        Assert.DoesNotContain(P().Copione!.Scene, x => x.Riprese.Any(y => y.Id == r.Id));
        await t.Testo("copione_togli");
        Assert.Null(P().Copione);
    }

    [Fact]
    public async Task EsportazioneSiFermaSenzaLasciarePezzi()
    {
        await using var t = await Prova.Crea();
        await t.Testo("montaggio_assembla", ("clip", new[] { CartellaClip() }));
        var cartella = Campioni.File("uscita fermata");
        await t.Testo("esporta", ("file", Path.Combine(cartella, "x.mp4")));
        Assert.StartsWith("ERRORE", await t.Testo("esporta", ("file", Path.Combine(cartella, "y.mp4")))); // una alla volta
        Assert.Contains("Annullata", await t.Testo("esporta_annulla"));
        Assert.Empty(Directory.GetFileSystemEntries(cartella));
    }

    [Fact]
    public async Task SoloQuestoPcPuoEntrare()
    {
        await using var t = await Prova.Crea();
        using var http = new HttpClient();
        var r = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{t.Porta}/") { Headers = { Host = "sito-cattivo.example" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(r, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task VolumeDiYouTube()
    {
        // Una nota piena sta a circa −3 dB di picco e −21 LUFS con la sorgente di ffmpeg: va alzata, ma senza passare −1 dB.
        var p = Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, Campioni.Video("piccolo.mp4", 320, 180, 30, 60), Campioni.Nota("nota.wav", 12))
            .Fai(new AggiungiClip("m1"), new AggiungiAudio("m2", Durata: 60));
        var stop = TestContext.Current.CancellationToken;
        var f = await Esportatore.Esporta(p, Campioni.File("volume.mp4"), Campioni.Copie, stop: stop, volumeYouTube: true);
        Assert.InRange(Esportatore.Guadagno(f, "", stop), -0.7, 0.7); // già a posto: non c'è altro da alzare
    }

    [Fact]
    public void FormatoDaSoloELogoNeiVerticali()
    {
        static Materiale M(int l, int a) => new() { Id = "", Tipo = TipoMateriale.Video, Percorso = $@"C:\finto\{l}x{a}.mp4", Durata = 5, Larghezza = l, Altezza = a };
        Assert.Equal((1080, 1920), (Assembla.FormatoDi([M(1080, 1920), M(720, 1280), M(1920, 1080)]).Larghezza, 1920));
        Assert.Equal(1920, Assembla.FormatoDi([M(1080, 1920), M(1920, 1080)]).Larghezza);
        Assert.Equal((1080, 1080), (Assembla.FormatoDi([M(1080, 1080)]).Larghezza, Assembla.FormatoDi([M(1080, 1080)]).Altezza));
        // Stessa grandezza del logo, in punti, in orizzontale e in verticale.
        Assert.Equal(0.12 * 1080, Assembla.LogoPer(new Progetto { Larghezza = 1080, Altezza = 1920 }, "m1").Altezza * 1920, 3);
    }

    [Fact]
    public async Task UnaClipInTrasparenza()
    {
        await using var t = await Prova.Crea();
        await t.Testo("montaggio_assembla", ("clip", new[] { CartellaClip() }), ("musica", Campioni.Nota("canzone.mp3", 12)), ("dissolvenza", 0.0));
        await t.Testo("materiali_importa", ("percorsi", new[] { Campioni.Video("trasp-canta.mp4", 640, 360, 30, 120, new SKColor(200, 60, 60)) }));
        ClipTrasparente Sola() => Assert.Single(t.Banco.Montaggio.Progetto.Trasparenze);
        var canta = t.Banco.Montaggio.Progetto.Materiali[^1].Id;

        // Prima il segnaposto: lo dice che nel video non si vede.
        var r = await t.Testo("trasparenza_metti", ("da", 2.0), ("durata", 3.0), ("forma", "rettangolo"), ("x", 0.3), ("opacita", 0.6), ("morbidezza", 0.05));
        Assert.Contains($"Nuovi id: {Sola().Id}", r);
        Assert.Contains("Attenzione", r);
        Assert.Contains("segnaposto", await t.Testo("esporta", ("file", Path.Combine(Campioni.File("uscita trasparenza"), "video.mp4")), ("qualita", "veloce")));
        await t.Testo("esporta_annulla");
        var prima = Sola();
        Assert.Equal((60, 90, FormaTrasparente.Rettangolo, false), (prima.Da, prima.Durata, prima.Forma, prima.TogliNero));

        // Poi la clip al suo posto: le regolazioni restano.
        r = await t.Testo("trasparenza_modifica", ("id", prima.Id), ("materiale", canta), ("inizio", 0.5));
        Assert.DoesNotContain("Attenzione", r);
        Assert.Equal(prima with { Materiale = canta, Inizio = 15 }, Sola());

        // A tempo: comincia prima, la stessa immagine resta sullo stesso punto della canzone. Più di così il file non ha.
        await t.Testo("trasparenza_modifica", ("id", prima.Id), ("da", 1.6), ("a_tempo", true));
        Assert.Equal((48, 102, 3), (Sola().Da, Sola().Durata, Sola().Inizio));
        Assert.Contains("al più presto al secondo 1,5", await t.Testo("trasparenza_modifica", ("id", prima.Id), ("da", 1.0), ("a_tempo", true)));
        await t.Testo("trasparenza_modifica", ("id", prima.Id), ("zoom", 1.5), ("centro_y", 0.3), ("uscita", 0.5));
        Assert.Equal((1.5, 0.3, 15), (Sola().Inquadratura.Zoom, Sola().Inquadratura.CentroY, Sola().Uscita));

        Assert.StartsWith("ERRORE", await t.Testo("trasparenza_metti", ("da", 3.0), ("materiale", canta))); // una sola per volta
        Assert.StartsWith("ERRORE", await t.Testo("trasparenza_modifica", ("id", prima.Id), ("forma", "stella")));
        Assert.Contains("1 fotogrammi", string.Join("", (await t.Chiama("anteprima_foglio", ("punti", "trasparenze"))).Content.OfType<TextContentBlock>().Select(x => x.Text)));
        Assert.Contains("ingrandita 1,5", await t.Testo("progetto_stato"));

        await t.Testo("trasparenza_togli", ("id", prima.Id));
        Assert.Empty(t.Banco.Montaggio.Progetto.Trasparenze);
        await t.Testo("annulla");
        Assert.Equal(canta, Sola().Materiale);
    }
}

/// <summary>Claude Code vero, con l'abbonamento dell'utente: parte solo con ESSENZA_PROVA_CLAUDE=1.</summary>
public class ClaudeVeroProve
{
    [Fact]
    public async Task ClaudeVeroCapisceQuestaClipELaCambia()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ESSENZA_PROVA_CLAUDE") == "1", "Prova con Claude Code vero: ESSENZA_PROVA_CLAUDE=1");
        _ = Campioni.Cartella;
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var porta = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        using var banco = new Banco(Campioni.Copie);
        var p = Campioni.Importa(new Progetto { Nome = "Prova" }, Campioni.Video("vero-rosso.mp4", 640, 360, 30, 150, new SKColor(170, 50, 50)), Campioni.Video("vero-blu.mp4", 640, 360, 30, 150, new SKColor(50, 50, 170)))
            .Fai(new AggiungiClip("m1"), new AggiungiClip("m2"));
        banco.Usa(new Montaggio(p));
        var server = new ServerMcp(banco, porta);
        await server.AvviaAsync();
        try
        {
            var claude = new EssenzaClip.Motore.Claude.ClaudeCodice(EssenzaClip.Motore.Claude.ClaudeCodice.Trova(null)!);
            var blu = p.Video[1].Id;
            var pezzi = 0;
            var r = await claude.ChiediAsync(new("Togli questa clip.", $"La riga d'ambra è al secondo 1.\nHa scelto: {blu}.", porta, Modello: "haiku"), _ => pezzi++, TestContext.Current.CancellationToken);
            Assert.False(r.Errore, r.Testo);
            Assert.Equal(p.Video[0].Id, Assert.Single(banco.Montaggio.Progetto.Video).Id);
            Assert.True(pezzi > 0);
            // La conversazione continua: si ricorda di cosa si parlava.
            r = await claude.ChiediAsync(new("Ho cambiato idea, rimettila.", "Non ha scelto niente.", porta, r.Sessione, "haiku"), _ => { }, TestContext.Current.CancellationToken);
            Assert.False(r.Errore, r.Testo);
            Assert.Equal(2, banco.Montaggio.Progetto.Video.Count);
            TestContext.Current.TestOutputHelper?.WriteLine(r.Testo);
        }
        finally { server.FermaInSottofondo(); }
    }
}
