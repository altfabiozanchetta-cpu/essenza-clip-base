using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Il copione, passo A1: scene, comandi, storyboard.</summary>
public class CopioneProve
{
    /// <summary>Quattro immagini finte (m1…m4), una musica di 60 secondi e quattro versi, con una pausa dopo il secondo.</summary>
    private static Progetto Base()
    {
        var p = ComandiProve.Finto(60, 0, 0, 0, 0).Fai(new AggiungiAudio("m5"));
        return p.Fai(new MettiTesti([new("primo verso lungo", 10, 13), new("secondo verso qui", 13, 21), new("terzo verso nuovo", 21, 24), new("quarto verso fine", 24, 27)]));
    }

    private static void Intero(Progetto p)
    {
        var t = Scene.Tratti(p);
        Assert.Equal(0, t[0].Da);
        Assert.Equal(Scene.Fine(p), t[^1].A);
        for (var i = 1; i < t.Count; i++) Assert.Equal(t[i - 1].A, t[i].Da);
        Assert.Equal(Scene.Fine(p), new LineaTempo(Storyboard.Calcola(p)).DurataVideo);
    }

    [Fact]
    public void LePauseDelCantoDiventanoScene()
    {
        var p = Base().Fai(new ProponiCopione());
        // Il secondo verso «dura» 8 secondi solo perché il file aspetta il terzo: la pausa si riconosce lo stesso.
        Assert.Equal([0, 300, 630, 810], p.Copione!.Scene.Select(s => s.Da));
        Assert.Equal(["Introduzione", "", "", "Finale"], p.Copione.Scene.Select(s => s.Titolo));
        Assert.Equal(["primo verso lungo", "secondo verso qui"], Scene.Versi(p, 300, 630).Select(t => t.Testo));
        Intero(p);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ProponiCopione())); // non si butta il lavoro fatto
        Assert.Throws<ErroreMontaggio>(() => new Progetto().Fai(new ProponiCopione()));
        Assert.Single(ComandiProve.Finto(60).Fai(new AggiungiAudio("m1"), new ProponiCopione()).Copione!.Scene);
    }

    [Fact]
    public void LeStrofeDelTestoVinconoSullePause()
    {
        var p = Base().Fai(new ProponiCopione("[Verse 1]\nPrimo verso, lungo!\n\n[Chorus]\nsecondo verso qui\nterzo verso nuovo\nquarto verso fine"));
        Assert.Equal([(0, "Introduzione"), (300, "Strofa 1"), (390, "Ritornello"), (810, "Finale")], p.Copione!.Scene.Select(s => (s.Da, s.Titolo)));
        Assert.Throws<ErroreMontaggio>(() => Base().Fai(new ProponiCopione("parole di un'altra canzone")));
    }

    [Fact]
    public void DividereUnireSpostareScambiareCopronoSempreTuttaLaCanzone()
    {
        var p = Base().Fai(new ProponiCopione());
        var id = p.Copione!.Scene.Select(s => s.Id).ToList();
        p = p.Fai(new ModificaScena(id[1], CosaSiVede: "Lei"), new ModificaScena(id[2], "Strofa 2", "Lui"),
            new MettiRipresa(id[1], "m1"), new MettiRipresa(id[1], "m2"), new MettiRipresa(id[2], "m3"));
        Intero(p);

        var diviso = p.Fai(new DividiScena(465)); // proprio a metà fra le due riprese
        Assert.Equal([1, 1], diviso.Copione!.Scene.Skip(1).Take(2).Select(s => s.Riprese.Count));
        Assert.Equal("m2", diviso.Copione.Scene[2].Riprese[0].Materiale);
        Intero(diviso);
        var unito = diviso.Fai(new UnisciScena(id[1]));
        Assert.Equal(["m1", "m2"], unito.Copione!.Scene[1].Riprese.Select(r => r.Materiale));
        Assert.Equal(p.Copione!.Scene.Select(s => s.Da), unito.Copione.Scene.Select(s => s.Da));

        var spostato = p.Fai(new ConfineScena(id[2], 600));
        Assert.Equal([0, 300, 600, 810], spostato.Copione!.Scene.Select(s => s.Da));
        Intero(spostato);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ConfineScena(id[2], 310)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ConfineScena(id[0], 60)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new DividiScena(305)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new UnisciScena(id[3])));

        var scambio = p.Fai(new ScambiaScene(id[1], id[2]));
        Assert.Equal(["Lui", "Lei"], scambio.Copione!.Scene.Skip(1).Take(2).Select(s => s.CosaSiVede));
        Assert.Equal(p.Copione.Scene.Select(s => s.Da), scambio.Copione.Scene.Select(s => s.Da));
        Intero(scambio);
    }

    [Fact]
    public void NelMontaggioOgniScenaCominciaSulSuoPunto()
    {
        var p = Base().Fai(new ProponiCopione());
        var scene = p.Copione!.Scene;
        p = p.Fai(new MettiRipresa(scene[0].Id, "m1"), new MettiRipresa(scene[1].Id, "m2"), new MettiRipresa(scene[1].Id, "m3"), new MettiRipresa(scene[2].Id, "m4"));
        var errore = Assert.Throws<ErroreMontaggio>(() => p.Fai(new MontaStoryboard(30)));
        Assert.Contains($"4 ({scene[3].Id}, Finale)", errore.Message);

        p = p.Fai(new MettiRipresa(scene[3].Id, "m1", Movimento: new Movimento { Tipo = TipoMovimento.Avvicina }));
        foreach (var d in new[] { 0, 30, 60, 5000 }) // anche una dissolvenza assurda non sposta le scene
        {
            var m = p.Fai(new MontaStoryboard(d));
            var linea = new LineaTempo(m);
            Assert.Equal([0, 300, 465, 630, 810], linea.Tratti.Select(t => t.Da));
            Assert.Equal(1800, linea.DurataVideo);
            Assert.Equal(m.Video.Select(c => c.Dissolvenza), linea.Tratti.Select(t => t.Dissolvenza)); // nessuna accorciata di nascosto
            Assert.Equal(TipoMovimento.Avvicina, m.Video[^1].Movimento.Tipo);
            if (d == 60) Assert.All(linea.Tratti.Skip(1), t => Assert.Equal(60, t.Dissolvenza));
        }
        var montato = p.Fai(new MontaStoryboard(30));
        Assert.Throws<ErroreMontaggio>(() => montato.Fai(new MontaStoryboard(30)));
        Assert.Equal(5, montato.Fai(new MontaStoryboard(0, true)).Video.Count);
    }

    [Fact]
    public void OgniRipresaHaIlSuoNumeroAccantoAlTempo()
    {
        var p = Base().Fai(new ProponiCopione());
        var id = p.Copione!.Scene[1].Id;
        p = p.Fai(new MettiRipresa(id, "m1"), new MettiRipresa(id, "m2"));
        Assert.Equal(["1", "2a", "2a", "2b", "3", "4", "4"], new[] { 0, 300, 464, 465, 630, 810, 1799 }.Select(n => Storyboard.NomeA(p, n)));
        var etichette = Storyboard.Calcola(p).Testi.Where(t => t.Id.StartsWith("etichetta")).ToList();
        Assert.Equal(["1   0:00–0:10", "2a   0:10–0:15", "2b   0:15–0:21", "3   0:21–0:27", "4   0:27–1:00"], etichette.Select(t => t.Testo));
        Assert.Equal([0, 300, 465, 630, 810], etichette.Select(t => t.Da));
        Assert.DoesNotContain(Storyboard.Calcola(p, false).Testi, t => t.Id.StartsWith("etichetta"));
        Assert.Contains("2b  r", Racconto.Copione(p));
    }

    [Fact]
    public void SeLaMusicaSiAccorciaIlCopioneNonSiPerde()
    {
        var p = Base().Fai(new ProponiCopione());
        var corto = p.Fai(new ModificaAudio(p.Audio[0].Id, Durata: 700));
        Assert.Equal(4, corto.Copione!.Scene.Count);
        Assert.Equal(0, Scene.Tratti(corto)[3] is var t ? t.A - t.Da : -1);
        Assert.Equal(700, new LineaTempo(Storyboard.Calcola(corto)).DurataVideo);
        Assert.Contains("OLTRE LA FINE", Racconto.Copione(corto));
        // La scena rimasta fuori si riporta dentro.
        Intero(corto.Fai(new ConfineScena(corto.Copione.Scene[3].Id, 665)));
    }

    [Fact]
    public void KeyFrameERegole()
    {
        var p = Base().Fai(new ProponiCopione());
        var s = p.Copione!.Scene[1].Id;
        p = p.Fai(new MettiRipresa(s, Nota: "primo piano"));
        Assert.Null(p.Copione!.Scene[1].Riprese[0].Materiale);
        p = p.Fai(new MettiRipresa(s, "m2"));
        var r = Assert.Single(p.Copione!.Scene[1].Riprese); // ha riempito quella che aspettava
        Assert.Equal(("m2", "primo piano"), (r.Materiale, r.Nota));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new TogliMateriale("m2")));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new MettiRipresa(s, "m5"))); // la musica non è un'immagine
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ModificaScena("s999", "x")));
        Assert.Empty(p.Fai(new TogliRipresa(r.Id), new TogliMateriale("m2")).Copione!.Scene[1].Riprese);
        Assert.Null(p.Fai(new TogliCopione()).Copione);
    }

    /// <summary>m1: clip di 4 secondi; m2: clip di 60; m3: immagine; m4: la musica. Una scena sola di 30 secondi, divisa in tre da 10.</summary>
    private static Progetto ConClip()
    {
        var p = ComandiProve.Finto(30, 4, 60, 0).Fai(new AggiungiAudio("m4"), new ProponiCopione(), new DividiScena(300), new DividiScena(600));
        var s = p.Copione!.Scene;
        return p.Fai(new MettiRipresa(s[0].Id, "m1"), new MettiRipresa(s[1].Id, "m2", Inizio: 90), new MettiRipresa(s[2].Id, "m3"));
    }

    [Fact]
    public void UnaClipRiempieLaSuaRipresa()
    {
        var p = ConClip();
        var visto = Storyboard.Calcola(p);
        Assert.Equal([(0, true, true), (90, true, false), (0, false, false)], visto.Video.Select(c => (c.Inizio, c.Muta, c.FermaInFondo)));
        Assert.Equal([180, 0, 0], Storyboard.Quadri(p).Select(q => Storyboard.Ferma(p, q)));
        Assert.Contains("negli ultimi 6 secondi", Assert.Single(Racconto.Avvisi(p)));
        Assert.Contains("clip di 60 s letta dal secondo 3", Racconto.Copione(p));

        // Anche nel montaggio, con le dissolvenze: i tempi non si spostano, e dopo si può tagliare, dividere e adattare.
        var m = p.Fai(new MontaStoryboard(30));
        Assert.Equal([0, 300, 600], new LineaTempo(m).Tratti.Select(t => t.Da));
        Assert.Equal(900, new LineaTempo(m).DurataVideo);
        var v = m.Video[0].Id;
        var diviso = m.Fai(new DividiClip(v, 200)); // già ferma: resta l'ultimo fotogramma
        Assert.Equal(119, diviso.Video[1].Inizio);
        Assert.Equal(900, new LineaTempo(diviso).DurataVideo);
        Assert.Equal(400, m.Fai(Ritocco.Destra(m, v, 70)).Video[0].Durata);
        m.Fai(Ritocco.Sinistra(m, v, 250));
        Assert.Equal(600, new LineaTempo(m.Fai(new ModificaAudio(m.Audio[0].Id, Durata: 600), new AdattaAllaMusica())).DurataVideo);

        var r = p.Copione!.Scene.Select(s => s.Riprese[0].Id).ToList();
        Assert.Equal(60, p.Fai(new ModificaRipresa(r[0], Inizio: 60)).Copione!.Scene[0].Riprese[0].Inizio);
        Assert.Equal(0, p.Fai(new ModificaRipresa(r[1], "m1")).Copione!.Scene[1].Riprese[0].Inizio); // clip nuova, si riparte
        // La camera scelta per un'immagine si ferma quando arriva una clip; quella scelta per la clip resta.
        var camera = p.Fai(new ModificaRipresa(r[2], Movimento: new Movimento { Tipo = TipoMovimento.Avvicina }), new ModificaRipresa(r[2], "m1"));
        Assert.Equal(TipoMovimento.Fermo, camera.Copione!.Scene[2].Riprese[0].Movimento.Tipo);
        camera = camera.Fai(new ModificaRipresa(r[2], Movimento: new Movimento { Tipo = TipoMovimento.Avvicina }), new ModificaRipresa(r[2], "m2"));
        Assert.Equal(TipoMovimento.Avvicina, camera.Copione!.Scene[2].Riprese[0].Movimento.Tipo);
        Assert.Equal(90, p.Fai(new ModificaRipresa(r[1], Nota: "x")).Copione!.Scene[1].Riprese[0].Inizio);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ModificaRipresa(r[0], Inizio: 120)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ModificaRipresa(r[2], Inizio: 10)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new TogliMateriale("m1")));
        // Senza il fermo, una clip non può andare oltre il suo file: resta la regola di prima.
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new AggiungiClip("m1", Durata: 200)));
    }

    [Fact]
    public async Task LeClipDelloStoryboardSiVedonoEPoiRestanoFerme()
    {
        var stop = TestContext.Current.CancellationToken;
        var clip = Campioni.Video("copione-clip.mp4", 640, 360, 30, 60, audio: Campioni.Nota("copione-clip-audio.wav", 2, 880));
        var p = Campioni.Importa(new Progetto { Larghezza = 640, Altezza = 360 }, clip, Immagine(500), Campioni.Nota("copione-clip.wav", 6))
            .Fai(new AggiungiAudio("m3"), new ProponiCopione(), new DividiScena(120));
        p = p.Fai(new MettiRipresa(p.Copione!.Scene[0].Id, "m1", Inizio: 20), new MettiRipresa(p.Copione.Scene[1].Id, "m2"));
        foreach (var copie in new[] { false, true })
        {
            if (copie) await Campioni.Copie.Video(p.Materiale("m1"), 30, stop);
            foreach (var (n, atteso) in new[] { (0, 20), (10, 30), (39, 59), (40, 59), (119, 59), (120, 500) })
            {
                using var b = Campioni.Disegna(Storyboard.Calcola(p), n, copie: copie ? Campioni.Copie : null);
                Assert.Equal(atteso, Campioni.LeggiNumero(b));
            }
        }

        // Nel file esportato è lo stesso, e si sente solo la canzone.
        using var banco = new Banco(Campioni.Copie);
        banco.Usa(new Montaggio(p));
        var e = banco.Esporta(Campioni.File("storyboard con clip.mp4"), storyboard: true);
        while (e.Stato == StatoEsportazione.InCorso) await Task.Delay(50, stop);
        Assert.Equal((StatoEsportazione.Finita, ""), (e.Stato, e.Errore));
        using var lettore = new Motore.Media.LettoreVideo(e.File);
        foreach (var (n, atteso) in new[] { (0, 20), (39, 59), (100, 59), (119, 59), (120, 500), (179, 500) })
        {
            using var b = Campioni.Copia(lettore.Leggi(n / 30.0));
            Assert.Equal(atteso, Campioni.LeggiNumero(b));
        }
    }

    [Fact]
    public void LeAlternativeSiConfrontanoESiScambiano()
    {
        var p = ConClip();
        var r = Scene.Riprese(p).Select(x => x.Id).ToList();
        p = p.Fai(new ModificaRipresa(r[0], Nota: "prima"), new MettiAlternativa(r[0], "m2", Nota: "seconda", Inizio: 60), new MettiAlternativa(r[0], "m3", Traccia: 3), new MettiAlternativa(r[1], Nota: "di notte"));
        var alt = p.Copione!.Scene[0].Riprese[0].Alternative;
        Assert.Equal([(1, "m2", false), (3, "m3", false)], alt.Select(a => (a.Traccia, a.Ripresa.Materiale!, a.Accesa)));
        var (a1, a3) = (alt[0].Ripresa.Id, alt[1].Ripresa.Id);
        List<string> Visti(Progetto q) => [.. Storyboard.Calcola(q).Video.Select(c => c.Materiale)];
        Assert.Equal(["m1", "m2", "m3"], Visti(p));

        // La casella: una sola accesa per ripresa, tempi uguali, inizio suo.
        var q = p.Fai(new AccendiAlternativa(a3), new AccendiAlternativa(a1));
        Assert.Equal([true, false], q.Copione!.Scene[0].Riprese[0].Alternative.Select(a => a.Accesa));
        Assert.Equal(["m2", "m2", "m3"], Visti(q));
        Assert.Equal(60, Storyboard.Calcola(q).Video[0].Inizio);
        Assert.Equal(Storyboard.Calcola(p).Video.Select(c => c.Durata), Storyboard.Calcola(q).Video.Select(c => c.Durata));
        Assert.Contains(Storyboard.Calcola(q).Testi, t => t.Testo.StartsWith("1, alternativa 1 "));
        Assert.Equal("1, alternativa 1", Storyboard.NomeA(q, 0));
        Assert.Contains("ACCESA", Racconto.Copione(q));
        Assert.Equal(["m1", "m2", "m3"], Visti(q.Fai(new AccendiAlternativa(a1, false))));
        // Spegnere una già spenta non tocca quella accesa.
        Assert.Equal(["m2", "m2", "m3"], Visti(q.Fai(new AccendiAlternativa(a3, false))));
        // Un'alternativa con la sola nota si vede come cartello.
        var nota = p.Copione!.Scene[1].Riprese[0].Alternative[0].Ripresa.Id;
        Assert.Contains(Storyboard.Calcola(p.Fai(new AccendiAlternativa(nota))).Testi, t => t.Testo == "di notte");

        // Scambia: cambia il contenuto, gli id restano ai posti, le caselle si spengono. Due volte torna com'era.
        var s = q.Fai(new ScambiaAlternativa(a1));
        var prima = s.Copione!.Scene[0].Riprese[0];
        Assert.Equal((r[0], "m2", "seconda", 60), (prima.Id, prima.Materiale, prima.Nota, prima.Inizio));
        Assert.Equal((a1, "m1", "prima", 0), (prima.Alternative[0].Ripresa.Id, prima.Alternative[0].Ripresa.Materiale, prima.Alternative[0].Ripresa.Nota, prima.Alternative[0].Ripresa.Inizio));
        Assert.Null(prima.Accesa());
        Assert.Equal(Racconto.Copione(p), Racconto.Copione(s.Fai(new ScambiaAlternativa(a1))));

        // Nel montaggio vanno le principali. Se una casella è accesa si chiede.
        Assert.Equal(["m1", "m2", "m3"], p.Fai(new MontaStoryboard()).Video.Select(c => c.Materiale));
        Assert.Contains("Chiedi all'utente", Assert.Throws<ErroreMontaggio>(() => q.Fai(new MontaStoryboard())).Message);
        Assert.Equal(["m1", "m2", "m3"], q.Fai(new MontaStoryboard(Accese: ConAccese.Principali)).Video.Select(c => c.Materiale));
        Assert.Equal(["m2", "m2", "m3"], q.Fai(new MontaStoryboard(Accese: ConAccese.Scambia)).Video.Select(c => c.Materiale));

        // Una principale ancora vuota si riempie con lo scambio, e non lascia un'alternativa vuota.
        var vuota = p.Fai(new MettiRipresa(p.Copione!.Scene[0].Id));
        var v = vuota.Copione!.Scene[0].Riprese[1].Id;
        vuota = vuota.Fai(new MettiAlternativa(v, "m3"));
        var piena = vuota.Fai(new ScambiaAlternativa(vuota.Copione!.Scene[0].Riprese[1].Alternative[0].Ripresa.Id)).Copione!.Scene[0].Riprese[1];
        Assert.Equal("m3", piena.Materiale);
        Assert.Empty(piena.Alternative);

        // Le regole.
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new MettiAlternativa(r[0], "m4"))); // la musica no
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new MettiAlternativa(r[0], "m1", Traccia: 4)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new MettiAlternativa(r[2])));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new MettiAlternativa(a1, "m1"))); // un'alternativa non ne ha altre
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new MettiAlternativa(r[0], "m1"), new MettiAlternativa(r[0], "m1")));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new AccendiAlternativa(r[0])));
        Assert.Equal("m1", p.Fai(new MettiAlternativa(r[0], "m1", Traccia: 1)).Copione!.Scene[0].Riprese[0].Alternative[0].Ripresa.Materiale);
        Assert.Equal([3], p.Fai(new TogliRipresa(a1)).Copione!.Scene[0].Riprese[0].Alternative.Select(a => a.Traccia));
        var sola = p.Fai(new TogliRipresa(r[2]));
        Assert.Throws<ErroreMontaggio>(() => sola.Fai(new TogliMateriale("m3"))); // la usa ancora un'alternativa

        // Si salva e si rilegge.
        var file = Campioni.File("alternative.eclip");
        FileProgetto.Scrivi(file, q);
        Assert.Equal(Racconto.Copione(q), Racconto.Copione(FileProgetto.Leggi(file)));
    }

    /// <summary>Una scena sola di 30 secondi con tre riprese: la clip di 4 secondi, quella di 60 letta dal secondo 3, un'immagine.</summary>
    private static Progetto TreRiprese()
    {
        var p = ComandiProve.Finto(30, 4, 60, 0).Fai(new AggiungiAudio("m4"), new ProponiCopione());
        var s = p.Copione!.Scene[0].Id;
        return p.Fai(new MettiRipresa(s, "m1"), new MettiRipresa(s, "m2", Inizio: 90), new MettiRipresa(s, "m3"));
    }

    [Fact]
    public void IConfiniDelleRipreseSiSpostanoAlFotogramma()
    {
        var p = TreRiprese();
        var r = Scene.Riprese(p).Select(x => x.Id).ToList();
        List<int> Da(Progetto q) => [.. Storyboard.Quadri(q).Select(x => x.Da)];
        Assert.Equal([0, 300, 600], Da(p));

        // Solo le due vicine: la terza non si muove. La clip parte dal nuovo punto.
        var q = p.Fai(new ConfineRipresa(r[1], 317));
        Assert.Equal([0, 317, 600], Da(q));
        Assert.Equal(90, Storyboard.Calcola(q).Video[1].Inizio);
        Assert.Equal(900, new LineaTempo(Storyboard.Calcola(q)).DurataVideo);
        Assert.Equal([317, 283, 300], q.Fai(new MontaStoryboard()).Video.Select(c => c.Durata));
        // A tempo: allo stesso istante della canzone si vede lo stesso fotogramma della clip.
        var t = p.Fai(new ConfineRipresa(r[1], 317, ATempo: true));
        Assert.Equal(107, Storyboard.Calcola(t).Video[1].Inizio);
        Assert.Equal(0, Storyboard.Calcola(p.Fai(new ConfineRipresa(r[1], 210, true))).Video[1].Inizio);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ConfineRipresa(r[1], 209, true))); // prima la clip non ha immagini
        // Conta la versione che si guarda; le altre vanno fin dove possono.
        var alt = p.Fai(new MettiAlternativa(r[1], "m1", Inizio: 5));
        Assert.Equal(0, alt.Fai(new ConfineRipresa(r[1], 250, true)).Copione!.Scene[0].Riprese[1].Alternative[0].Ripresa.Inizio);
        Assert.Throws<ErroreMontaggio>(() => alt.Fai(new AccendiAlternativa(alt.Copione!.Scene[0].Riprese[1].Alternative[0].Ripresa.Id), new ConfineRipresa(r[1], 250, true)));

        // I limiti: mezzo secondo, e la prima comincia con la scena.
        Assert.Equal([0, 15, 600], Da(p.Fai(new ConfineRipresa(r[1], 15))));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ConfineRipresa(r[1], 14)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ConfineRipresa(r[1], 586)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ConfineRipresa(r[0], 30)));
        Assert.Equal([0, 300, 600], Da(q.Fai(new RipreseUguali(q.Copione!.Scene[0].Id))));

        // Aggiungere divide l'ultima; togliere allunga quella prima.
        Assert.Equal([0, 317, 600, 750], Da(q.Fai(new MettiRipresa(q.Copione!.Scene[0].Id, "m3"))));
        Assert.Equal([0, 600], Da(q.Fai(new TogliRipresa(r[1]))));
        Assert.Equal([0, 600], Da(q.Fai(new TogliRipresa(r[0]))));

        // Il bordo della scena si sposta: il confine resta sulla musica.
        var due = q.Fai(new DividiScena(700));
        Assert.Equal([0, 317, 600, 700], Da(due));
        var id = due.Copione!.Scene.Select(s => s.Id).ToList();
        Assert.Equal([0, 317, 600, 800], Da(due.Fai(new ConfineScena(id[1], 800))));
        // Se la scena si accorcia fin prima di un confine, quello non conta; se torna lunga, ricompare.
        var corta = due.Fai(new ConfineScena(id[1], 500));
        Assert.Equal([0, 317, 408, 500], Da(corta));
        Assert.Equal([0, 317, 600, 700], Da(corta.Fai(new ConfineScena(id[1], 700))));
        // Dividere e riunire non perde il lavoro.
        var diviso = q.Fai(new DividiScena(450));
        Assert.Equal([0, 317, 450], Da(diviso));
        Assert.Equal([0, 317, 450], Da(diviso.Fai(new UnisciScena(diviso.Copione!.Scene[0].Id))));
        // Scambiando due scene restano le proporzioni.
        var scambio = due.Fai(new ScambiaScene(id[0], id[1]));
        Assert.Equal([0, 700, 790, 871], Da(scambio));

        var file = Campioni.File("confini.eclip");
        FileProgetto.Scrivi(file, q);
        Assert.Equal(Da(q), Da(FileProgetto.Leggi(file)));
        Assert.Contains(r[1] + "  10,57–20", Racconto.Copione(q));
    }

    [Fact]
    public void AnnullaSalvaERileggi()
    {
        var p = Base();
        using var m = new Montaggio(p);
        m.Esegui(new ProponiCopione());
        m.Esegui(new ScriviScheda("Lei: capelli neri.\nLuce di luna."));
        m.Esegui(new MettiRipresa(m.Progetto.Copione!.Scene[0].Id, "m1", "da lontano"));
        m.Esegui(new TestiSoloGuida(true));
        var file = Campioni.File("copione.eclip");
        FileProgetto.Scrivi(file, m.Progetto);
        var q = FileProgetto.Leggi(file);
        Assert.Equal(Racconto.Copione(m.Progetto), Racconto.Copione(q));
        Assert.Equal((Progetto.VersioneAttuale, true, m.Progetto.Copione!.Scheda), (q.Versione, q.TestiGuida, q.Copione!.Scheda));
        for (var i = 0; i < 4; i++) m.Annulla();
        Assert.Null(m.Progetto.Copione);
        Assert.False(m.Progetto.TestiGuida);
        for (var i = 0; i < 4; i++) m.Ripeti();
        Assert.Equal(Racconto.Copione(q), Racconto.Copione(m.Progetto));
    }

    [Fact]
    public void UnProgettoVecchioDaGliStessiFotogrammi()
    {
        var file = Campioni.File("versione 2.eclip");
        var p = Campioni.Importa(new Progetto { Larghezza = 640, Altezza = 360 }, Immagine(1), Immagine(2)).Fai(new AggiungiClip("m1"), new AggiungiClip("m2"), new AggiungiTesto("Ciao"));
        FileProgetto.Scrivi(file, p);
        // Com'era scritto prima: versione 2, senza le parti nuove.
        var nodo = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        nodo["Versione"] = 2;
        Assert.True(nodo.Remove("Copione") & nodo.Remove("TestiGuida"));
        File.WriteAllText(file, nodo.ToJsonString());
        var q = FileProgetto.Leggi(file);
        Assert.Null(q.Copione);
        foreach (var n in new[] { 30, 200 })
        {
            using SKBitmap a = Campioni.Disegna(p, n), b = Campioni.Disegna(q, n);
            Assert.Equal(99, Campioni.Somiglianza(a, b));
        }
    }

    /// <summary>Un'immagine con scritto il suo numero.</summary>
    private static string Immagine(int numero)
    {
        var file = Campioni.File($"copione {numero}.png");
        lock (Blocco)
        {
            if (File.Exists(file)) return file;
            using var b = new SKBitmap(new SKImageInfo(1280, 720, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(b)) Campioni.Scrivi(c, 1280, 720, numero, new SKColor(60, 90, 140));
            Campioni.Salva(b, file);
        }
        return file;
    }
    private static readonly Lock Blocco = new();

    /// <summary>Sei secondi: due scene con l'immagine, una (l'ultima) ancora da fare.</summary>
    private static Progetto Vero()
    {
        var p = Campioni.Importa(new Progetto { Larghezza = 640, Altezza = 360 }, Immagine(1), Immagine(2), Campioni.Nota("copione.wav", 6))
            .Fai(new AggiungiAudio("m3"), new ProponiCopione(), new DividiScena(60), new DividiScena(120));
        var s = p.Copione!.Scene;
        return p.Fai(new MettiRipresa(s[0].Id, "m1"), new MettiRipresa(s[1].Id, "m2"), new ModificaScena(s[2].Id, "Finale", "L'alba sul prato"));
    }

    [Fact]
    public void ITestiGuidaNonSiVedonoMaICartelliSi()
    {
        var p = Vero();
        var con = p.Fai(new AggiungiTesto("PAROLE CANTATE", 0, 180));
        var guida = con.Fai(new TestiSoloGuida(true));
        using SKBitmap senza = Campioni.Disegna(Storyboard.Calcola(p), 30), visti = Campioni.Disegna(Storyboard.Calcola(con), 30), nascosti = Campioni.Disegna(Storyboard.Calcola(guida), 30);
        Assert.True(Campioni.Somiglianza(senza, visti) < 40);
        Assert.Equal(99, Campioni.Somiglianza(senza, nascosti));

        // Nel montaggio vero, uguale.
        Progetto Montato(Progetto q) => q.Fai(new MettiRipresa(q.Copione!.Scene[2].Id, "m1"), new MontaStoryboard());
        using SKBitmap a = Campioni.Disegna(Montato(p), 150), b = Campioni.Disegna(Montato(guida), 150);
        Assert.Equal(99, Campioni.Somiglianza(a, b));

        // Il cartello della scena vuota resta: togliendo titolo e descrizione cambia.
        var muto = guida.Fai(new ModificaScena(guida.Copione!.Scene[2].Id, "", ""));
        using SKBitmap cartello = Campioni.Disegna(Storyboard.Calcola(guida), 150), altro = Campioni.Disegna(Storyboard.Calcola(muto), 150);
        Assert.True(Campioni.Somiglianza(cartello, altro) < 40);
    }

    [Fact]
    public async Task LoStoryboardEsportatoEUgualeAQuelloCheSiVede()
    {
        using var banco = new Banco(Campioni.Copie);
        var p = Vero();
        banco.Usa(new Montaggio(p));
        var e = banco.Esporta(Campioni.File("storyboard uscita.mp4"), storyboard: true);
        while (e.Stato == StatoEsportazione.InCorso) await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal((StatoEsportazione.Finita, ""), (e.Stato, e.Errore));
        Assert.Same(p, banco.Montaggio.Progetto); // guardarlo non cambia il montaggio
        using var lettore = new Motore.Media.LettoreVideo(e.File);
        // Il primo e l'ultimo fotogramma di ogni scena: gli stacchi cadono sul punto giusto.
        foreach (var n in new[] { 0, 59, 60, 119, 120, 179 })
        {
            using var letto = Campioni.Copia(lettore.Leggi(n / 30.0));
            using var visto = Campioni.Disegna(Storyboard.Calcola(p), n);
            if (n < 120) Assert.Equal(n < 60 ? 1 : 2, Campioni.LeggiNumero(letto));
            Assert.True(Campioni.Somiglianza(letto, visto) > 33, $"fotogramma {n}: {Campioni.Somiglianza(letto, visto):0.0} dB");
        }
    }
}
