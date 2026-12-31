using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Test;

/// <summary>Fase 4: le scritte fatte con mouse e tastiera, proprio sull'immagine.</summary>
public partial class FinestraProve
{
    private static Point Immagine(FinestraPrincipale f, double x, double y)
    {
        var q = f.Vista.Quadro;
        return f.Vista.TranslatePoint(new Point(q.X + x * q.Width, q.Y + y * q.Height), f)!.Value;
    }

    private static Point Centro(FinestraPrincipale f, string id) =>
        f.Testi.TranslatePoint(f.Testi.Riquadro(P(f).Testi.Find(t => t.Id == id)!).Center, f)!.Value;

    private static void Doppio(FinestraPrincipale f, Point p)
    {
        f.MouseMove(p);
        for (var i = 0; i < 2; i++) { f.MouseDown(p, MouseButton.Left); f.MouseUp(p, MouseButton.Left); }
        Dispatcher.UIThread.RunJobs();
    }

    private static void Batti(FinestraPrincipale f, string testo) { f.KeyTextInput(testo); Dispatcher.UIThread.RunJobs(); }

    private static void Pronta(FinestraPrincipale f) => Assert.True(Aspetta(() => f.Vista.Quadro.Width > 0 && f.Riproduttore!.Mostrati > 0));

    [Fact]
    public Task SiScriveSullImmagine() => Fai(f =>
    {
        Pronta(f);
        Doppio(f, Immagine(f, 0.3, 0.3));
        Assert.True(f.StoScrivendo);
        Assert.True(f.Casella.IsFocused);
        // Le parole di prova sono già scelte: si scrive sopra. Spazio, S e Canc sono lettere, non comandi.
        Batti(f, "Sera d'inverno");
        Premi(f, PhysicalKey.Enter);
        Batti(f, "a casa");
        Premi(f, PhysicalKey.Backspace);
        Assert.Equal("Scrivi qui", P(f).Testi[0].Testo); // il montaggio cambia alla fine
        Assert.Equal("Sera d'inverno\na cas", f.Testi.Scrittura!.Value.Testo);
        Premi(f, PhysicalKey.Escape);
        Assert.False(f.StoScrivendo);
        var t = Assert.Single(P(f).Testi);
        Assert.Equal("Sera d'inverno\na cas", t.Testo);
        Assert.Equal((0.3, 0.3), (Math.Round(t.Aspetto.X, 2), Math.Round(t.Aspetto.Y, 2)));
        Assert.Equal(3, P(f).Video.Count);
        Assert.Equal(t.Id, f.Tempo.Scelto);

        // Un secondo clic sulla scritta scelta ci rientra; Fine e Inizio seguono la riga che si vede.
        Clic(f, Centro(f, t.Id));
        Assert.True(f.StoScrivendo);
        Premi(f, PhysicalKey.ArrowDown);
        Premi(f, PhysicalKey.End);
        Batti(f, "a");
        Premi(f, PhysicalKey.ArrowUp);
        Premi(f, PhysicalKey.Home);
        Batti(f, "Una ");
        Clic(f, Punto(f, 250)); // un clic altrove finisce
        Assert.False(f.StoScrivendo);
        Assert.Equal("Una Sera d'inverno\na casa", P(f).Testi[0].Testo);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control); // tutta la riscrittura è un passo solo
        Assert.Equal("Sera d'inverno\na cas", P(f).Testi[0].Testo);
    }, TreClip("scrivere"));

    [Fact]
    public Task UnaScrittaVuotaNonResta() => Fai(f =>
    {
        Pronta(f);
        Premi(f, PhysicalKey.T);
        Assert.True(f.StoScrivendo);
        Premi(f, PhysicalKey.Escape); // aperta per sbaglio
        Assert.Empty(P(f).Testi);

        f.Esegui(new AggiungiTesto("Ciao"));
        f.Scrivi(P(f).Testi[0].Id, 0);
        Premi(f, PhysicalKey.A, RawInputModifiers.Control);
        Premi(f, PhysicalKey.Delete);
        Assert.Equal(3, P(f).Video.Count);
        Premi(f, PhysicalKey.Escape);
        Assert.Empty(P(f).Testi);

        // Claude toglie la scritta mentre l'utente ci scrive: nessun errore, si smette.
        f.Esegui(new AggiungiTesto("Ciao"));
        f.Scrivi(P(f).Testi[0].Id, 4);
        Batti(f, " a tutti");
        f.Banco.Montaggio.Esegui(new TogliClip("v7"), "Claude");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Ciao a tutti", f.Testi.Scrittura!.Value.Testo); // un'altra modifica non disturba
        f.Banco.Montaggio.Esegui(new TogliTesti([P(f).Testi[0].Id]), "Claude");
        Dispatcher.UIThread.RunJobs();
        Assert.False(f.StoScrivendo);
        Assert.Empty(P(f).Testi);
    }, TreClip("vuota"));

    [Fact]
    public Task LeScritteSiTrascinanoESiIngrandiscono() => Fai(f =>
    {
        Pronta(f);
        f.Esegui(new AggiungiTesto("Neve", Stile: "Titolo", Aspetto: StiliTesto.Pronti[0].Aspetto with { X = 0.3, Y = 0.3 }));
        var id = P(f).Testi[0].Id;
        Aspetta(() => false, 1);
        var da = Centro(f, id);
        // Vicino al centro si attacca al centro preciso.
        Trascina(f, da, Immagine(f, 0.504, 0.6));
        Assert.Equal(0.5, P(f).Testi[0].Aspetto.X, 4);
        Assert.Equal(0.6, P(f).Testi[0].Aspetto.Y, 0.02);
        Assert.Equal(id, f.Tempo.Scelto);
        Assert.False(f.StoScrivendo); // trascinare non è scrivere
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(0.3, P(f).Testi[0].Aspetto.X, 4);

        // Da un angolo si ingrandisce, e il centro resta dov'è.
        f.Tempo.Scegli(id);
        Dispatcher.UIThread.RunJobs();
        var r = f.Testi.Riquadro(P(f).Testi[0]);
        var angolo = f.Testi.TranslatePoint(r.BottomRight, f)!.Value;
        Trascina(f, angolo, angolo + new Point(r.Width / 2, r.Height / 2));
        Assert.Equal(0.22, P(f).Testi[0].Aspetto.Grandezza, 0.02);
        Assert.Equal((0.3, 0.3), (P(f).Testi[0].Aspetto.X, P(f).Testi[0].Aspetto.Y));
        // Dove non c'è una scritta il mouse arriva al video.
        Clic(f, Punto(f, 50));
        f.Esegui(new InquadraClip(new Inquadratura { Zoom = 2 }));
        Clic(f, Punto(f, 50));
        Trascina(f, Immagine(f, 0.8, 0.8), Immagine(f, 0.7, 0.8));
        Assert.True(P(f).Video[0].Inquadratura.CentroX > 0.5);
    }, TreClip("trascinare"));

    [Fact]
    public Task LaCorsiaDeiTesti() => Fai(f =>
    {
        f.Esegui(new AggiungiTesto("Uno", 20, 60, "Canzone"));
        f.Esegui(new AggiungiTesto("One", 20, 60, "Traduzione"));
        f.Esegui(new AggiungiTesto("Due", 100, 60, "Canzone"));
        Aspetta(() => false, 1);
        var (uno, due) = (P(f).Testi[0].Id, P(f).Testi[2].Id);
        Assert.Equal(2, VistaTempo.File(P(f), 3).Quante); // canzone sopra, traduzione sotto
        Point Qui(double n) => f.Tempo.TranslatePoint(new Point(f.Tempo.X(n), f.Tempo.Riga(VistaTempo.Corsia.Testi).Y + 12), f)!.Value;

        Trascina(f, Qui(130), Qui(190));
        Assert.Equal(160, P(f).Testi[2].Da, 2.0);
        Assert.Equal(60, P(f).Testi[2].Durata);
        // Il bordo: solo la durata.
        var fine = Qui(80) - new Point(3, 0);
        Trascina(f, fine, fine + new Point(20 * f.Tempo.ScalaAttuale, 0));
        Assert.Equal((20, 80.0), (P(f).Testi[0].Da, P(f).Testi[0].Durata), (a, b) => a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) <= 1);
        // Con Maiusc vengono dietro anche quelli dopo.
        var distanza = P(f).Testi[2].Da - P(f).Testi[0].Da;
        var da = Qui(50);
        f.MouseMove(da);
        f.MouseDown(da, MouseButton.Left, RawInputModifiers.Shift);
        for (var i = 1; i <= 5; i++) f.MouseMove(da + new Point(6 * i * f.Tempo.ScalaAttuale, 0), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
        f.MouseUp(da + new Point(30 * f.Tempo.ScalaAttuale, 0), MouseButton.Left, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(50, P(f).Testi[0].Da, 2.0);
        Assert.Equal(distanza, P(f).Testi[2].Da - P(f).Testi[0].Da);
        // Canc toglie la scritta scelta; doppio clic ci scrive dentro.
        Clic(f, Qui(P(f).Testi[0].Da + 20));
        Assert.Equal(uno, f.Tempo.Scelto);
        Premi(f, PhysicalKey.Delete);
        Assert.Equal(2, P(f).Testi.Count);
        Aspetta(() => false, 1);
        Doppio(f, Qui(P(f).Testi[1].Da + 20));
        Assert.True(f.StoScrivendo);
        Assert.Equal(due, f.Testi.Scrittura!.Value.Id);
    }, TreClip("corsia"));

    [Fact]
    public Task IlPannelloCambiaSoloQuelloCheSiTocca() => Fai(f =>
    {
        f.Esegui(new AggiungiTesto("Primo", 0, 90, "Canzone"));
        f.Esegui(new AggiungiTesto("Secondo", 100, 90, "Canzone"));
        f.Tempo.Scegli(P(f).Testi[0].Id);
        Dispatcher.UIThread.RunJobs();
        void Bottone(string nome)
        {
            var b = f.Proprieta.GetVisualDescendants().OfType<Button>().First(x => Equals(x.Content, nome));
            b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
        Bottone("Grassetto");
        Assert.Equal(Peso.Grassetto, P(f).Testi[0].Aspetto.Peso);
        Assert.Equal(Peso.Normale, P(f).Testi[1].Aspetto.Peso);
        // Il ritocco diventa lo stile: cambia anche l'altro, e si ritrova nei prossimi progetti.
        f.Esegui(new ModificaTesto(P(f).Testi[0].Id, Stile: "Nome"));
        f.Esegui(new ModificaTesto(P(f).Testi[1].Id, Stile: "Nome"));
        Bottone("Grassetto");
        try
        {
            Bottone("Cambia tutto lo stile «Nome»");
            Assert.All(P(f).Testi, t => Assert.Equal(Peso.Grassetto, t.Aspetto.Peso));
            Assert.Equal(Peso.Grassetto, StiliTesto.Trova(new Progetto(), "Nome").Aspetto.Peso);
        }
        finally { StiliTesto.Dimentica("Nome"); }

        // Movimento di camera e volume della musica.
        f.Tempo.Scegli("v5");
        Dispatcher.UIThread.RunJobs();
        Bottone("Avvicina");
        Assert.Equal(TipoMovimento.Avvicina, P(f).Video[0].Movimento.Tipo);
        Assert.Equal(TipoMovimento.Fermo, P(f).Video[1].Movimento.Tipo);
        f.Esegui(new MettiLogo(Motore.Media.InfoMedia.Leggi(Campioni.LogoDiProva)));
        f.Tempo.Scegli(P(f).Grafica[0].Id);
        Dispatcher.UIThread.RunJobs();
        Bottone("Alto destra");
        Assert.Equal(Angolo.AltoDestra, P(f).Grafica[0].Posizione);
    }, TreClip("pannello"));

    [Fact]
    public Task TanteRigheEATempoConLaMusica() => Fai(f =>
    {
        Pronta(f);
        var d = new DialogoRighe(P(f), 0, "Cade la neve\nsopra i tetti\nla luce resta");
        Assert.StartsWith("3 scritte, in fila", d.Cosa);
        f.MettiRighe(d.Comando!);
        Assert.Equal(3, P(f).Testi.Count);
        d = new DialogoRighe(P(f), 0, "Snow falls\nover the roofs\nthe light stays");
        d.Traduzione.IsChecked = true;
        Assert.Contains("insieme alla sua riga originale", d.Cosa);
        f.MettiRighe(d.Comando!);
        Assert.Equal(6, P(f).Testi.Count);

        // La musica parte; Invio segna l'inizio di ogni riga.
        var passi = P(f);
        f.CominciaATempo(P(f).Testi[0].Id);
        var r = f.Riproduttore!;
        Assert.True(Aspetta(() => r.InMoto));
        Assert.NotNull(f.Testi.Avviso);
        var segnati = new List<int>();
        foreach (var quando in new[] { 20, 50, 90 })
        {
            Assert.True(Aspetta(() => r.Posizione >= quando));
            segnati.Add(r.Posizione);
            // I tasti della finestra finta fanno girare anche la riproduzione, a volte per secondi: qui si mandano direttamente.
            // Tenuto giù, Invio si ripete ma vale una volta.
            for (var i = 0; i < 3; i++) f.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            f.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Enter });
        }
        Assert.Null(f.Testi.Avviso);
        Assert.False(f.StoScrivendo);
        Assert.False(r.InMoto);
        for (var i = 0; i < 3; i++)
        {
            Assert.InRange(P(f).Testi[i].Da, segnati[i], segnati[i] + 45); // fra la lettura e il tasto passa un attimo
            Assert.Equal(P(f).Testi[i].Da, P(f).Testi[i + 3].Da); // la traduzione segue
        }
        Assert.Equal(P(f).Testi[1].Da, P(f).Testi[0].A);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control); // un solo Annulla
        Assert.Same(passi.Testi, P(f).Testi);
    }, TreClip("righe"));

    [Fact]
    public Task FotoDelleScritte() => Fai(f =>
    {
        Pronta(f);
        f.Esegui(new ImpostaDissolvenza(20));
        f.Esegui(new MettiLogo(Motore.Media.InfoMedia.Leggi(Campioni.LogoDiProva)));
        f.Esegui(new MettiTesti([new("Cade la neve sopra i tetti", null, null), new("e la luce resta accesa", null, null), new("finché torni a casa", null, null)]));
        f.Esegui(new MettiTraduzione(["Snow is falling on the roofs", "and the light stays on", "until you come home"]));
        f.Esegui(new AggiungiTesto("Sera d'inverno", 20, 100, "Titolo"));
        f.Riproduttore!.Vai(60);
        f.Tempo.Scegli(P(f).Testi[^1].Id);
        Aspetta(() => false, 4);
        Fotografa(f, "fase4-finestra.png");
        f.Proprieta.Offset = new Vector(0, 520);
        Aspetta(() => false, 1);
        Assert.Equal(520, f.Proprieta.Offset.Y); // il pannello scorre davvero
        f.Proprieta.ScrollToEnd();
        Aspetta(() => false, 1);
        f.Scrivi(P(f).Testi[0].Id, 12);
        Premi(f, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        for (var i = 0; i < 6; i++) Premi(f, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Aspetta(() => false, 1);
        Fotografa(f, "fase4-scrittura.png");
        Premi(f, PhysicalKey.Escape);
        f.Tempo.Scegli(P(f).Grafica[0].Id);
        Aspetta(() => false, 1);
        Fotografa(f, "fase4-logo.png");
        f.Tempo.Scegli(P(f).Video[1].Id);
        Aspetta(() => false, 1);
        Fotografa(f, "fase4-clip.png");
        var d = new DialogoRighe(P(f), 60, "Cade la neve sopra i tetti\ne la luce resta accesa\nfinché torni a casa");
        d.Show();
        Aspetta(() => false, 1);
        Fotografa(d, "fase4-righe.png");
        d.Close();
    }, TreClip("foto-scritte"));
}
