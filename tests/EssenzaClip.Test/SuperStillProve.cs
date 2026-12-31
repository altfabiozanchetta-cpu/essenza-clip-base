using System.Diagnostics;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Super still. Il campione porta il suo numero in mezzo: con la sagoma intorno al numero si vede chi è fermo e chi si muove.</summary>
public class SuperStillProve(ITestOutputHelper uscita)
{
    private static readonly PuntoSagoma[] Mezzo = [new(0.2, 0.2), new(0.8, 0.2), new(0.8, 0.8), new(0.2, 0.8)], Angolo = [new(-0.1, -0.1), new(0.15, -0.1), new(0.15, 0.15), new(-0.1, 0.15)];

    private static string Mosso(string nome = "still.mp4") => Campioni.Video(nome, 320, 180, 30, 120, codec: ["-c:v", "libx264", "-preset", "veryfast", "-crf", "14", "-g", "60"]);

    private static Progetto Una(string? file = null) => Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, file ?? Mosso()).Fai(new AggiungiClip("m1", null, 10, 60));

    private static SuperStill S(PuntoSagoma[] sagoma, int istante = 40, bool sfondo = false) => new() { Istante = istante, Sagoma = [.. sagoma], SfondoFermo = sfondo };

    private static int[] Numeri(Progetto p, int da, int a, CopieLeggere? copie = null)
    {
        using var s = new Sorgenti(copie);
        using var b = new SKBitmap(new SKImageInfo(320, 180, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(b);
        var comp = new Compositore(p, s);
        return [.. Enumerable.Range(da, a - da).Select(n => { comp.Disegna(c, 320, 180, n); return Campioni.LeggiNumero(b); })];
    }

    [Fact]
    public async Task ChiRestaFermoEChiSiMuove()
    {
        var p = Una();
        var id = p.Video[0].Id;
        int[] fermi = [.. Enumerable.Repeat(40, 60)], mossi = [.. Enumerable.Range(10, 60)];
        Assert.Equal(fermi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Mezzo))), 0, 60));
        Assert.Equal(mossi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Angolo))), 0, 60));
        Assert.Equal(mossi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Mezzo, sfondo: true))), 0, 60));
        Assert.Equal(fermi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Angolo, sfondo: true))), 0, 60));
        // La parte che si muove va anche al contrario, e l'altra resta lì.
        Assert.Equal(mossi.Reverse(), Numeri(p.Fai(new ImpostaSuperStill(id, S(Angolo)), new ImpostaAndatura(id, AlContrario: true)), 0, 60));
        await Campioni.Copie.Video(p.Materiali[0], 30);
        Assert.Equal(fermi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Mezzo))), 0, 60, Campioni.Copie));
        // Divisa, non cambia niente. Tolto, torna com'era.
        Assert.Equal(fermi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Mezzo)), new DividiClip(id, 25)), 0, 60));
        Assert.Equal(mossi, Numeri(p.Fai(new ImpostaSuperStill(id, S(Mezzo)), new ImpostaSuperStill(id, null)), 0, 60));
    }

    [Fact]
    public void LaParteFermaEIdenticaAnchePuntoPerPunto()
    {
        var f = Campioni.File("still-grana.mp4");
        if (!File.Exists(f)) Campioni.Esegui("-f", "lavfi", "-i", "testsrc2=s=320x180:r=30:d=3,noise=alls=30:allf=t", "-c:v", "libx264", "-preset", "veryfast", "-crf", "16", "-pix_fmt", "yuv420p", f);
        var p = Una(f);
        var id = p.Video[0].Id;
        p = p.Fai(new ImpostaSuperStill(id, S(Mezzo) with { Bordo = 0.01 }));
        using var prima = Campioni.Disegna(p, 0);
        foreach (var n in new[] { 1, 17, 59 })
        {
            using var b = Campioni.Disegna(p, n);
            var (dentro, fuori) = (0, 0);
            for (var y = 0; y < 180; y++)
                for (var x = 0; x < 320; x++)
                {
                    var diverso = b.GetPixel(x, y) != prima.GetPixel(x, y) ? 1 : 0;
                    if (x is > 90 and < 230 && y is > 50 and < 130) dentro += diverso;
                    if (x is < 40 or > 280) fuori += diverso;
                }
            Assert.Equal(0, dentro);
            Assert.True(fuori > 5000, $"fuori dalla sagoma si muove: {fuori}");
        }
        // Dentro c'è proprio il fotogramma scelto.
        using var solo = Campioni.Disegna(p.Fai(new ImpostaSuperStill(id, null)), 30);
        Assert.Equal(solo.GetPixel(160, 90), prima.GetPixel(160, 90));
    }

    [Fact]
    public void NelloStoryboardSalvatoERiletto()
    {
        var p = Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, Mosso(), Campioni.Nota("nota-still.wav", 4)).Fai(new AggiungiAudio("m2"), new ProponiCopione());
        var s = p.Copione!.Scene[0].Id;
        p = p.Fai(new MettiRipresa(s, "m1"));
        var r = p.Copione!.Scene[0].Riprese[0].Id;
        p = p.Fai(new ImpostaSuperStill(r, S(Mezzo)));
        Assert.All(Numeri(Storyboard.Calcola(p, false), 0, 90), n => Assert.Equal(40, n));
        var file = Campioni.File("still.eclip");
        FileProgetto.Scrivi(file, p);
        var letto = FileProgetto.Leggi(file).Copione!.Scene[0].Riprese[0].Still!;
        Assert.Equal((40, false, SuperStill.BordoSolito), (letto.Istante, letto.SfondoFermo, letto.Bordo));
        Assert.Equal(Mezzo, letto.Sagoma);
        // Un'altra clip al suo posto non eredita la sagoma.
        Assert.Null(p.Fai(new MettiKeyFrame(s, [EssenzaClip.Motore.Media.InfoMedia.Leggi(Mosso("still-altra.mp4"))], r)).Copione!.Scene[0].Riprese[0].Still);
    }

    [Fact]
    public void GliErroriSiDicono()
    {
        var p = Una();
        var id = p.Video[0].Id;
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaSuperStill(id, S(Mezzo[..2]))));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaSuperStill(id, S(Mezzo, 500))));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaSuperStill(id, S([new(double.NaN, 0), .. Mezzo]))));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaSuperStill("v99", S(Mezzo))));
    }

    [Fact]
    public void MisuraSuperStill()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ESSENZA_CLIP_MISURE") == "1", "Misure: ESSENZA_CLIP_MISURE=1");
        var f = Campioni.File("still-vero.mp4");
        if (!File.Exists(f)) Campioni.Esegui("-f", "lavfi", "-i", "testsrc2=s=1920x1080:r=30:d=4", "-c:v", "libx264", "-preset", "veryfast", "-b:v", "12M", "-pix_fmt", "yuv420p", f);
        var p = Campioni.Importa(new Progetto(), f).Fai(new AggiungiClip("m1"));
        foreach (var con in new[] { false, true })
        {
            var q = con ? p.Fai(new ImpostaSuperStill(p.Video[0].Id, S(Mezzo))) : p;
            using var s = new Sorgenti();
            using var b = new SKBitmap(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var c = new SKCanvas(b);
            var comp = new Compositore(q, s);
            var tempi = new List<double>();
            for (var n = 0; n < 110; n++) { var t = Stopwatch.StartNew(); comp.Disegna(c, 1920, 1080, n); tempi.Add(t.Elapsed.TotalMilliseconds); }
            uscita.WriteLine($"Full HD {(con ? "con" : "senza")} super still: media {tempi.Skip(1).Average():0.0} ms, primo {tempi[0]:0} ms, peggiore poi {tempi.Skip(1).Max():0} ms");
        }
    }
}
