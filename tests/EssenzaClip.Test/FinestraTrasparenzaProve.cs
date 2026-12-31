using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>La clip in trasparenza usata con il mouse: segnaposto, maniglie, riga sulla linea del tempo, clip trascinata sopra.</summary>
public partial class FinestraProve
{
    private static ClipTrasparente Sola(FinestraPrincipale f) => Assert.Single(P(f).Trasparenze);
    private static Point NellaRiga(FinestraPrincipale f, double fotogramma) => Punto(f, fotogramma, VistaTempo.Corsia.Trasparenza) - new Point(0, 4);
    private static Point SullImmagine(FinestraPrincipale f, Point p) => f.Trasparenza.TranslatePoint(p, f)!.Value;
    private static Point Centro(FinestraPrincipale f) => SullImmagine(f, f.Trasparenza.Riquadro(Sola(f)).Center);
    private static string ScrittePannello(FinestraPrincipale f) => string.Join("|", f.Proprieta.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    /// <summary>Il copione di prova con il suo segnaposto nella seconda scena (300–630), già scelto.</summary>
    private static void ConSegnaposto(FinestraPrincipale f)
    {
        Clic(f, NellaScena(f, 450));
        Premi(f, "Aggiungi in trasparenza");
        Assert.True(Aspetta(() => f.Tempo.Riga(VistaTempo.Corsia.Trasparenza).Altezza > 0 && f.Tempo.Bounds.Height >= f.Tempo.AltezzaGiusta));
    }

    [Fact]
    public Task IlSegnapostoNasceSiMuoveESiIngrandisce() => Fai(f =>
    {
        Assert.Equal(0, f.Tempo.Riga(VistaTempo.Corsia.Trasparenza).Altezza); // chi non la usa non vede cambiare niente
        var alta = f.Tempo.AltezzaGiusta;
        ConSegnaposto(f);
        var t = Sola(f);
        Assert.Equal((300, 330), (t.Da, t.Durata));
        Assert.Equal(t.Id, f.Tempo.Scelto);
        Assert.True(f.StoryboardAcceso);
        Assert.True(f.Tempo.AltezzaGiusta > alta);
        Assert.Equal(330, f.Tempo.Testina); // un secondo dopo l'inizio: è comparso del tutto

        // Trascinata: segue il mouse, e finché non si lascia il montaggio non cambia.
        var q = f.Vista.Quadro;
        var c = Centro(f);
        Trascina(f, c, c - new Point(q.Width * 0.4, q.Height * 0.2), lascia: false);
        Assert.Equal(t, Sola(f));
        f.MouseUp(c - new Point(q.Width * 0.4, q.Height * 0.2), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((0.32, 0.3), (Sola(f).X, Sola(f).Y), (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.01 && Math.Abs(a.Item2 - b.Item2) < 0.01);
        Assert.Equal("Modifica la trasparenza", f.Banco.Montaggio.CosaAnnulla);

        // La forma esce dal quadro, ma l'angolo si prende lo stesso: metà strada verso il centro, metà grandezza.
        var prima = Sola(f);
        var angolo = SullImmagine(f, f.Trasparenza.Maniglie(prima)[1].Angolo);
        c = Centro(f);
        Trascina(f, angolo, c + (angolo - c) / 2);
        Assert.Equal(prima.Altezza / 2, Sola(f).Altezza, 0.02);
        Assert.Equal(prima.Larghezza / prima.Altezza, Sola(f).Larghezza / Sola(f).Altezza, 0.001);

        // Dal lato cambia solo la larghezza.
        prima = Sola(f);
        var lato = SullImmagine(f, f.Trasparenza.Maniglie(prima)[1].Largo);
        Trascina(f, lato, lato + new Point(40, 0));
        Assert.True(Sola(f).Larghezza > prima.Larghezza + 0.01);
        Assert.Equal(prima.Altezza, Sola(f).Altezza);

        // Un trascinamento, un solo Annulla. Esc a metà non lascia niente.
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(prima, Sola(f));
        c = Centro(f);
        Trascina(f, c, c + new Point(60, 30), lascia: false);
        Premi(f, PhysicalKey.Escape);
        f.MouseUp(c + new Point(60, 30), MouseButton.Left);
        Assert.Equal(prima, Sola(f));
        Assert.Equal(prima.Id, f.Tempo.Scelto);

        Premi(f, PhysicalKey.Delete);
        Assert.Empty(P(f).Trasparenze);
        Assert.Equal(alta, f.Tempo.AltezzaGiusta);
    }, ConCopione("trasparenza-muove"));

    [Fact]
    public Task LaClipSiTrascinaSulSegnaposto() => Fai(f =>
    {
        f.Esegui(new ImportaMateriali([Motore.Media.InfoMedia.Leggi(Campioni.Video("trasparenza-canta.mp4", 640, 360, 30, 240, new SKColor(200, 60, 60)))]));
        Assert.True(Aspetta(() => f.Materiali.Righe.Count == 5 && f.Materiali.Righe[4].Bounds.Height > 0));
        ConSegnaposto(f);
        f.Esegui(new MettiRipresa(Sc(f)[1].Id, "m2"));
        f.Esegui(new ModificaTrasparenza(Sola(f) with { X = 0.3, Altezza = 0.8, Opacita = 0.7 }));
        Dispatcher.UIThread.RunJobs();
        var prima = Sola(f);
        var clip = P(f).Materiali[^1].Id;
        Point Riga(int i) => f.Materiali.Righe[i].TranslatePoint(new Point(40, 20), f)!.Value;

        // La musica non ci va.
        Trascina(f, Riga(0), Centro(f));
        Assert.Equal(prima, Sola(f));

        Trascina(f, Riga(4), Centro(f), lascia: false);
        Assert.Contains(f.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "trasparenza-canta.mp4: in trasparenza, al suo posto" && t.IsEffectivelyVisible);
        f.MouseUp(Centro(f), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(prima with { Materiale = clip }, Sola(f)); // posto e regolazioni restano
        Assert.Equal(prima.Id, f.Tempo.Scelto);
        Assert.Empty(P(f).Video);

        // La clip dura 8 secondi, lo spazio 11: lo dice, e si sistema con un clic.
        Assert.Contains("La clip finisce 3,0 secondi prima del suo spazio", ScrittePannello(f));
        Premi(f, "Accorcia lo spazio alla clip");
        Assert.Equal(240, Sola(f).Durata);
        Assert.DoesNotContain("prima del suo spazio", ScrittePannello(f));
        // Anche la sua copia leggera si prepara.
        Assert.True(Aspetta(() => f.Banco.Copie.VideoPronto(P(f).Materiale(clip), 30) is not null, 20));
        Aspetta(() => false, 1);
        f.CaptureRenderedFrame()!.Save(Campioni.Foto("trasparenza.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

        // Montato il copione, nel video c'è già.
        foreach (var i in new[] { 0, 2, 3 }) f.Esegui(new MettiRipresa(Sc(f)[i].Id, "m4"));
        var conLei = Sola(f);
        f.Monta();
        Assert.False(f.StoryboardAcceso);
        Assert.Equal(conLei, Sola(f));

        // Due clic sulla forma, anche sul video, non aprono una scritta.
        var testi = P(f).Testi;
        VaiEClicca();
        void VaiEClicca() { f.Riproduttore!.Vai(400); Aspetta(() => f.Vista.Fotogramma == 400); Clic(f, Centro(f)); Clic(f, Centro(f)); }
        Assert.Equal(testi, P(f).Testi);
        Assert.False(f.StoScrivendo);

        // Lasciata sulla riga, dove è libera, ne nasce un'altra lì.
        Dispatcher.UIThread.RunJobs();
        Trascina(f, Riga(4), NellaRiga(f, 1000));
        Assert.Equal(2, P(f).Trasparenze.Count);
        Assert.Equal((1000, 240.0), (P(f).Trasparenze[1].Da, P(f).Trasparenze[1].Durata), (a, b) => Math.Abs(a.Item1 - b.Item1) <= 2 && a.Item2 == b.Item2);

        // Da Esplora risorse, sopra la riga della prima: cambia solo il file.
        _ = f.Ricevi([Immagine("trasparenza-altra.png", new SKColor(90, 20, 90))], f.TranslatePoint(NellaRiga(f, 400), f.Tempo)!.Value);
        Assert.True(Aspetta(() => P(f).Trasparenze[0].Materiale != clip));
        Assert.Equal(conLei with { Materiale = P(f).Materiali[^1].Id }, P(f).Trasparenze[0]);
    }, ConCopione("trasparenza-trascina"));

    [Fact]
    public Task SullaLineaDelTempoRestaATempo() => Fai(f =>
    {
        f.Esegui(new ImportaMateriali([Motore.Media.InfoMedia.Leggi(Campioni.Video("trasparenza-canta.mp4", 640, 360, 30, 240, new SKColor(200, 60, 60)))]));
        f.Esegui(new MettiTrasparenza(new ClipTrasparente { Id = "", Materiale = P(f).Materiali[^1].Id, Da = 400, Durata = 160, Inizio = 60 }));
        Assert.True(Aspetta(() => f.Tempo.Bounds.Height >= f.Tempo.AltezzaGiusta));
        var scala = f.Tempo.ScalaAttuale;

        // Un clic la sceglie e la fa vedere tutta.
        Clic(f, NellaRiga(f, 480));
        Assert.Equal(Sola(f).Id, f.Tempo.Scelto);
        Assert.Equal(430, f.Tempo.Testina);
        f.Riproduttore!.Vai(0);
        Aspetta(() => f.Tempo.Testina == 0);

        var inizio = NellaRiga(f, 400) + new Point(3, 0);
        Trascina(f, inizio, inizio - new Point(40 * scala, 0));
        Assert.Equal(360, Sola(f).Da, 2.0);
        Assert.Equal(400 - 60, Sola(f).Da - Sola(f).Inizio); // la stessa immagine allo stesso punto della canzone
        Assert.Equal(560, Sola(f).Da + Sola(f).Durata);

        var fine = NellaRiga(f, 560) - new Point(3, 0);
        Trascina(f, fine, fine - new Point(60 * scala, 0));
        Assert.Equal(500, Sola(f).Da + Sola(f).Durata, 2.0);

        var prima = Sola(f);
        Trascina(f, NellaRiga(f, 430), NellaRiga(f, 930));
        Assert.Equal(prima.Da + 500, Sola(f).Da, 2.0);
        Assert.Equal((prima.Durata, prima.Inizio), (Sola(f).Durata, Sola(f).Inizio));
    }, ConCopione("trasparenza-tempo"));

    [Fact]
    public Task LeRegolazioniDelPannello() => Fai(f =>
    {
        ConSegnaposto(f);
        Assert.DoesNotContain("Dentro la forma", ScrittePannello(f)); // senza clip non c'è niente da inquadrare
        void Scelta(string nome) { f.Proprieta.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => b.Content as string == nome).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs(); }
        Scelta("Rettangolo");
        Assert.Equal(FormaTrasparente.Rettangolo, Sola(f).Forma);
        Scelta("Quadrata");
        Assert.Equal(1, RitoccoTrasparenza.Rapporto(P(f), Sola(f)), 0.001);
        Assert.False(Sola(f).TogliNero);
        Scelta("Togli il nero");
        Assert.True(Sola(f).TogliNero);

        // Un cursore con la testina altrove: la prova va dove la figura si vede, e il montaggio non cambia ancora.
        f.Riproduttore!.Vai(0);
        Aspetta(() => f.Tempo.Testina == 0);
        var prima = Sola(f);
        var opacita = f.Proprieta.GetVisualDescendants().OfType<Slider>().First(s => s.Value == 0.5 && s.Maximum == 1);
        opacita.BringIntoView();
        Aspetta(() => false, 1);
        var da = opacita.TranslatePoint(new Point(opacita.Bounds.Width * 0.47, opacita.Bounds.Height / 2), f)!.Value;
        var a = da + new Point(opacita.Bounds.Width * 0.3, 0);
        Trascina(f, da, a, lascia: false);
        Assert.Equal(prima, Sola(f));
        Assert.Equal(330, f.Riproduttore.Posizione);
        f.MouseUp(a, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(Sola(f).Opacita, 0.65, 0.95);
        Assert.Equal(330, f.Tempo.Testina);

        // Dalla scena si ritrova.
        Clic(f, NellaScena(f, 450));
        Premi(f, "0:10 · segnaposto");
        Assert.Equal(prima.Id, f.Tempo.Scelto);
        // Un secondo segnaposto nella stessa scena non ci sta, e lo dice.
        Clic(f, NellaScena(f, 450));
        Premi(f, "Aggiungi in trasparenza");
        Assert.Contains("se ne vede una sola per volta", f.Stato);
    }, ConCopione("trasparenza-pannello"));
}
