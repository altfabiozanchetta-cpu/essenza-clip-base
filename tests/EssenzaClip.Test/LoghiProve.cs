using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>«I miei loghi»: caricare, scegliere, togliere, senza mai rompere i montaggi già fatti.</summary>
public class LoghiProve
{
    /// <summary>Un cerchio colorato, con lo sfondo trasparente oppure pieno.</summary>
    internal static string Immagine(string nome, SKColor colore, bool pieno = false)
    {
        var file = Campioni.File(nome);
        using var b = new SKBitmap(new SKImageInfo(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(b))
        {
            c.Clear(pieno ? SKColors.White : SKColors.Transparent);
            using var p = new SKPaint { Color = colore, IsAntialias = true };
            c.DrawCircle(100, 100, 80, p);
        }
        using var dati = b.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(file, dati.ToArray());
        return file;
    }

    private static string Vuota(string nome)
    {
        var c = Campioni.File(nome);
        if (Directory.Exists(c)) Directory.Delete(c, true);
        return c;
    }

    [Fact]
    public void ChiCominciaHaUnElencoVuoto()
    {
        var l = new Loghi(Vuota("loghi-vuoti"), Campioni.File("cartella che non c'è"));
        Assert.Empty(l.Elenco());
        Assert.Null(l.Predefinito());
    }

    [Fact]
    public void IlLogoRestaAncheSeLOriginaleSparisce()
    {
        var l = new Loghi(Vuota("loghi-copia"));
        var file = Immagine("mio_logo-blu.png", SKColors.Blue);
        var mio = l.Aggiungi(file);
        Assert.Equal("mio logo blu", mio.Nome);
        File.Delete(file);
        Assert.True(File.Exists(mio.File));
        Assert.Equal(mio, l.Predefinito());
        Assert.Equal(mio, l.Trova(" Mio Logo Blu "));
    }

    [Fact]
    public void LaStessaImmagineNonSiRipeteELeAltreNonSiSovrascrivono()
    {
        var l = new Loghi(Vuota("loghi-uguali"));
        var primo = l.Aggiungi(Immagine("doppio.png", SKColors.Red));
        Assert.Equal(primo, l.Aggiungi(Immagine("doppio-bis.png", SKColors.Red)));
        var prima = File.ReadAllBytes(primo.File);
        var altro = l.Aggiungi(Immagine("doppio.png", SKColors.Green)); // stesso nome, altra immagine
        Assert.Equal("doppio 2", altro.Nome);
        Assert.NotEqual(primo.File, altro.File);
        Assert.Equal(prima, File.ReadAllBytes(primo.File));
        Assert.Equal(2, l.Elenco().Count);
    }

    [Fact]
    public void TogliereUnLogoNonRompeIMontaggi()
    {
        var l = new Loghi(Vuota("loghi-tolti"));
        var a = l.Aggiungi(Immagine("tolto-a.png", SKColors.Orange));
        var b = l.Aggiungi(Immagine("tolto-b.png", SKColors.Purple));
        l.ScegliPredefinito("tolto b");
        Assert.Equal(b, l.Predefinito());
        l.Togli("tolto b");
        Assert.Equal(a, Assert.Single(l.Elenco()));
        Assert.Equal(a, l.Predefinito());
        Assert.True(File.Exists(b.File));
        Assert.True(l.Riconosce(b.File));
        Assert.Throws<ErroreMontaggio>(() => l.Togli("tolto b"));
        // Tolto l'ultimo, i loghi iniziali non tornano da soli.
        l.Togli("tolto a");
        Assert.Empty(new Loghi(Path.GetDirectoryName(a.File)!, Path.GetDirectoryName(Campioni.LogoDiProva)).Elenco());
    }

    [Fact]
    public void ILoghiAccantoAlProgrammaCiSonoGiaLaPrimaVolta()
    {
        var l = new Loghi(Vuota("loghi-pronti"), Path.GetDirectoryName(Campioni.LogoDiProva));
        Assert.Equal(["anello", "anello doppio"], l.Elenco().Select(x => x.Nome));
        Assert.Equal("anello", l.Predefinito()!.Nome);
    }

    [Fact]
    public void SoloImmaginiEAvvisoSeLoSfondoEPieno()
    {
        var l = new Loghi(Vuota("loghi-sbagliati"));
        Assert.Throws<ErroreMontaggio>(() => l.Aggiungi(Campioni.Nota("nota-logo.wav", 1)));
        Assert.Empty(l.Elenco());
        Assert.True(Loghi.HaTrasparenza(Immagine("trasparente.png", SKColors.Red)));
        Assert.False(Loghi.HaTrasparenza(Immagine("pieno.png", SKColors.Red, pieno: true)));
    }

    [Fact]
    public void CambiareLogoTieneIlPosto()
    {
        var l = new Loghi(Vuota("loghi-cambio"));
        var a = InfoMedia.Leggi(l.Aggiungi(Immagine("cambio-a.png", SKColors.Orange)).File);
        var b = InfoMedia.Leggi(l.Aggiungi(Immagine("cambio-b.png", SKColors.Purple)).File);
        var p = new MettiLogo(a, Angolo.AltoDestra, 1.5).Applica(new Progetto());
        var dopo = new CambiaLogo(p.Grafica[0].Id, b).Applica(p);
        var g = Assert.Single(dopo.Grafica);
        Assert.Equal(b.Percorso, dopo.Materiale(g.Materiale).Percorso);
        Assert.Equal(p.Grafica[0] with { Materiale = g.Materiale }, g);
    }
}
