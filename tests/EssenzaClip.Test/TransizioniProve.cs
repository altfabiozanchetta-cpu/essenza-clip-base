using System.Diagnostics;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>I passaggi fra le clip: come si vedono, e che non spostano niente.</summary>
public class TransizioniProve(ITestOutputHelper uscita)
{
    private static readonly SKColor Prima = new(200, 90, 60), Dopo = new(60, 110, 200);

    private static string Scena(string nome, SKColor fondo)
    {
        var file = Campioni.File(nome);
        if (File.Exists(file)) return file;
        using var b = new SKBitmap(1280, 720);
        using (var c = new SKCanvas(b))
        {
            c.Clear(fondo);
            using var chiaro = new SKPaint { Color = SKColors.Ivory, IsAntialias = true };
            for (var i = 0; i < 6; i++) c.DrawCircle(110 + i * 212, 360, 60, chiaro);
        }
        Campioni.Salva(b, file);
        return file;
    }

    /// <summary>Due immagini di cento fotogrammi; il passaggio di trenta comincia a 100. Con la musica.</summary>
    private static Progetto Due(TipoTransizione tipo, Verso verso = Verso.Destra, int durata = 30)
    {
        var p = Campioni.Importa(new Progetto(), Scena("passaggio-a.png", Prima), Scena("passaggio-b.png", Dopo), Campioni.Nota("nota-passaggi.wav", 10));
        p = p.Fai(new AggiungiClip("m1", null, 0, 100), new AggiungiClip("m2", null, 0, 100), new AggiungiAudio("m3", Durata: 200));
        return p.Fai(new ImpostaTransizione(p.Video[1].Id, tipo, durata, verso));
    }

    private static readonly SKPointI[] Angoli = [new(2, 2), new(637, 2), new(2, 357), new(637, 357), new(320, 60)];

    private static bool Uguale(SKColor a, SKColor b, int entro = 3) => Math.Abs(a.Red - b.Red) <= entro && Math.Abs(a.Green - b.Green) <= entro && Math.Abs(a.Blue - b.Blue) <= entro;

    public static TheoryData<TipoTransizione, Verso> Tutti()
    {
        var d = new TheoryData<TipoTransizione, Verso>();
        foreach (var t in Enum.GetValues<TipoTransizione>())
            foreach (var v in Transizione.HaVerso(t) ? Enum.GetValues<Verso>() : [Verso.Destra]) d.Add(t, v);
        return d;
    }

    [Theory, MemberData(nameof(Tutti))]
    public void OgniPassaggioCominciaEFiniscePulito(TipoTransizione tipo, Verso verso)
    {
        var p = Due(tipo, verso);
        using var s = new Sorgenti(null);
        var comp = new Compositore(p, s);
        SKBitmap Quadro(int n)
        {
            var b = new SKBitmap(new SKImageInfo(640, 360, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var c = new SKCanvas(b);
            comp.Disegna(c, 640, 360, n);
            return b;
        }
        using var prima = Quadro(99);
        using var dopo = Quadro(130);
        Assert.All(Angoli, a => Assert.True(Uguale(prima.GetPixel(a.X, a.Y), Prima)));
        Assert.All(Angoli, a => Assert.True(Uguale(dopo.GetPixel(a.X, a.Y), Dopo)));

        // Il primo e l'ultimo fotogramma del passaggio sono quasi le clip intere: nessuno scatto ai bordi.
        using var primo = Quadro(100);
        using var ultimo = Quadro(129);
        Assert.True(Campioni.Somiglianza(prima, primo) > 20, $"scatto all'inizio: {Campioni.Somiglianza(prima, primo):0}");
        Assert.True(Campioni.Somiglianza(dopo, ultimo) > 20, $"scatto alla fine: {Campioni.Somiglianza(dopo, ultimo):0}");

        // Non è uno stacco, e non entra mai il nero di fuori (tranne dove il nero è voluto).
        var visti = Enumerable.Range(100, 30).Select(Quadro).ToList();
        if (tipo == TipoTransizione.Nero) Assert.Contains(visti, b => Angoli.All(a => Uguale(b.GetPixel(a.X, a.Y), SKColors.Black)));
        else Assert.All(visti, b => Assert.All(Angoli, a => { var c = b.GetPixel(a.X, a.Y); Assert.True(c.Red + c.Green + c.Blue > 300, $"{a}: {c}"); }));
        if (tipo == TipoTransizione.Lampo) Assert.Contains(visti, b => Angoli.All(a => Uguale(b.GetPixel(a.X, a.Y), SKColors.White, 8)));
        if (tipo is TipoTransizione.Tendina or TipoTransizione.Scivola)
        {
            // La clip nuova arriva dal lato opposto a dove va.
            var (nuovo, vecchio) = verso switch { Verso.Destra => (Angoli[0], Angoli[1]), Verso.Sinistra => (Angoli[1], Angoli[0]), Verso.Basso => (Angoli[0], Angoli[2]), _ => (Angoli[2], Angoli[0]) };
            Assert.True(Uguale(visti[14].GetPixel(nuovo.X, nuovo.Y), Dopo, 12) && Uguale(visti[14].GetPixel(vecchio.X, vecchio.Y), Prima, 12));
        }
        visti.ForEach(b => b.Dispose());
    }

    [Fact]
    public void FotoDeiPassaggi()
    {
        const int l = 320, a = 180, colonne = 7;
        var tipi = Enum.GetValues<TipoTransizione>();
        using var foglio = new SKBitmap(l * colonne, a * tipi.Length);
        using (var c = new SKCanvas(foglio))
            foreach (var (r, t) in tipi.Index())
                for (var k = 0; k < colonne; k++)
                {
                    using var b = Campioni.Disegna(Due(t), 100 + 2 + k * 13 / 3, l);
                    c.DrawBitmap(b, k * l, r * a);
                }
        Campioni.Salva(foglio, Campioni.Foto("transizioni.png"));
    }

    [Fact]
    public void ColoreEForza()
    {
        var p = Due(TipoTransizione.Lampo);
        var id = p.Video[1].Id;
        Progetto Con(TipoTransizione t, string? colore = null, double? forza = null) => p.Fai(new ImpostaTransizione(id, t, 30, Colore: colore, Forza: forza));
        // «Nero sì, ma che nero»: a metà il quadro è tutto di quel colore. E così il lampo al culmine.
        foreach (var (t, c) in new[] { (TipoTransizione.Nero, "#1a110a"), (TipoTransizione.Nero, "#FFF3DC"), (TipoTransizione.Lampo, "#4DE6A0") })
        {
            var pieni = Enumerable.Range(100, 30).Count(n => { using var b = Campioni.Disegna(Con(t, c), n, 640); return Angoli.All(a => Uguale(b.GetPixel(a.X, a.Y), SKColor.Parse(c), 2)); });
            Assert.True(pieni > 0, $"{t} {c}");
        }
        Assert.Contains("dal bianco #FFF3DC", Con(TipoTransizione.Nero, "#fff3dc").Video[1].Transizione.ToString());
        // La luce verde è verde.
        using (var b = Campioni.Disegna(Con(TipoTransizione.Luce, "#4DE6A0"), 108, 640))
        using (var ambra = Campioni.Disegna(Con(TipoTransizione.Luce), 108, 640))
            Assert.True(b.GetPixel(60, 60).Green > ambra.GetPixel(60, 60).Green + 20 && b.GetPixel(60, 60).Red < ambra.GetPixel(60, 60).Red);
        // Più forza, più lontano dal normale; a zero la sfocatura è una dissolvenza.
        using (var zero = Campioni.Disegna(Con(TipoTransizione.Sfocatura, forza: 0), 103, 640))
        using (var una = Campioni.Disegna(Con(TipoTransizione.Sfocatura), 103, 640))
        using (var due = Campioni.Disegna(Con(TipoTransizione.Sfocatura, forza: 2), 103, 640))
        using (var pulita = Campioni.Disegna(p, 99, 640))
        {
            Assert.Equal(99, Campioni.Somiglianza(zero, pulita));
            Assert.True(Campioni.Somiglianza(una, pulita) > Campioni.Somiglianza(due, pulita) + 1);
        }
        // Agli estremi niente si rompe: comincia e finisce sempre sulle clip.
        foreach (var t in Enum.GetValues<TipoTransizione>())
            foreach (var f in new[] { 0.0, 2.0 })
            {
                using var fuori = Campioni.Disegna(Con(t, forza: f), 130, 320);
                using var giusta = Campioni.Disegna(p, 130, 320);
                Assert.Equal(99, Campioni.Somiglianza(fuori, giusta));
                using var mezzo = Campioni.Disegna(Con(t, forza: f), 115, 320);
            }

        // Su un altro tipo si riparte dal solito; il solito non si scrive; «usa per tutte» porta anche il solito.
        var verde = Con(TipoTransizione.Luce, "#4DE6A0", 1.5);
        Assert.Equal(new Transizione { Tipo = TipoTransizione.Lampo }, verde.Fai(new ImpostaTransizione(id, TipoTransizione.Lampo)).Video[1].Transizione);
        Assert.Equal(("#4DE6A0", 1.5), (verde.Fai(new ImpostaTransizione(id, Durata: 12)).Video[1].Transizione.Colore, verde.Video[1].Transizione.Forza));
        Assert.Null(verde.Fai(new ImpostaTransizione(id, Colore: "#ff8c3c")).Video[1].Transizione.Colore);
        Assert.Throws<ErroreMontaggio>(() => Con(TipoTransizione.Luce, "verde"));
        Assert.Throws<ErroreMontaggio>(() => Con(TipoTransizione.Luce, forza: 3));
    }

    [Fact]
    public void ConLaMusicaNonSiSpostaNiente()
    {
        var p = Campioni.Importa(new Progetto(), Campioni.Video("passaggi-1.mp4", 320, 180, 30, 120), Scena("passaggio-a.png", Prima), Campioni.Nota("nota-passaggi.wav", 10));
        p = p.Fai(new AggiungiClip("m1", null, 0, 100), new AggiungiClip("m2", null, 0, 40), new AggiungiClip("m1", null, 10, 100), new AggiungiClip("m2", null, 0, 60), new AggiungiAudio("m3"));
        int[] Inizi(Progetto q) => [.. new LineaTempo(q).Tratti.Select(t => t.Da), new LineaTempo(q).DurataVideo];
        var giusti = Inizi(p);
        foreach (var d in new[] { 0, 1, 15, 45, 5000 })
        {
            var tutte = p.Fai(new ImpostaTransizione(null, TipoTransizione.Tendina, d));
            Assert.Equal(giusti, Inizi(tutte));
            Assert.Equal(tutte.Video.Skip(1).Select(c => c.Dissolvenza), new LineaTempo(tutte).Tratti.Skip(1).Select(t => t.Dissolvenza)); // nessuna accorciata di nascosto
            // Una alla volta, in qualunque ordine, partendo da passaggi già lunghi.
            foreach (var i in new[] { 2, 1, 3 })
                foreach (var nuova in new[] { 0, 9, 900 })
                    Assert.Equal(giusti, Inizi(tutte.Fai(new ImpostaTransizione(p.Video[i].Id, Durata: nuova))));
            // Tornando allo stacco, tutto com'era.
            Assert.Equal(p.Video.Select(c => (c.Durata, c.FermaInFondo)), tutte.Fai(new ImpostaTransizione(Durata: 0)).Video.Select(c => (c.Durata, c.FermaInFondo)));
        }
        // La prima clip ha ancora 20 fotogrammi di file: se ne servono di più, tiene l'ultimo.
        Assert.False(p.Fai(new ImpostaTransizione(p.Video[1].Id, Durata: 20)).Video[0].FermaInFondo);
        Assert.True(p.Fai(new ImpostaTransizione(p.Video[3].Id, Durata: 30)).Video[2].FermaInFondo);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaTransizione(p.Video[0].Id, TipoTransizione.Nero)));
        // Il tipo nuovo porta la sua durata solita.
        Assert.Equal(15, p.Fai(new ImpostaTransizione(p.Video[1].Id, TipoTransizione.Lampo)).Video[1].Dissolvenza);
    }

    [Fact]
    public void LoStoryboardEIlMontaggioFannoLoStessoPassaggio()
    {
        var p = Campioni.Importa(new Progetto(), Scena("passaggio-a.png", Prima), Scena("passaggio-b.png", Dopo), Campioni.Nota("nota-passaggi.wav", 10)).Fai(new AggiungiAudio("m3"), new ProponiCopione());
        var s = p.Copione!.Scene[0].Id;
        p = p.Fai(new MettiRipresa(s, "m1"), new MettiRipresa(s, "m2"), new MettiRipresa(s, "m1"));
        var r = p.Copione!.Scene[0].Riprese;
        p = p.Fai(new ImpostaTransizione(null, TipoTransizione.Nero, 20), new ImpostaTransizione(r[1].Id, TipoTransizione.Tendina, 24, Verso.Alto), new MettiAlternativa(r[1].Id, "m2"));
        var alternativa = p.Copione!.Scene[0].Riprese[1].Alternative[0].Ripresa.Id;
        var montato = p.Fai(new MontaStoryboard());
        Assert.Equal([TipoTransizione.Tendina, TipoTransizione.Nero], montato.Video.Skip(1).Select(c => c.Transizione.Tipo));
        Assert.Equal([24, 20], montato.Video.Skip(1).Select(c => c.Dissolvenza));
        foreach (var q in new[] { p, p.Fai(new AccendiAlternativa(alternativa)), p.Fai(new ScambiaAlternativa(alternativa)) })
        {
            var storyboard = Storyboard.Calcola(q, false);
            Assert.Equal(new LineaTempo(montato).Tratti.Select(t => (t.Da, t.A, t.Dissolvenza)), new LineaTempo(storyboard).Tratti.Select(t => (t.Da, t.A, t.Dissolvenza)));
            foreach (var n in new[] { 99, 108, 112, 210, 230 })
            {
                using var a = Campioni.Disegna(montato, n, 320);
                using var b = Campioni.Disegna(storyboard, n, 320);
                Assert.Equal(99, Campioni.Somiglianza(a, b));
            }
        }
        Assert.Contains("entra con tendina verso l'alto 0,8 s", EssenzaClip.Motore.Racconto.Copione(p));
        Assert.Null(p.Fai(new ImpostaTransizione(alternativa, ComeTutto: true)).Copione!.Scene[0].Riprese[1].Transizione); // l'alternativa vale per la sua ripresa
        Assert.Null(p.Fai(new ImpostaTransizione(null, TipoTransizione.Luce, AncheLeRiprese: true)).Copione!.Scene[0].Riprese[1].Dissolvenza);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaTransizione(r[0].Id, TipoTransizione.Nero)));

        // Si salva e si riapre uguale.
        var file = Campioni.File("transizioni.eclip");
        FileProgetto.Scrivi(file, montato);
        var letto = FileProgetto.Leggi(file);
        Assert.Equal(montato.Video.Select(c => c.Transizione), letto.Video.Select(c => c.Transizione));
        Assert.Equal(new Transizione { Tipo = TipoTransizione.Tendina, Verso = Verso.Alto }, letto.Copione!.Scene[0].Riprese[1].Transizione);
    }

    [Fact]
    public void QuantoCosta()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ESSENZA_CLIP_MISURE") == "1", "Misure: ESSENZA_CLIP_MISURE=1");
        foreach (var t in Enum.GetValues<TipoTransizione>())
        {
            using var s = new Sorgenti(null);
            using var b = new SKBitmap(new SKImageInfo(960, 540, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var c = new SKCanvas(b);
            var p = Due(t);
            var comp = new Compositore(p.Fai(new ImpostaTransizione(p.Video[1].Id, Forza: 2)), s); // il caso pesante
            comp.Disegna(c, 960, 540, 99);
            comp.Disegna(c, 960, 540, 131);
            var tempi = Enumerable.Range(100, 30).Select(n => { var o = Stopwatch.StartNew(); comp.Disegna(c, 960, 540, n); return o.Elapsed.TotalMilliseconds; }).ToList();
            uscita.WriteLine($"{t}: media {tempi.Average():0.0} ms, peggiore {tempi.Max():0.0} ms (limite 33)");
            Assert.True(tempi.Average() < 25);
        }
    }
}
