using System.Diagnostics;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Velocità, al contrario, accelerazione. Ogni fotogramma dei campioni porta il suo numero: si guarda quale esce.</summary>
public class AndaturaProve(ITestOutputHelper uscita)
{
    private static string Numerato(string nome = "andatura.mp4", int fotogrammi = 150, params string[] codec) =>
        Campioni.Video(nome, 320, 180, 30, fotogrammi, codec: codec.Length > 0 ? codec : ["-c:v", "libx264", "-preset", "veryfast", "-crf", "14", "-g", "250"]);

    private static int[] Numeri(Progetto p, int da, int a, CopieLeggere? copie = null)
    {
        using var s = new Sorgenti(copie);
        using var b = new SKBitmap(new SKImageInfo(320, 180, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var c = new SKCanvas(b);
        var comp = new Compositore(p, s);
        return [.. Enumerable.Range(da, a - da).Select(n => { comp.Disegna(c, 320, 180, n); return Campioni.LeggiNumero(b); })];
    }

    private static Progetto Una(int inizio = 0, int durata = 150, string? file = null) =>
        Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, file ?? Numerato()).Fai(new AggiungiClip("m1", null, inizio, durata));

    private static Progetto Con(Progetto p, double? velocita = null, bool? contrario = null, double? accelerazione = null) => p.Fai(new ImpostaAndatura(p.Video[0].Id, velocita, contrario, accelerazione));

    [Fact]
    public async Task AlContrarioEscePrimaLUltimo()
    {
        var p = Con(Una(20, 100), contrario: true);
        Assert.Equal((119, 100), (p.Video[0].Inizio, p.Video[0].Durata));
        var attesi = Enumerable.Range(0, 100).Select(n => 119 - n).ToArray();
        Assert.Equal(attesi, Numeri(p, 0, 100));
        await Campioni.Copie.Video(p.Materiali[0], 30);
        Assert.Equal(attesi, Numeri(p, 0, 100, Campioni.Copie)); // anche con la copia leggera dell'anteprima
        // Girata due volte torna com'era.
        Assert.Equal((20, false), (Con(p, contrario: false).Video[0].Inizio, Con(p, contrario: false).Video[0].AlContrario));
    }

    [Fact]
    public void ConFotogrammiBAndandoASaltiESenzaIndice()
    {
        var file = Numerato("andatura-b.mp4", 150, "-c:v", "libx264", "-bf", "4", "-g", "60", "-crf", "14");
        using var v = new LettoreVideo(file);
        int Indietro(int n) { using var b = Campioni.Copia(v.LeggiIndietro(n / 30.0)); return Campioni.LeggiNumero(b); }
        int Avanti(int n) { using var b = Campioni.Copia(v.Leggi(n / 30.0)); return Campioni.LeggiNumero(b); }
        for (var n = 149; n >= 0; n--) Assert.Equal(n, Indietro(n));
        // Avanti e indietro mescolati, come trascinando la testina.
        var caso = new Random(7);
        for (var i = 0; i < 60; i++)
        {
            var n = caso.Next(3, 146);
            Assert.Equal(n, Indietro(n));
            Assert.Equal(n - 1, Indietro(n - 1));
            Assert.Equal(n + 2, Avanti(n + 2));
            Assert.Equal(n + 3, Avanti(n + 3));
            Assert.Equal(n - 3, Avanti(n - 3));
        }
        Assert.Equal(149, Indietro(500));
    }

    [Fact]
    public void LAccelerazioneConsumaLoStessoPezzo()
    {
        foreach (var contrario in new[] { false, true })
            foreach (var a in new[] { 0.65, -0.65, 0.9 })
            {
                var n = Numeri(Con(Una(20, 100), contrario: contrario, accelerazione: a), 0, 100);
                Assert.Equal(contrario ? 119 : 20, n[0]);
                Assert.InRange(n[^1], contrario ? 20 : 117, contrario ? 22 : 119);
                var passi = n.Zip(n.Skip(1), (x, y) => Math.Abs(y - x)).ToArray();
                Assert.All(n.Zip(n.Skip(1)), x => Assert.True(contrario ? x.Second <= x.First : x.Second >= x.First)); // mai un passo indietro
                double Media(int da) => passi.Skip(da).Take(20).Average();
                Assert.True(a > 0 ? Media(0) < 0.6 && Media(75) > 1.3 : Media(0) > 1.3 && Media(75) < 0.6);
            }
    }

    [Fact]
    public void DivisaNonCambiaQuelloCheSiVede()
    {
        foreach (var (v, contrario, a) in ((double, bool, double)[])[(1, true, 0), (1, false, 0.65), (1, true, -0.65), (0.5, true, 0), (1.4, false, 0.5), (1.4, true, 0.9)])
        {
            var p = Con(Una(contrario ? 45 : 0, 100), v, contrario, a);
            var intera = Numeri(p, 0, 100);
            foreach (var punto in new[] { 7, 50, 93 })
            {
                var pezzi = Numeri(p.Fai(new DividiClip(p.Video[0].Id, punto)), 0, 100);
                Assert.All(intera.Zip(pezzi), x => Assert.InRange(x.Second, x.First - 1, x.First + 1));
            }
        }
    }

    [Fact]
    public void SeIlFileNonBasta()
    {
        // Senza musica si accorcia; con la musica resta ferma in fondo, e lo dice.
        var p = Con(Una(), 2);
        Assert.Equal((75, false), (p.Video[0].Durata, p.Video[0].FermaInFondo));
        var q = Con(Campioni.Importa(Una(), Campioni.Nota("nota-andatura.wav", 5)).Fai(new AggiungiAudio("m3")), 2, true);
        Assert.Equal((150, true), (q.Video[0].Durata, q.Video[0].FermaInFondo));
        var n = Numeri(q, 0, 150);
        Assert.Equal(149, n[0]);
        Assert.Equal(0, n[149]);
        Assert.Contains(EssenzaClip.Motore.Racconto.Avvisi(q), x => x.Contains("resta ferma negli ultimi 2,5") || x.Contains("resta ferma negli ultimi 2.5"));
        // Tornando normale non è più ferma.
        Assert.False(Con(q, 1).Video[0].FermaInFondo);
        // Anche divisa dove è già ferma.
        Assert.Equal(n, Numeri(q.Fai(new DividiClip(q.Video[0].Id, 100)), 0, 150));
    }

    [Fact]
    public void NelleDissolvenzeOgnunaHaIlSuoFotogramma()
    {
        // Due pezzi dello stesso file, uno al contrario: non si rubano il posto.
        var p = Una(0, 60).Fai(new AggiungiClip("m1", null, 60, 60), new ImpostaDissolvenza(20));
        p = Con(p, contrario: true);
        var n = Numeri(p, 0, 100);
        Assert.Equal(Enumerable.Range(0, 40).Select(i => 59 - i), n[..40]);
        Assert.Equal(Enumerable.Range(80, 40), n[60..]);
    }

    [Fact]
    public void ITagliConIlMouseVannoNelVersoGiusto()
    {
        var p = Con(Una(30, 60), contrario: true); // si vede da 89 a 30
        var id = p.Video[0].Id;
        Assert.Equal(new TagliaClip(id, 79, 50), Ritocco.Sinistra(p, id, 10));
        Assert.Equal(new TagliaClip(id, 149, 120), Ritocco.Sinistra(p, id, -5000));
        Assert.Equal(new TagliaClip(id, 89, 90), Ritocco.Destra(p, id, 5000));
        foreach (var v in new[] { 0.5, 0.85, 1.3, 2 })
            for (var d = -200; d <= 200; d += 7)
            {
                var q = Con(p, v);
                q = q.Fai(Ritocco.Destra(q, id, d));
                q.Fai(Ritocco.Sinistra(q, id, d), Ritocco.Sinistra(q, id, -d)); // un errore qui vuol dire fuori dal file
            }
    }

    [Fact]
    public void NelloStoryboardENelMontaggio()
    {
        var p = Campioni.Importa(new Progetto { Larghezza = 320, Altezza = 180 }, Numerato(), Campioni.Nota("nota-andatura-s.wav", 8)).Fai(new AggiungiAudio("m2"), new ProponiCopione());
        var s = p.Copione!.Scene[0].Id;
        p = p.Fai(new MettiRipresa(s, "m1"), new MettiRipresa(s, "m1", Inizio: 10));
        var r = p.Copione!.Scene[0].Riprese;
        p = p.Fai(new ImpostaAndatura(r[0].Id, AlContrario: true, Accelerazione: 0.65), new ImpostaAndatura(r[1].Id, 0.5));
        var visto = Numeri(Storyboard.Calcola(p, false), 0, 240);
        Assert.Equal(119, visto[0]);
        Assert.InRange(visto[119], 0, 2);
        Assert.Equal((10, 69), (visto[120], visto[239]));
        // Un'altra clip al suo posto riparte normale; con lo Scambia l'andatura segue la clip.
        Assert.True(p.Fai(new MettiKeyFrame(s, [InfoMedia.Leggi(Numerato("andatura-altra.mp4"))], r[0].Id)).Copione!.Scene[0].Riprese[0].Andatura.Normale);
        var alt = p.Fai(new MettiAlternativa(r[0].Id, "m1"));
        alt = alt.Fai(new ScambiaAlternativa(alt.Copione!.Scene[0].Riprese[0].Alternative[0].Ripresa.Id));
        Assert.True(alt.Copione!.Scene[0].Riprese[0].Andatura.Normale);
        Assert.True(alt.Copione!.Scene[0].Riprese[0].Alternative[0].Ripresa.Andatura.AlContrario);
        // Salvato e riletto.
        var file = Campioni.File("andatura.eclip");
        FileProgetto.Scrivi(file, p);
        Assert.Equal(r.Count, FileProgetto.Leggi(file).Copione!.Scene[0].Riprese.Count);
        Assert.Equal(new Andatura(1, true, 0.65), FileProgetto.Leggi(file).Copione!.Scene[0].Riprese[0].Andatura);
    }

    [Fact]
    public async Task MisuraAlContrario()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ESSENZA_CLIP_MISURE") == "1", "Misure: ESSENZA_CLIP_MISURE=1");
        // Il caso peggiore: Full HD con grana e un solo fotogramma chiave ogni 250.
        var f = Campioni.File("andatura-vera.mp4");
        if (!File.Exists(f)) Campioni.Esegui("-f", "lavfi", "-i", "testsrc2=s=1920x1080:r=30:d=9,noise=alls=12:allf=t", "-c:v", "libx264", "-preset", "veryfast", "-b:v", "16M", "-g", "250", "-pix_fmt", "yuv420p", f);
        var p = Campioni.Importa(new Progetto(), f).Fai(new AggiungiClip("m1"));
        await Campioni.Copie.Video(p.Materiali[0], 30);
        foreach (var (nome, copie, l, a) in ((string, CopieLeggere?, int, int)[])[("anteprima", Campioni.Copie, 960, 540), ("anteprima senza copia", null, 960, 540), ("esportazione", null, 1920, 1080)])
            foreach (var contrario in new[] { false, true })
            {
                var q = contrario ? Con(p, contrario: true) : p;
                using var s = new Sorgenti(copie);
                using var b = new SKBitmap(new SKImageInfo(l, a, SKColorType.Bgra8888, SKAlphaType.Premul));
                using var c = new SKCanvas(b);
                var comp = new Compositore(q, s);
                var tempi = new List<double>();
                for (var n = 0; n < q.Video[0].Durata; n++) { var t = Stopwatch.StartNew(); comp.Disegna(c, l, a, n); tempi.Add(t.Elapsed.TotalMilliseconds); }
                uscita.WriteLine($"{nome}, {(contrario ? "al contrario" : "avanti")}: media {tempi.Average():0.0} ms, peggiore {tempi.Max():0} ms, oltre 33 ms: {tempi.Count(x => x > 33)} su {tempi.Count}");
                if (contrario && copie is not null) Assert.True(tempi.Average() < 20);
            }
    }
}
