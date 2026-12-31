using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Test;

/// <summary>Fase 3: dal mouse ai comandi, senza finestra.</summary>
public class RitoccoProve
{
    // Un video da 10 secondi (300 fotogrammi), un'immagine e un audio da 20 secondi.
    private static readonly Progetto Base = new Progetto
    {
        Materiali =
        [
            new Materiale { Id = "m1", Tipo = TipoMateriale.Video, Percorso = @"C:\x\a.mp4", Durata = 10, Larghezza = 1920, Altezza = 1080, HaAudio = true },
            new Materiale { Id = "m2", Tipo = TipoMateriale.Immagine, Percorso = @"C:\x\b.png", Larghezza = 1000, Altezza = 1000 },
            new Materiale { Id = "m3", Tipo = TipoMateriale.Audio, Percorso = @"C:\x\c.mp3", Durata = 20, HaAudio = true },
            new Materiale { Id = "m4", Tipo = TipoMateriale.Video, Percorso = @"C:\x\d.mp4", Durata = 5, Larghezza = 1080, Altezza = 1920 },
        ],
        Contatore = 4,
    };

    [Fact]
    public void ITagliNonEsconoMaiDalFile()
    {
        var p = Base.Fai(new AggiungiClip("m1", null, 60, 120));
        Assert.Equal(new TagliaClip("v5", 90, 90), Ritocco.Sinistra(p, "v5", 30));
        Assert.Equal(new TagliaClip("v5", 0, 180), Ritocco.Sinistra(p, "v5", -5000));
        Assert.Equal(new TagliaClip("v5", 165, 15), Ritocco.Sinistra(p, "v5", 5000)); // resta mezzo secondo
        Assert.Equal(new TagliaClip("v5", 60, 240), Ritocco.Destra(p, "v5", 5000));
        Assert.Equal(new TagliaClip("v5", 60, 15), Ritocco.Destra(p, "v5", -5000));
    }

    [Fact]
    public void ITagliVannoBeneConOgniVelocita()
    {
        foreach (var v in new[] { 0.5, 0.85, 0.93, 1.3, 2 })
        {
            var p = Base.Fai(new AudioClip(Muta: true), new AggiungiClip("m1", null, 0, 140));
            p = p.Fai(new AudioClip(Muta: true), new ImpostaAndatura("v5", v));
            for (var d = -400; d <= 400; d += 7)
            {
                var q = p.Fai(Ritocco.Destra(p, "v5", d));
                q = q.Fai(Ritocco.Sinistra(q, "v5", d));
                q.Fai(Ritocco.Sinistra(q, "v5", -d)); // un errore qui vuol dire fuori dal file
            }
        }
    }

    [Fact]
    public void UnImmagineSiAllungaDaTuttiEDueILati()
    {
        var p = Base.Fai(new AggiungiClip("m2"));
        Assert.Equal(new TagliaClip("v5", 0, 250), Ritocco.Sinistra(p, "v5", -100));
        Assert.Equal(new TagliaClip("v5", 0, 250), Ritocco.Destra(p, "v5", 100));
    }

    [Fact]
    public void LAudioSiSpostaESiAccorcia()
    {
        var p = Base.Fai(new AggiungiAudio("m3", 60, 30, 300));
        var id = p.Audio[0].Id;
        var a = p.Fai(Ritocco.AudioSinistra(p, id, -5000)).Audio[0];
        Assert.Equal((30, 0, 330), (a.Da, a.Inizio, a.Durata));
        a = p.Fai(Ritocco.AudioDestra(p, id, 5000)).Audio[0];
        Assert.Equal((60, 30, 570), (a.Da, a.Inizio, a.Durata));
        Assert.Equal(0, p.Fai(Ritocco.AudioSposta(p, id, -5000)).Audio[0].Da);
    }

    [Fact]
    public void IlPostoEDopoLeClipPassateAMeta()
    {
        var linea = new LineaTempo(Base.Fai(new AggiungiClip("m1", null, 0, 100), new AggiungiClip("m1", null, 0, 100), new AggiungiClip("m1", null, 0, 100)));
        Assert.Equal(0, Ritocco.Posto(linea, 49));
        Assert.Equal(1, Ritocco.Posto(linea, 51));
        Assert.Equal(3, Ritocco.Posto(linea, 900));
        Assert.Equal(2, Ritocco.Posto(linea, 260, linea.Tratti[0].Clip.Id)); // la prima, portata in fondo
    }

    [Fact]
    public void InquadrareSegueIlMouseESiFermaAlBordo()
    {
        // Un video orizzontale in un quadro verticale: si può spostare solo di lato.
        var p = Base.Fai(ImpostaFormato.DaNome("9:16"), new AggiungiClip("m1"));
        var prima = Compositore.Posa(p, p.Video[0], 1080, 1920);
        var q = p.Fai(Ritocco.Inquadra(p, "v5", 0.25, 0.4));
        var dopo = Compositore.Posa(q, q.Video[0], 1080, 1920);
        Assert.Equal(270, dopo.X - prima.X, 1.0);
        Assert.Equal(prima.Y, dopo.Y);
        var fondo = p.Fai(Ritocco.Inquadra(p, "v5", 50, 0));
        Assert.Equal(0, Compositore.Posa(fondo, fondo.Video[0], 1080, 1920).X);
        // Dal bordo si torna indietro subito, senza corsa a vuoto.
        var ritorno = fondo.Fai(Ritocco.Inquadra(fondo, "v5", -0.1, 0));
        Assert.Equal(-108, Compositore.Posa(ritorno, ritorno.Video[0], 1080, 1920).X, 1.0);
    }

    [Fact]
    public void MettereDeiFileLiMandaNellaLoroTraccia()
    {
        var p = Base.Fai(new MettiNelMontaggio(["m4", "m3", "m2"]));
        Assert.Equal(["m4", "m2"], p.Video.Select(c => c.Materiale));
        Assert.Equal("m3", Assert.Single(p.Audio).Materiale);
        Assert.Equal((1080, 1920), (p.Larghezza, p.Altezza)); // la forma la danno le prime clip: a pari numero… verticale e quadrato

        // Dopo, la forma non cambia più; le clip nuove vanno dove si lasciano.
        p = p.Fai(new MettiNelMontaggio(["m1"], 1));
        Assert.Equal(["m4", "m1", "m2"], p.Video.Select(c => c.Materiale));
        Assert.Equal((1080, 1920), (p.Larghezza, p.Altezza));
        Assert.Equal(600, p.Fai(new MettiNelMontaggio(["m3"])).Audio[1].Da);
    }

    [Fact]
    public void CambiandoFormatoIlLogoNonDiventaEnorme()
    {
        var p = Base.Fai(new AggiungiClip("m1"));
        p = p.Fai(new AggiungiGrafica(Assembla.LogoPer(p, "m2")));
        double Punti(Progetto x) => x.Grafica[0].Altezza * x.Altezza;
        var verticale = p.Fai(ImpostaFormato.DaNome("9:16"));
        Assert.Equal(Punti(p), Punti(verticale), 0.01);
        Assert.Equal(Punti(p), Punti(verticale.Fai(ImpostaFormato.DaNome("16:9"))), 0.01);
    }

    [Fact]
    public void UnMontaggioSenzaNomeSiRitrovaERestaSenzaNome()
    {
        _ = Campioni.Cartella;
        var m = new Montaggio();
        m.Esegui(new Gruppo("prova", [new Rinomina("Da ritrovare"), new ImportaMateriali(Base.Materiali)]));
        m.Dispose();
        var trovato = Montaggio.SenzaNome(50).First(x => x.Nome == "Da ritrovare");
        using var di_nuovo = Montaggio.Apri(trovato.File);
        Assert.False(di_nuovo.HaUnFile);
        Assert.Equal(4, di_nuovo.Progetto.Materiali.Count);
    }

    [Fact]
    public void RiaprireLoStessoFileNonPerdeLUltimaModifica()
    {
        var file = Campioni.File("riaperto.eclip");
        FileProgetto.Scrivi(file, new Progetto { Nome = "Prima" });
        using var banco = new Banco(Campioni.Copie);
        banco.Apri(file);
        banco.Montaggio.Esegui(new Rinomina("Dopo"));
        banco.Apri(file);
        Assert.Equal("Dopo", banco.Montaggio.Progetto.Nome);
    }

    [Fact]
    public void LeMiniatureMostranoIlPuntoGiustoELOndaIlSuono()
    {
        var video = InfoMedia.Leggi(Campioni.Video("miniature.mp4", 640, 360, 30, 300)) with { Id = "m1" };
        var audio = InfoMedia.Leggi(Campioni.Bip("bip-onda.wav", 4, "-c:a", "pcm_s16le")) with { Id = "m2" };
        using var mini = new Miniature(Campioni.Copie);
        Miniatura? m = null;
        float[]? onda = null;
        Assert.True(SpinWait.SpinUntil(() => (m ??= mini.Prendi(video, 4.3, 30)) is not null && (onda ??= mini.Onda(audio)) is not null, 15000));
        Assert.Equal((128, 72), (m!.Larghezza, m.Altezza));
        using var b = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(128, 72, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Opaque));
        System.Runtime.InteropServices.Marshal.Copy(m.Dati, 0, b.GetPixels(), m.Dati.Length);
        Assert.Equal(120, Campioni.LeggiNumero(b)); // il secondo 4, non 4,3: una per passo
        Assert.Equal(200, onda!.Length, 2.0);
        Assert.InRange(onda[50], 0.5, 0.85); // il bip (da mono a stereo ffmpeg abbassa un poco)
        Assert.InRange(onda[75], 0, 0.05);   // il silenzio fra un bip e l'altro
    }
}
