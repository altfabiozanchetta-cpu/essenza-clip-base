using System.Diagnostics;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>
/// Le misure di qualità del piano. Dipendono dal PC e da cos'altro sta facendo: partono solo con ESSENZA_CLIP_MISURE=1,
/// da sole e compilate in Release.
/// </summary>
public class MisureProve(ITestOutputHelper uscita)
{
    private static readonly bool Attive = Environment.GetEnvironmentVariable("ESSENZA_CLIP_MISURE") == "1";

    /// <summary>Tre clip Full HD con movimento e grana (difficili da comprimere, come un video vero), dissolvenze, logo e musica.</summary>
    /// <param name="ricco">Anche movimento di camera in ogni clip e scritte per tutto il tempo: canzone, traduzione e un titolo.</param>
    private static async Task<Progetto> Vero(bool copie, bool ricco = false)
    {
        var clip = Enumerable.Range(1, 3).Select(i =>
        {
            var f = Campioni.File($"vero{i}.mp4");
            if (!File.Exists(f))
                Campioni.Esegui("-f", "lavfi", "-i", $"testsrc2=s=1920x1080:r=30:d=20,hue=h={i * 100},noise=alls=12:allf=t", "-f", "lavfi", "-i", $"sine=frequency={200 * i}:d=20",
                    "-c:v", "libx264", "-preset", "veryfast", "-b:v", "16M", "-g", "250", "-pix_fmt", "yuv420p", "-c:a", "aac", f);
            return f;
        }).ToArray();
        var p = Campioni.Importa(new Progetto(), [.. clip, Campioni.LogoDiProva, Campioni.Nota("musica.mp3", 50)]);
        p = p.Fai(new ImpostaDissolvenza(30), new AggiungiClip("m1"), new AggiungiClip("m2"), new AggiungiClip("m3"), new AudioClip(Volume: 0.3),
            new AggiungiAudio("m5"), new AdattaAllaMusica(), new AggiungiGrafica(new ClipGrafica { Id = "", Materiale = "m4" }));
        if (ricco)
        {
            var righe = Enumerable.Range(1, 12).Select(i => new RigaTesto($"Questa è la riga {i} della canzone", null, null)).ToList();
            p = p.Fai(new MuoviClip(new Movimento { Tipo = TipoMovimento.Avvicina }, Alterna: true), new MettiTesti(righe), new MettiTraduzione([.. righe.Select(r => r.Testo.Replace("Questa è la riga", "This is line"))]),
                new AggiungiTesto("Sera d'inverno", 30, 1200, "Titolo"));
        }
        if (copie) foreach (var id in (string[])["m1", "m2", "m3"]) await Campioni.Copie.Video(p.Materiale(id), 30);
        return p;
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task Anteprima(bool ricco)
    {
        Assert.SkipUnless(Attive, "Misure: ESSENZA_CLIP_MISURE=1");
        await Vero(false);
        var crono = Stopwatch.StartNew();
        var p = await Vero(true, ricco);
        var linea = new LineaTempo(p);
        uscita.WriteLine($"copie leggere pronte in {crono.Elapsed.TotalSeconds:0.0} s (60 s di video), montaggio di {linea.Durata} fotogrammi");

        // 1. Quanto costa comporre un fotogramma dell'anteprima.
        using (var s = new Sorgenti(Campioni.Copie))
        using (var b = new SKBitmap(new SKImageInfo(960, 540, SKColorType.Bgra8888, SKAlphaType.Premul)))
        using (var c = new SKCanvas(b))
        {
            var comp = new Compositore(p, s);
            var tempi = new List<double>();
            for (var n = 0; n < linea.Durata; n++)
            {
                crono.Restart();
                comp.Disegna(c, 960, 540, n);
                tempi.Add(crono.Elapsed.TotalMilliseconds);
            }
            var inDissolvenza = Enumerable.Range(0, linea.Durata).Where(n => linea.Visibili(n).Count() == 2).Select(n => tempi[n]).ToList();
            uscita.WriteLine($"comporre: media {tempi.Average():0.0} ms, in dissolvenza {inDissolvenza.Average():0.0} ms, peggiore {tempi.Max():0.0} ms (limite 33 ms)");

            // 2. Salti a caso.
            var caso = new Random(3);
            var salti = new List<double>();
            for (var i = 0; i < 60; i++)
            {
                var n = caso.Next(linea.Durata);
                crono.Restart();
                comp.Disegna(c, 960, 540, n);
                salti.Add(crono.Elapsed.TotalMilliseconds);
            }
            uscita.WriteLine($"salti: media {salti.Average():0} ms, peggiore {salti.Max():0} ms (limite 200 ms)");
            Assert.True(salti.Max() < 200);
        }

        // 3. Riproduzione vera, a tempo con la scheda audio (muta).
        using var r = new Riproduttore(p, Campioni.Copie);
        var finito = new TaskCompletionSource();
        r.Finito += () => finito.TrySetResult();
        var visti = new List<(int Fotogramma, double Ritardo)>();
        await r.Riproduci(muto: true);
        crono.Restart();
        while (!finito.Task.IsCompleted && crono.Elapsed.TotalSeconds < 80)
        {
            r.Prendi((_, n) => visti.Add((n, (r.Posizione - n) * 1000.0 / 30)));
            await Task.Delay(4, TestContext.Current.CancellationToken);
        }
        uscita.WriteLine($"riproduzione: {crono.Elapsed.TotalSeconds:0.0} s per {linea.Durata / 30.0:0.0} s; mostrati {visti.Count} su {linea.Durata}, saltati {r.Saltati}; " +
                         $"ritardo peggiore {visti.Max(v => v.Ritardo):0} ms");
        Assert.True(finito.Task.IsCompleted);
        Assert.Equal(visti.Select(v => v.Fotogramma).Order(), visti.Select(v => v.Fotogramma));
        Assert.True(visti.Count > linea.Durata * 0.98, $"troppi fotogrammi saltati: {linea.Durata - visti.Count}");
    }

    [Fact]
    public async Task Lettura()
    {
        Assert.SkipUnless(Attive, "Misure: ESSENZA_CLIP_MISURE=1");
        var p = await Vero(false);
        foreach (var (l, a) in ((int, int)[])[(0, 0), (960, 540)])
        {
            using var v = new LettoreVideo(p.Materiali[0].Percorso, l, a);
            var crono = Stopwatch.StartNew();
            for (var n = 0; n < 600; n++) v.Leggi(n / 30.0);
            uscita.WriteLine($"lettura {v.LarghezzaUscita}x{v.AltezzaUscita}: {crono.Elapsed.TotalMilliseconds / 600:0.0} ms a fotogramma");
        }
        using var s = new Sorgenti();
        using var b = new SKBitmap(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(b);
        var comp = new Compositore(p, s);
        var orologio = Stopwatch.StartNew();
        for (var n = 0; n < 600; n++) comp.Disegna(c, 1920, 1080, n);
        uscita.WriteLine($"comporre in Full HD: {orologio.Elapsed.TotalMilliseconds / 600:0.0} ms a fotogramma");
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task Esportazione(bool ricco)
    {
        Assert.SkipUnless(Attive, "Misure: ESSENZA_CLIP_MISURE=1");
        var p = await Vero(false, ricco);
        var durata = new LineaTempo(p).Durata / 30.0;
        foreach (var q in Enum.GetValues<Qualita>())
        {
            var crono = Stopwatch.StartNew();
            var f = await Esportatore.Esporta(p, Campioni.File($"misura-{q}-{ricco}.mp4"), Campioni.Copie, qualita: q, stop: TestContext.Current.CancellationToken);
            var t = crono.Elapsed.TotalSeconds;
            uscita.WriteLine($"esportazione {q}: {t:0.0} s per {durata:0.0} s di Full HD ({durata / t:0.0} volte il tempo reale), {new FileInfo(f).Length / 1e6:0} MB");
            Assert.True(t < durata);
        }
    }
}
