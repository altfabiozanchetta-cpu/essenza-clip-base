using System.Diagnostics;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>
/// Un progetto vero, solo letto: ESSENZA_CLIP_PROGETTO dice quale (sempre una copia), ESSENZA_CLIP_TRATTO i fotogrammi «da-a».
/// I campioni costruiti non bastano per misurare la velocità.
/// </summary>
public class ProgettoVeroProve(ITestOutputHelper uscita)
{
    private static readonly string? File = Environment.GetEnvironmentVariable("ESSENZA_CLIP_PROGETTO");

    private static (Progetto, int Da, int A) Leggi()
    {
        Assert.SkipUnless(File is not null, "Progetto vero: ESSENZA_CLIP_PROGETTO");
        var p = FileProgetto.Leggi(File!);
        Assert.Empty(FileProgetto.Mancanti(p));
        var t = Environment.GetEnvironmentVariable("ESSENZA_CLIP_TRATTO")?.Split('-').Select(int.Parse).ToArray() ?? [0, new LineaTempo(p).Durata];
        return (p, t[0], t[1]);
    }

    /// <summary>Le copie leggere delle sole clip che servono al tratto.</summary>
    private static async Task Copie(Progetto p, int da, int a)
    {
        var usati = new LineaTempo(p).Tratti.Where(t => t.Da < a && t.A > da).Select(t => t.Clip.Materiale).Concat(p.Trasparenze.Select(t => t.Materiale).OfType<string>());
        foreach (var m in usati.Distinct().Select(p.Materiale).Where(m => m.Tipo == TipoMateriale.Video)) await Campioni.Copie.Video(m, p.Fps);
    }

    /// <summary>Otto fotogrammi del tratto in un foglio solo, accanto al progetto.</summary>
    [Fact]
    public void Foglio()
    {
        var (p, da, a) = Leggi();
        using var s = new Sorgenti();
        var comp = new Compositore(p, s);
        using var foglio = new SKBitmap(1920, 540 * 4);
        using var tela = new SKCanvas(foglio);
        using var b = new SKBitmap(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(b);
        for (var i = 0; i < 8; i++)
        {
            comp.Disegna(c, 1920, 1080, da + (a - da) * i / 8);
            using var im = SKImage.FromBitmap(b);
            tela.DrawImage(im, SKRect.Create(i % 2 * 960, i / 2 * 540, 960, 540), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        Campioni.Salva(foglio, Path.ChangeExtension(File!, $".{da}.png"));
    }

    [Fact]
    public async Task Anteprima()
    {
        var (p, da, a) = Leggi();
        await Copie(p, da, a);
        using (var s = new Sorgenti(Campioni.Copie))
        using (var b = new SKBitmap(new SKImageInfo(960, 540, SKColorType.Bgra8888, SKAlphaType.Premul)))
        using (var c = new SKCanvas(b))
        {
            var comp = new Compositore(p, s);
            comp.Disegna(c, 960, 540, da);
            var tempi = new List<double>();
            for (var n = da; n < a; n++) { var t = Stopwatch.GetTimestamp(); comp.Disegna(c, 960, 540, n); tempi.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds); }
            uscita.WriteLine($"comporre: media {tempi.Average():0.0} ms, uno su cento oltre {tempi.Order().ElementAt(tempi.Count * 99 / 100):0.0} ms, peggiore {tempi.Max():0.0} ms (limite 33)");
        }

        using var r = new Riproduttore(p, Campioni.Copie);
        r.Vai(da);
        var visti = new List<int>();
        await r.Riproduci(muto: true, fino: a);
        var crono = Stopwatch.StartNew();
        while (r.InMoto && crono.Elapsed.TotalSeconds < (a - da) / (double)p.Fps + 5)
        {
            r.Prendi((_, n) => visti.Add(n));
            await Task.Delay(4, TestContext.Current.CancellationToken);
        }
        var buchi = visti.Zip(visti.Skip(1), (x, y) => y - x - 1).ToList();
        uscita.WriteLine($"riproduzione: mostrati {visti.Count} su {a - da}, saltati di fila al massimo {buchi.Max()}");
        Assert.True(buchi.Max() < 2);
        Assert.True(visti.Count > (a - da) * 0.98);
    }

    /// <summary>Quanto ci mette l'esportazione «Buona» di tutto il progetto. Il file resta accanto al progetto, con un nome nuovo.</summary>
    [Fact]
    public async Task Esportazione()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ESSENZA_CLIP_ESPORTA") == "1", "Esportazione vera: ESSENZA_CLIP_ESPORTA=1");
        var (p, _, _) = Leggi();
        var crono = Stopwatch.StartNew();
        var f = await Esportatore.Esporta(p, Path.ChangeExtension(File!, ".mp4"), Campioni.Copie, stop: TestContext.Current.CancellationToken);
        uscita.WriteLine($"esportazione: {crono.Elapsed.TotalSeconds:0.0} s per {new LineaTempo(p).Durata / (double)p.Fps:0.0} s di video, {f}");
    }
}
