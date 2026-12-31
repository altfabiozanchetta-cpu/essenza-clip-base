using System.Text.Json;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Claude;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Fase 5: Claude dentro il programma e il pacchetto per YouTube.</summary>
public class ClaudeProve
{
    [Fact]
    public void ClaudeNelPannelloHaSoloGliStrumentiDelProgramma()
    {
        var r = new RichiestaClaude("Accorcia questa clip", "Ha scelto: v3.", 7799, "sessione-1", "sonnet");
        var a = ClaudeCodice.Argomenti(r);
        Assert.Equal("", a[a.IndexOf("--tools") + 1]); // né file né comandi del PC
        Assert.Contains("--strict-mcp-config", a);
        Assert.Equal("mcp__essenza-clip", a[a.IndexOf("--allowedTools") + 1]);
        using var server = JsonDocument.Parse(a[a.IndexOf("--mcp-config") + 1]);
        Assert.Equal("http://127.0.0.1:7799/mcp", server.RootElement.GetProperty("mcpServers").GetProperty("essenza-clip").GetProperty("url").GetString());
        Assert.Equal("sessione-1", a[a.IndexOf("--resume") + 1]);
        Assert.Equal("sonnet", a[a.IndexOf("--model") + 1]);

        using var m = JsonDocument.Parse(ClaudeCodice.Messaggio(r));
        var testo = m.RootElement.GetProperty("message").GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.StartsWith("Accorcia questa clip", testo);
        Assert.Contains("<finestra>\nHa scelto: v3.\n</finestra>", testo);
    }

    [Fact]
    public void LaRispostaArrivaAPezziEOgniPezzoDopoUnAzioneVaACapo()
    {
        var pezzi = new List<string>();
        var l = new ClaudeCodice.LetturaFlusso(pezzi.Add);
        l.Riga("""{"type":"system","session_id":"abc"}""");
        l.Riga("""{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"text","text":""}}}""");
        l.Riga("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Guardo."}}}""");
        l.Riga("""{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"tool_use","name":"mcp__essenza-clip__progetto_stato"}}}""");
        l.Riga("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"input_json_delta","partial_json":"{}"}}}""");
        l.Riga("""{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"text","text":""}}}""");
        l.Riga("""{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Fatto."}}}""");
        l.Riga("non json");
        l.Riga("{rotto");
        l.Riga("""{"type":"result","is_error":false,"result":"Fatto."}""");
        Assert.Equal(["Guardo.", "\n\n", "Fatto."], pezzi);
        Assert.Equal(new RispostaClaude("Guardo.\n\nFatto.", "abc", false), l.Risultato);

        var errore = new ClaudeCodice.LetturaFlusso(_ => { });
        errore.Riga("""{"type":"result","is_error":true,"result":"Limite raggiunto"}""");
        Assert.Equal(new RispostaClaude("Limite raggiunto", null, true), errore.Risultato);
    }

    [Fact]
    public void SiAnnullaTuttaUnaRichiestaInsieme()
    {
        _ = Campioni.Cartella;
        using var m = new Montaggio();
        m.Esegui(new Rinomina("Lavoro mio"));
        var punto = m.Progetto;
        Assert.Equal(0, m.PassiDa(punto));
        m.Esegui(new Rinomina("uno"), "Claude");
        m.Esegui(new Rinomina("due"), "Claude");
        Assert.Equal(2, m.PassiDa(punto));
        Assert.Equal(2, m.AnnullaFino(punto));
        Assert.Equal("Lavoro mio", m.Progetto.Nome);
        Assert.Equal(0, m.AnnullaFino(punto)); // non si va oltre: il lavoro dell'utente resta
        Assert.Equal("Lavoro mio", m.Progetto.Nome);
        m.Ripeti();
        m.Ripeti();
        Assert.Equal("due", m.Progetto.Nome);
    }

    [Theory]
    [InlineData("", "d", "a", "Manca il titolo")]
    [InlineData("Notte <live>", "d", "a", "segni < e >")]
    [InlineData("Luna", "d", "il filo, Arianna", "virgola")]
    public void IlPacchettoRispettaYouTube(string titolo, string descrizione, string tag, string errore) =>
        Assert.Contains(errore, Assert.Throws<ErroreMontaggio>(new PaccoYouTube(titolo, descrizione, [tag]).Controlla).Message);

    [Fact]
    public void ILimitiDiLunghezza()
    {
        new PaccoYouTube(new string('a', 100), new string('b', 5000), [new string('c', 500)]).Controlla();
        new PaccoYouTube("Perché sì © 2026 🌙", "È così – «davvero»…", ["canzone d'autore"]).Controlla();
        Assert.Contains("100", Assert.Throws<ErroreMontaggio>(new PaccoYouTube(new string('a', 101), "", []).Controlla).Message);
        Assert.Contains("5000", Assert.Throws<ErroreMontaggio>(new PaccoYouTube("a", new string('à', 2501), []).Controlla).Message);
        Assert.Contains("500", Assert.Throws<ErroreMontaggio>(new PaccoYouTube("a", "", [new string('c', 499)  + " "]).Controlla).Message);
    }

    [Fact]
    public async Task IlPacchettoEsportaUnaVoltaSola()
    {
        var cartella = Directory.CreateDirectory(Campioni.File("youtube " + Guid.NewGuid().ToString("N"))).FullName;
        using var banco = new Banco(Campioni.Copie);
        var p = Campioni.Importa(new Progetto { Nome = "Fiori" }, Campioni.Video("youtube-rosso.mp4", 640, 360, 30, 90, new SKColor(170, 50, 50))).Fai(new AggiungiClip("m1", null, 0, 60));
        banco.Usa(new Montaggio(p));
        banco.Montaggio.SalvaCome(Path.Combine(cartella, "Fiori.eclip"));
        var dati = new PaccoYouTube("Fiori di luna", "Una canzone.\nSeconda riga.", ["canzone d'autore", "poesia"]);

        var uno = banco.PreparaYouTube(dati, 1);
        Assert.Equal(Path.Combine(cartella, "Fiori - YouTube"), uno.Cartella);
        Assert.True(uno.InCorso);
        for (var i = 0; i < 300 && banco.Esportazione!.Stato == StatoEsportazione.InCorso; i++) await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(StatoEsportazione.Finita, banco.Esportazione!.Stato);
        Assert.Equal(60, InfoMedia.Leggi(uno.Video).Fotogrammi(30));
        Assert.Equal("Una canzone.\nSeconda riga.", File.ReadAllText(Path.Combine(uno.Cartella, "descrizione.txt")));
        using (var b = SKBitmap.Decode(Path.Combine(uno.Cartella, "miniatura.jpg")))
        {
            Assert.Equal((1280, 720), (b.Width, b.Height));
            Assert.True(b.GetPixel(1200, 650).Red > 120); // l'immagine, non il nero
        }
        using (var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(uno.Cartella, "upload.json"))))
        {
            Assert.Equal("Privato", j.RootElement.GetProperty("visibilita").GetString());
            Assert.Equal("canzone d'autore, poesia", j.RootElement.GetProperty("tag").GetString());
            Assert.Equal(uno.Video, j.RootElement.GetProperty("file").GetString());
        }

        // Montaggio uguale: stesso video, cartella nuova. Montaggio cambiato: si esporta di nuovo.
        var due = banco.PreparaYouTube(dati, 0);
        Assert.Equal((uno.Video, false), (due.Video, due.InCorso));
        Assert.EndsWith("YouTube (2)", due.Cartella);
        banco.Montaggio.Esegui(new TagliaClip(banco.Montaggio.Progetto.Video[0].Id, 0, 30));
        var tre = banco.PreparaYouTube(dati, 0);
        Assert.NotEqual(uno.Video, tre.Video);
        await banco.AnnullaEsportazione();

        // Un dato sbagliato non lascia cartelle in giro.
        var prima = Directory.GetDirectories(cartella).Length;
        Assert.Throws<ErroreMontaggio>(() => banco.PreparaYouTube(dati with { Titolo = "" }, 0));
        Assert.Equal(prima, Directory.GetDirectories(cartella).Length);
    }

    [Fact]
    public void LaMiniaturaDiUnVideoVerticaleStaIntera()
    {
        var p = Campioni.Importa(new Progetto { Larghezza = 1080, Altezza = 1920 }, Campioni.Video("youtube-alto.mp4", 360, 640, 30, 30, new SKColor(40, 60, 190))).Fai(new AggiungiClip("m1"));
        using var b = SKBitmap.Decode(PaccoYouTube.Miniatura(p, 15));
        Assert.Equal((1280, 720), (b.Width, b.Height));
        Assert.True(b.GetPixel(100, 360).Blue < 20 && b.GetPixel(640, 650).Blue > 120);
    }
}
