using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Fase 0: il motore legge l'immagine giusta, anche con i video difficili, ed esporta quello che fa vedere.</summary>
public class MotoreProve
{
    private static int Numero(LettoreVideo l, double secondi)
    {
        using var b = Campioni.Copia(l.Leggi(secondi));
        return Campioni.LeggiNumero(b);
    }

    private static string Normale => Campioni.Video("normale.mp4", 1280, 720, 30, 300);

    [Fact]
    public void OgniFotogrammaInOrdine()
    {
        using var l = new LettoreVideo(Normale);
        for (var n = 0; n < 300; n++) Assert.Equal(n, Numero(l, n / 30.0));
    }

    [Fact]
    public void SaltiInQualsiasiPunto()
    {
        using var l = new LettoreVideo(Normale);
        var caso = new Random(1);
        foreach (var n in Enumerable.Range(0, 40).Select(_ => caso.Next(300)).Concat([299, 0, 298, 1, 0, 0]))
            Assert.Equal(n, Numero(l, n / 30.0));
        Assert.Equal(0, Numero(l, -5));
        Assert.Equal(299, Numero(l, 500));
        Assert.Equal(299, Numero(l, 500));
        Assert.Equal(10, Numero(l, 10 / 30.0));
    }

    [Fact]
    public void VelocitaVariabileComeIlTelefono()
    {
        // Il fotogramma N comincia a N/30 + uno scarto che cresce e cala fino a 0,3 secondi.
        var file = Campioni.File("variabile.mp4");
        Campioni.Esegui("-i", Normale, "-vf", "settb=1/90000,setpts='(N/30+0.3*(1-cos(N/20)))/TB'", "-fps_mode", "passthrough", "-enc_time_base", "1/90000",
            "-video_track_timescale", "90000", "-c:v", "libx264", "-preset", "veryfast", "-crf", "14", file);
        var inizi = Enumerable.Range(0, 300).Select(n => n / 30.0 + 0.3 * (1 - Math.Cos(n / 20.0))).ToArray();
        using var l = new LettoreVideo(file);
        foreach (var t in Enumerable.Range(0, 280).Select(k => k / 30.0).Concat([5.0, 1.0, 8.5, 0.5]))
        {
            var atteso = Array.FindLastIndex(inizi, x => x <= t + 0.002);
            Assert.Equal(atteso, Numero(l, t));
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void VideoGirato(int gradi)
    {
        // Si gira l'immagine e si scrive nel file come raddrizzarla: deve tornare dritta.
        var dritto = Campioni.Video("per-girare.mp4", 640, 360, 30, 30);
        var storto = Campioni.File($"storto{gradi}.mp4");
        var girato = Campioni.File($"girato{gradi}.mp4");
        var filtro = gradi switch { 90 => "transpose=cclock", 180 => "hflip,vflip", _ => "transpose=clock" };
        Campioni.Esegui("-i", dritto, "-vf", filtro, "-c:v", "libx264", "-crf", "12", storto);
        Campioni.Esegui("-display_rotation", (-gradi).ToString(), "-i", storto, "-c", "copy", girato);

        var m = InfoMedia.Leggi(girato);
        Assert.Equal((640, 360), (m.Larghezza, m.Altezza));
        using var l = new LettoreVideo(girato, 320, 180);
        Assert.Equal((320, 180), (l.LarghezzaUscita, l.AltezzaUscita));
        Assert.Equal(21, Numero(l, 21 / 30.0));
        using var a = Campioni.Copia(l.Leggi(0.5));
        using var l0 = new LettoreVideo(dritto, 320, 180);
        using var b = Campioni.Copia(l0.Leggi(0.5));
        Assert.True(Campioni.Somiglianza(a, b) > 33, $"{Campioni.Somiglianza(a, b)} dB");
    }

    [Fact]
    public void QuattroKA10BitHdr()
    {
        // HDR10 come quello dei telefoni: HEVC a 10 bit, BT.2020, curva PQ. Il bianco normale vale 203 nit.
        var file = Campioni.File("hdr.mp4");
        Campioni.Esegui("-i", Campioni.Video("per-hdr.mp4", 3840, 2160, 30, 20, new SKColor(128, 128, 128)), "-vf",
            "zscale=transfer=linear:npl=203,format=gbrpf32le,zscale=primaries=bt2020:transfer=smpte2084:matrix=bt2020nc:range=limited,format=yuv420p10le",
            "-c:v", "libx265", "-preset", "ultrafast", "-crf", "14", "-x265-params", "log-level=none",
            "-color_primaries", "bt2020", "-color_trc", "smpte2084", "-colorspace", "bt2020nc", "-tag:v", "hvc1", file);
        using var l = new LettoreVideo(file, 1920, 1080);
        Assert.True(l.Hdr);
        using var b = Campioni.Copia(l.Leggi(13 / 30.0));
        Assert.Equal(13, Campioni.LeggiNumero(b));
        var grigio = b.GetPixel(100, 100);
        Assert.InRange(grigio.Green, 95, 150); // senza la conversione verrebbe slavato
        Assert.InRange(Math.Abs(grigio.Red - grigio.Blue), 0, 4);
    }

    [Fact]
    public void ColoriGiusti()
    {
        var colore = new SKColor(200, 60, 30);
        using var l = new LettoreVideo(Campioni.Video("rosso.mp4", 1280, 720, 30, 5, colore));
        using var b = Campioni.Copia(l.Leggi(0));
        var c = b.GetPixel(20, 20);
        Assert.InRange(Math.Abs(c.Red - colore.Red), 0, 3);
        Assert.InRange(Math.Abs(c.Green - colore.Green), 0, 3);
        Assert.InRange(Math.Abs(c.Blue - colore.Blue), 0, 3);
    }

    [Fact]
    public async Task LaCopiaLeggeraMostraGliStessiFotogrammi()
    {
        var m = InfoMedia.Leggi(Campioni.Video("ventiquattro.mp4", 1920, 1080, 24, 120));
        using var vero = new LettoreVideo(m.Percorso);
        using var copia = new LettoreVideo(await Campioni.Copie.Video(m, 30, TestContext.Current.CancellationToken));
        Assert.Equal((960, 540), (copia.Larghezza, copia.Altezza));
        for (var k = 0; k < 150; k++) Assert.Equal(Numero(vero, k / 30.0), Numero(copia, k / 30.0));
    }

    [Theory]
    [InlineData("bip.mp3", "-c:a libmp3lame -q:a 4")]
    [InlineData("bip.m4a", "-c:a aac -b:a 128k")]
    [InlineData("bip.wav", "-c:a pcm_s16le")]
    public async Task AudioPrecisoDaOgniFormato(string nome, string codec)
    {
        var m = InfoMedia.Leggi(Campioni.Bip(nome, 20, codec.Split(' ')));
        Assert.Equal(TipoMateriale.Audio, m.Tipo);
        Assert.InRange(m.Durata, 19.9, 20.1);
        using var o = new OndaAudio(await Campioni.Copie.Audio(m, TestContext.Current.CancellationToken));
        foreach (var s in (int[])[0, 1, 10, 19])
        {
            var b = new float[4800 * 2];
            o.Leggi(s * 48000L - 2400, b);
            var primo = Array.FindIndex(b, x => Math.Abs(x) > 0.2f) / 2 - 2400;
            Assert.InRange(primo, -100, 100); // due millesimi di secondo
        }
    }

    // ───────────── Composizione ─────────────

    private static Progetto DueClip(string audio = "")
    {
        var p = Campioni.Importa(new Progetto(), Campioni.Video("blu.mp4", 1920, 1080, 30, 150, new SKColor(40, 70, 160)),
            Campioni.Video("verde.mp4", 1920, 1080, 30, 150, new SKColor(60, 140, 70)), Campioni.LogoDiProva);
        p = p.Fai(new ImpostaDissolvenza(30), new AggiungiClip("m1"), new AggiungiClip("m2"),
            new AggiungiGrafica(new ClipGrafica { Id = "", Materiale = "m3" }));
        if (audio == "") return p;
        p = Campioni.Importa(p, audio);
        return p.Fai(new AggiungiAudio(p.Materiali[^1].Id, Durata: 270));
    }

    [Fact]
    public void DissolvenzaELogo()
    {
        var p = DueClip();
        using var prima = Campioni.Disegna(p, 60);
        using var mezzo = Campioni.Disegna(p, 135);
        using var dopo = Campioni.Disegna(p, 200);
        Campioni.Salva(mezzo, Campioni.Foto("fase0-dissolvenza.png"));
        Assert.Equal(60, Campioni.LeggiNumero(prima));
        Assert.Equal(200 - 120, Campioni.LeggiNumero(dopo));
        SKColor a = prima.GetPixel(1500, 200), m = mezzo.GetPixel(1500, 200), d = dopo.GetPixel(1500, 200);
        Assert.InRange(m.Green, Math.Min(a.Green, d.Green) + 15, Math.Max(a.Green, d.Green) - 15);
        // Il logo è in basso a sinistra (anello d'ambra), e non a destra.
        Assert.NotEqual(prima.GetPixel(1919 - 33 - 65, 1080 - 32 - 130 + 2), prima.GetPixel(32 + 65, 1080 - 32 - 130 + 2));
        Assert.Equal(prima.GetPixel(1500, 200), prima.GetPixel(1850, 1000));
    }

    [Fact]
    public void FormatiEInquadrature()
    {
        var p = Campioni.Importa(new Progetto(), Campioni.Video("blu.mp4", 1920, 1080, 30, 150, new SKColor(40, 70, 160))).Fai(new AggiungiClip("m1"));
        using var verticale = Campioni.Disegna(p.Fai(ImpostaFormato.DaNome("9:16")), 77);
        Assert.Equal((1080, 1920), (verticale.Width, verticale.Height));
        Assert.True(verticale.GetPixel(5, 5).Blue > 120); // riempie: niente bande
        using var bande = Campioni.Disegna(p.Fai(ImpostaFormato.DaNome("9:16"), new InquadraClip(new Inquadratura { Modo = ModoInquadratura.Adatta })), 77);
        Assert.Equal(SKColors.Black, bande.GetPixel(540, 100));
        Assert.True(bande.GetPixel(40, 960).Blue > 120);
        // Zoom su un angolo: resta tutto coperto.
        using var angolo = Campioni.Disegna(p.Fai(new InquadraClip(new Inquadratura { Zoom = 3, CentroX = 0, CentroY = 1 })), 0);
        Assert.True(angolo.GetPixel(0, 1079).Blue > 120 && angolo.GetPixel(1919, 0).Blue > 120);
    }

    [Fact]
    public async Task QuelloCheSiVedeEQuelloCheEsce()
    {
        var p = DueClip(Campioni.Nota("nota.wav", 12));
        var stop = TestContext.Current.CancellationToken;
        var file = await Esportatore.Esporta(p, Campioni.File("uguale.mp4"), Campioni.Copie, stop: stop);
        var m = InfoMedia.Leggi(file);
        Assert.Equal((1920, 1080, 270), (m.Larghezza, m.Altezza, m.Fotogrammi(30)));
        foreach (var id in (string[])["m1", "m2"]) await Campioni.Copie.Video(p.Materiale(id), 30, stop);

        using var l = new LettoreVideo(file);
        using var piccolo = new LettoreVideo(file, 960, 540);
        foreach (var n in (int[])[0, 60, 121, 135, 149, 200, 269])
        {
            using var composto = Campioni.Disegna(p, n);
            using var esportato = Campioni.Copia(l.Leggi(n / 30.0));
            var s = Campioni.Somiglianza(composto, esportato);
            Assert.True(s > 36, $"fotogramma {n}: esportazione diversa dal compositore ({s:0.0} dB)");

            using var anteprima = Campioni.Disegna(p, n, 960, Campioni.Copie);
            using var ridotto = Campioni.Copia(piccolo.Leggi(n / 30.0));
            s = Campioni.Somiglianza(anteprima, ridotto);
            Assert.True(s > 30, $"fotogramma {n}: anteprima diversa dall'esportazione ({s:0.0} dB)");
        }
    }

    [Fact]
    public async Task NonSovrascriveENonLasciaPezzi()
    {
        var p = Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, Campioni.Video("piccolo.mp4", 320, 180, 30, 60)).Fai(new AggiungiClip("m1"));
        var cartella = Campioni.File("uscite");
        var stop = TestContext.Current.CancellationToken;
        var uno = await Esportatore.Esporta(p, Path.Combine(cartella, "video.mp4"), Campioni.Copie, stop: stop);
        var due = await Esportatore.Esporta(p, Path.Combine(cartella, "video.mp4"), Campioni.Copie, qualita: Qualita.Veloce, stop: stop);
        Assert.Equal(["video (2).mp4", "video.mp4"], Directory.GetFiles(cartella).Select(Path.GetFileName).Order());
        Assert.NotEqual(uno, due);

        using var ferma = new CancellationTokenSource();
        var avanza = new Progress(x => { if (x > 0.2) ferma.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Esportatore.Esporta(p, Path.Combine(cartella, "video.mp4"), Campioni.Copie, avanzamento: avanza, stop: ferma.Token));
        Assert.Equal(2, Directory.GetFiles(cartella).Length);
    }

    private sealed class Progress(Action<double> a) : IProgress<double> { public void Report(double v) => a(v); }

    // ───────────── Audio a tempo ─────────────

    [Fact]
    public async Task DopoDieciMinutiAudioEVideoSonoInsieme()
    {
        // Cento clip di 6,5 secondi con dissolvenze: un errore che si somma si vedrebbe in fondo.
        var stop = TestContext.Current.CancellationToken;
        var bip = Campioni.Bip("bip-video.wav", 7, "-c:a", "pcm_s16le");
        var video = Campioni.Video("con-bip.mp4", 320, 180, 30, 210, audio: bip);
        var p = Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, video).Fai(new ImpostaDissolvenza(15));
        p = p.Fai([.. Enumerable.Range(0, 100).Select(_ => new AggiungiClip("m1", Durata: 195))]);
        Assert.Equal(100 * 195 - 99 * 15, new LineaTempo(p).Durata);
        var file = await Esportatore.Esporta(p, Campioni.File("dieci-minuti.mp4"), Campioni.Copie, stop: stop);

        var m = InfoMedia.Leggi(file);
        using var l = new LettoreVideo(file);
        using var o = new OndaAudio(await Campioni.Copie.Audio(m, stop));
        foreach (var i in (int[])[0, 50, 99])
        {
            // Il bip del terzo secondo di ogni clip suona insieme al suo fotogramma 90.
            var atteso = i * 180 + 90;
            Assert.Equal(90, Numero(l, atteso / 30.0));
            var b = new float[9600 * 2];
            o.Leggi(atteso * 1600L - 4800, b);
            var scarto = Array.FindIndex(b, x => Math.Abs(x) > 0.2f) / 2 - 4800;
            Assert.True(Math.Abs(scarto) < 480, $"clip {i}: scarto di {scarto / 48.0:0.0} ms");
        }
    }

    [Fact]
    public async Task MusicaVolumeESfumature()
    {
        var p = DueClip(Campioni.Nota("nota.wav", 12));
        p = p.Fai(new ModificaAudio(p.Audio[0].Id, Volume: 0.5, Entrata: 30, Uscita: 30));
        using var mixer = await Mixer.Crea(p, Campioni.Copie, TestContext.Current.CancellationToken);
        float Forza(int fotogramma)
        {
            var b = new float[1600 * 2];
            mixer.Mescola(fotogramma * 1600L, b);
            return b.Max();
        }
        var piena = Forza(135);
        Assert.True(piena > 0.01);
        Assert.InRange(Forza(0) / piena, 0, 0.1);
        Assert.InRange(Forza(269) / piena, 0, 0.1);
        Assert.Equal(270 * 1600, mixer.Campioni);
    }
}
