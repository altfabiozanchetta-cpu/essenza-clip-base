using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Il copione, passo A3: la linea, il pannello della scena, lo storyboard nell'anteprima.</summary>
public partial class FinestraProve
{
    private static string Immagine(string nome, SKColor colore)
    {
        var file = Campioni.File(nome);
        lock (Sessione)
        {
            if (File.Exists(file)) return file;
            using var b = new SKBitmap(1280, 720);
            using (var c = new SKCanvas(b)) { c.Clear(colore); c.DrawCircle(900, 250, 120, new SKPaint { Color = SKColors.Ivory }); }
            Campioni.Salva(b, file);
        }
        return file;
    }

    /// <summary>Una musica di 60 secondi, quattro versi e il copione proposto: scene a 0, 300, 630 e 810 fotogrammi. Tre immagini nei materiali (m2, m3, m4).</summary>
    private static string ConCopione(string nome)
    {
        var p = Campioni.Importa(new Progetto { Nome = "Prova del copione" }, Campioni.Nota("nota-copione.wav", 60),
                Immagine("copione-blu.png", new SKColor(30, 45, 90)), Immagine("copione-rosso.png", new SKColor(120, 50, 60)), Immagine("copione-verde.png", new SKColor(40, 90, 60)))
            .Fai(new AggiungiAudio("m1"), new MettiTesti([new("primo verso lungo", 10, 13), new("secondo verso qui", 13, 21), new("terzo verso nuovo", 21, 24), new("quarto verso fine", 24, 27)]), new ProponiCopione());
        var file = Campioni.File(nome + ".eclip");
        FileProgetto.Scrivi(file, p);
        return file;
    }

    private static List<Scena> Sc(FinestraPrincipale f) => [.. P(f).Copione!.Scene];
    private static Point NellaScena(FinestraPrincipale f, double fotogramma) => Punto(f, fotogramma, VistaTempo.Corsia.Copione);
    private static TextBox Campo(FinestraPrincipale f, string inizio) => f.Proprieta.GetVisualDescendants().OfType<TextBox>().First(b => (b.Tag as string)?.StartsWith(inizio) == true);
    private static void Premi(FinestraPrincipale f, string pulsante)
    {
        var b = f.Proprieta.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == pulsante);
        b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task LaLineaCopioneCeSoloSeServe() => Fai(f =>
    {
        Assert.Equal(0, f.Tempo.Riga(VistaTempo.Corsia.Copione).Altezza);
        Assert.False(f.BottoneStoryboard.IsVisible);
        var alta = f.Tempo.AltezzaGiusta;
        f.Proponi("", false);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(Sc(f)); // senza versi: una scena sola
        Assert.True(f.Tempo.AltezzaGiusta > alta + 80);
        Assert.True(f.BottoneStoryboard.IsVisible);
        Assert.False(f.StoryboardAcceso); // il video c'è già: si continua a guardare quello
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(alta, f.Tempo.AltezzaGiusta);
        Assert.False(f.BottoneStoryboard.IsVisible);
    }, TreClip("copione-serve"));

    [Fact]
    public Task IConfiniSiTiranoELeSceneSiScambiano() => Fai(f =>
    {
        Assert.True(f.StoryboardAcceso); // la linea Video è vuota: si guarda lo storyboard
        var id = Sc(f).Select(s => s.Id).ToList();

        // Un clic fa vedere la scena.
        Clic(f, NellaScena(f, 700));
        Assert.Equal(id[2], f.Tempo.Scelto);
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 630));

        // Il confine con Maiusc va libero, senza si aggancia al verso (il secondo comincia a 390).
        var confine = NellaScena(f, 300) + new Point(2, 0);
        Trascina(f, confine, confine + new Point(86 * f.Tempo.ScalaAttuale, 0));
        Assert.Equal([0, 390, 630, 810], Sc(f).Select(s => s.Da));
        Assert.Equal("Sposta il confine di una scena", f.Banco.Montaggio.CosaAnnulla);
        // Anche prendendolo da sinistra è lo stesso confine. Oltre il limite si ferma a un secondo dalla scena dopo.
        confine = NellaScena(f, 390) - new Point(3, 0);
        Trascina(f, confine, confine + new Point(400 * f.Tempo.ScalaAttuale, 0));
        Assert.Equal([0, 600, 630, 810], Sc(f).Select(s => s.Da));
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal([0, 300, 630, 810], Sc(f).Select(s => s.Da));

        // L'inizio e la fine della canzone non si tirano.
        var prima = P(f);
        Trascina(f, NellaScena(f, 0) + new Point(2, 0), NellaScena(f, 60));
        Assert.Same(prima, P(f));

        Trascina(f, NellaScena(f, 450), NellaScena(f, 1200));
        Assert.Equal([id[0], id[3], id[2], id[1]], Sc(f).Select(s => s.Id));
        Assert.Equal([0, 300, 630, 810], Sc(f).Select(s => s.Da));
        Premi(f, PhysicalKey.ArrowLeft, RawInputModifiers.Control); // la scelta è la scena spostata
        Assert.Equal([id[0], id[3], id[1], id[2]], Sc(f).Select(s => s.Id));

        // Canc non apre buchi; S divide dove sta la riga d'ambra.
        prima = P(f);
        Premi(f, PhysicalKey.Delete);
        Assert.Same(prima, P(f));
        Assert.Contains("si unisce", f.Stato);
        f.Riproduttore!.Vai(1000);
        Aspetta(() => f.Vista.Fotogramma == 1000);
        Premi(f, PhysicalKey.S);
        Assert.Equal([0, 300, 630, 810, 1000], Sc(f).Select(s => s.Da));
    }, ConCopione("copione-confini"));

    [Fact]
    public Task ScrivereUnaScena() => Fai(f =>
    {
        var dove = NellaScena(f, 450);
        Clic(f, dove);
        Clic(f, dove); // doppio clic: subito pronti a scrivere
        Assert.True(Campo(f, "vede:").IsFocused);
        f.KeyTextInput("Lei cammina s"); // la «s» e lo spazio qui sono lettere, non comandi
        Assert.Equal("", Sc(f)[1].CosaSiVede);
        Assert.Equal(4, Sc(f).Count);

        // Claude cambia un'altra scena mentre l'utente scrive: testo e cursore restano, e non si salva a metà.
        f.Banco.Montaggio.Esegui(new ModificaScena(Sc(f)[2].Id, CosaSiVede: "Il mare"), "Claude");
        Dispatcher.UIThread.RunJobs();
        Assert.True(Campo(f, "vede:").IsFocused);
        Assert.Equal("Lei cammina s", Campo(f, "vede:").Text);
        Assert.Equal("", Sc(f)[1].CosaSiVede);
        f.KeyTextInput("calza");
        Assert.Equal("Lei cammina scalza", Campo(f, "vede:").Text);

        // Cliccando un'altra scena resta scritto, un passo solo, e solo nella sua.
        Clic(f, NellaScena(f, 1200));
        Assert.Equal(["", "Lei cammina scalza", "Il mare", ""], Sc(f).Select(s => s.CosaSiVede));
        Assert.Equal("Scrivi una scena", f.Banco.Montaggio.CosaAnnulla);

        // Invio per scrivere, Esc per finire. Poi un pulsante senza uscire dalla casella.
        Premi(f, PhysicalKey.Enter);
        f.KeyTextInput("Alba");
        Premi(f, PhysicalKey.Escape);
        Assert.Equal("Alba", Sc(f)[3].CosaSiVede);
        Campo(f, "titolo:").Focus();
        Campo(f, "titolo:").Text = "Fine";
        Premi(f, "Dividi qui (S)");
        Assert.Equal("Fine", Sc(f)[3].Titolo);

        // Un altro montaggio aperto da Claude non riceve quello che c'era nella casella.
        Campo(f, "vede:").Focus();
        f.KeyTextInput(" di un altro");
        f.Banco.Usa(new Montaggio());
        Dispatcher.UIThread.RunJobs();
        Assert.Null(P(f).Copione);
    }, ConCopione("copione-scrivere"));

    [Fact]
    public Task IKeyFrameSiTrascinanoEVannoNelMontaggio() => Fai(f =>
    {
        Aspetta(() => f.Materiali.Righe.Count == 4 && f.Materiali.Righe[3].Bounds.Height > 0);
        Point Materiale(int i) => f.Materiali.Righe[i].TranslatePoint(new Point(40, 20), f)!.Value;
        Trascina(f, Materiale(1), NellaScena(f, 450));
        Assert.Equal("m2", Assert.Single(Sc(f)[1].Riprese).Materiale);
        Assert.Empty(P(f).Video);
        Assert.Equal("Metti un key frame", f.Banco.Montaggio.CosaAnnulla);
        // Da Esplora risorse, due insieme.
        var dove = f.TranslatePoint(NellaScena(f, 450), f.Tempo)!.Value;
        _ = f.Ricevi([Immagine("copione-rosso.png", default), Immagine("copione-giallo.png", new SKColor(150, 120, 40))], dove);
        Assert.True(Aspetta(() => Sc(f)[1].Riprese.Count == 3));
        Assert.Equal(["m2", "m3"], Sc(f)[1].Riprese.Take(2).Select(r => r.Materiale));

        // Lo storyboard: la seconda ripresa comincia a un terzo della scena; cliccandola si vede.
        Clic(f, NellaScena(f, 310));
        var figure = f.Proprieta.GetVisualDescendants().OfType<Button>().Where(b => b.Tag is string).ToList();
        Assert.Equal(4, figure.Count); // tre riprese e il +
        figure[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 410));
        Assert.Equal("2b", Storyboard.NomeA(P(f), f.Tempo.Testina));
        Premi(f, "Avvicina");
        Assert.Equal(TipoMovimento.Avvicina, Sc(f)[1].Riprese[1].Movimento.Tipo);
        Premi(f, "Togli la 2b");
        Assert.Equal(2, Sc(f)[1].Riprese.Count);

        // Manca qualcosa: non si monta, e si dice dove.
        f.Monta();
        Assert.Empty(P(f).Video);
        Assert.Equal("Manca ancora il key frame nelle scene 1, 3, 4.", f.Stato);
        foreach (var i in new[] { 0, 2, 3 }) f.Esegui(new MettiRipresa(Sc(f)[i].Id, "m4"));
        f.Esegui(new ImpostaDissolvenza(20));
        f.Monta();
        Assert.Equal(5, P(f).Video.Count);
        Assert.False(f.StoryboardAcceso); // adesso si guarda il video vero
        Assert.Equal(1800, new LineaTempo(P(f)).DurataVideo);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Empty(P(f).Video);
        Assert.True(f.StoryboardAcceso);
    }, ConCopione("copione-trascina"));

    [Fact]
    public Task UnaClipSiTrascinaSullaScena() => Fai(f =>
    {
        var dove = f.TranslatePoint(NellaScena(f, 450), f.Tempo)!.Value;
        _ = f.Ricevi([Campioni.Video("copione-finestra.mp4", 640, 360, 30, 90)], dove);
        Assert.True(Aspetta(() => Sc(f)[1].Riprese.Count == 1));
        Assert.Empty(P(f).Video);
        Clic(f, NellaScena(f, 450));
        string Scritte() => string.Join("|", f.Proprieta.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.True(Aspetta(() => Scritte().Contains("Clip della 2")));
        Assert.Contains("il suo spazio 11,0. Negli ultimi 8,0 resta ferma.", Scritte());
        Assert.True(f.Visto.Video[1].FermaInFondo);
        // La copia leggera si prepara anche per le clip che stanno solo nel copione.
        Assert.True(Aspetta(() => f.Banco.Copie.VideoPronto(P(f).Materiali[^1], 30) is not null, 20));
        f.Esegui(new ModificaRipresa(Sc(f)[1].Riprese[0].Id, Inizio: 30));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Negli ultimi 9,0 resta ferma.", Scritte());
    }, ConCopione("copione-clip-video"));

    [Fact]
    public Task DaiMaterialiAiRiquadriDellaScena() => Fai(f =>
    {
        Aspetta(() => f.Materiali.Righe.Count == 4 && f.Materiali.Righe[3].Bounds.Height > 0);
        Point Materiale(int i) => f.Materiali.Righe[i].TranslatePoint(new Point(40, 20), f)!.Value;
        List<Button> Riquadri() => [.. f.Proprieta.GetVisualDescendants().OfType<Button>().Where(b => b.Tag is string)];
        Point Riquadro(int i)
        {
            ((Control)Riquadri()[i].Parent!.Parent!).BringIntoView(); // tutti insieme, come fa il trascinamento: così poi non si spostano
            Aspetta(() => false, 1);
            var b = Riquadri()[i];
            return b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), f)!.Value;
        }
        Clic(f, NellaScena(f, 450));
        Aspetta(() => Riquadri().Count == 1);

        // Sul «+» si aggiunge, e si vede subito.
        Trascina(f, Materiale(1), Riquadro(0));
        Assert.Equal(["m2"], Sc(f)[1].Riprese.Select(r => r.Materiale));
        Trascina(f, Materiale(2), Riquadro(1));
        Assert.Equal(["m2", "m3"], Sc(f)[1].Riprese.Select(r => r.Materiale));
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 465));

        // Su un riquadro si sostituisce solo quello, in un passo solo. Le altre scene non cambiano.
        var id = Sc(f)[1].Riprese.Select(r => r.Id).ToList();
        var dove = Riquadro(0);
        Trascina(f, Materiale(3), dove, lascia: false);
        Assert.Contains(f.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "copione-verde.png: al posto della 2a" && t.IsEffectivelyVisible);
        f.CaptureRenderedFrame()!.Save(Campioni.Foto("storyboard-trascina.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        f.MouseUp(dove, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["m4", "m3"], Sc(f)[1].Riprese.Select(r => r.Materiale));
        Assert.Equal(id, Sc(f)[1].Riprese.Select(r => r.Id));
        Assert.All(new[] { 0, 2, 3 }, i => Assert.Empty(Sc(f)[i].Riprese));
        Assert.Empty(P(f).Video);
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 300));
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(["m2", "m3"], Sc(f)[1].Riprese.Select(r => r.Materiale));

        // Con il pannello in cima i riquadri sono sotto il bordo: cominciando a trascinare salgono in vista.
        f.Proprieta.Offset = default;
        Aspetta(() => false, 1);
        Trascina(f, Materiale(3), Materiale(3) + new Point(60, 0), lascia: false);
        Aspetta(() => false, 1);
        Assert.All(Riquadri(), b => Assert.True(b.TranslatePoint(new Point(0, b.Bounds.Height), f.Proprieta)!.Value.Y <= f.Proprieta.Bounds.Height + 1));
        f.MouseUp(Materiale(3) + new Point(60, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        // La musica no; e fuori dai riquadri non succede niente.
        var prima = P(f);
        Trascina(f, Materiale(0), Riquadro(0));
        Trascina(f, Materiale(1), Riquadro(0) - new Point(0, 50));
        Assert.Same(prima, P(f));
        Assert.All(Riquadri(), b => Assert.Equal(1, b.Opacity));

        // Da Esplora risorse, una clip al posto della 2b.
        _ = f.Ricevi([Campioni.Video("copione-riquadro.mp4", 640, 360, 30, 90)], null, new PostoRipresa(Sc(f)[1].Id, id[1]));
        Assert.True(Aspetta(() => Sc(f)[1].Riprese[1].Materiale is not "m3"));
        Assert.Equal(2, Sc(f)[1].Riprese.Count);
    }, ConCopione("copione-riquadri"));

    [Fact]
    public Task LeAlternativeSullaLineaENelPannello() => Fai(f =>
    {
        Aspetta(() => f.Materiali.Righe.Count == 4 && f.Materiali.Righe[3].Bounds.Height > 0);
        Point Materiale(int i) => f.Materiali.Righe[i].TranslatePoint(new Point(40, 20), f)!.Value;
        Point NellaTraccia(int traccia, double fotogramma) => f.Tempo.TranslatePoint(new Point(f.Tempo.X(fotogramma), f.Tempo.RigaAlternativa(traccia) is var (y, h) ? y + h / 2 : 0), f)!.Value;
        Point CasellaDi(int traccia, int fotogramma) => f.Tempo.TranslatePoint(f.Tempo.CasellaDi(Storyboard.Quadri(P(f)).Last(q => q.Da <= fotogramma), traccia)!.Value.Center, f)!.Value;
        Ripresa Prima() => Sc(f)[1].Riprese[0];

        // Senza immagini nel copione le tracce non occupano posto. Con la prima, ne compare una vuota.
        Assert.Equal(0, f.Tempo.TracceInVista);
        Trascina(f, Materiale(1), NellaScena(f, 450));
        Aspetta(() => false, 1);
        Assert.Equal(1, f.Tempo.TracceInVista);

        // Lasciare un'altra versione sulla traccia: si aggiunge, spenta, e la principale non cambia.
        Trascina(f, Materiale(2), NellaTraccia(1, 450));
        Aspetta(() => false, 1);
        Assert.Equal(("m2", "m3"), (Prima().Materiale, Prima().Alternative.Single().Ripresa.Materiale));
        Assert.Equal(2, f.Tempo.TracceInVista);
        Assert.Equal("m2", Storyboard.Calcola(P(f)).Video[1].Materiale);
        Trascina(f, Materiale(3), NellaTraccia(2, 450));
        Aspetta(() => false, 1);
        Assert.Equal([1, 2], Prima().Alternative.Select(a => a.Traccia));
        Assert.Empty(P(f).Video);

        // La casella sulla linea: lo storyboard la fa vedere, e la testina ci va.
        f.MostraStoryboard(false);
        Clic(f, CasellaDi(1, 450));
        Assert.True(f.StoryboardAcceso);
        Assert.Equal("m3", f.Visto.Video[1].Materiale);
        Assert.True(Aspetta(() => f.Vista.Fotogramma is >= 300 and < 630));
        f.CaptureRenderedFrame()!.Save(Campioni.Foto("alternative.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        Clic(f, CasellaDi(2, 450)); // una sola accesa
        Assert.Equal([false, true], Prima().Alternative.Select(a => a.Accesa));
        Assert.Equal("m4", f.Visto.Video[1].Materiale);

        // La stessa casella nel pannello.
        CheckBox Casella(int n) => f.Proprieta.GetVisualDescendants().OfType<CheckBox>().First(b => b.Content as string == $"Alternativa {n}");
        Assert.True(Casella(2).IsChecked);
        Casella(2).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Prima().Accesa());

        // Clic sull'alternativa: il pannello parla di lei. Da lì si scambia.
        Clic(f, NellaTraccia(1, 560));
        Premi(f, "Scambia con la principale");
        Assert.Equal(("m3", "m2"), (Prima().Materiale, Prima().Alternative[0].Ripresa.Materiale));
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal("m2", Prima().Materiale);

        // Sul «+» delle alternative nel pannello, e poi non c'è più posto.
        var piu = f.Proprieta.GetVisualDescendants().OfType<Button>().Last(b => b.Tag is string);
        piu.BringIntoView();
        Aspetta(() => false, 1);
        Trascina(f, Materiale(1), piu.TranslatePoint(new Point(40, 30), f)!.Value);
        Assert.Equal([1, 2, 3], Prima().Alternative.Select(a => a.Traccia));
        Assert.Equal(3, f.Tempo.TracceInVista);

        // La musica sulla traccia non diventa un'alternativa.
        Trascina(f, Materiale(0), NellaTraccia(1, 450));
        Assert.Equal("m3", Prima().Alternative[0].Ripresa.Materiale);

        // Montando, quella accesa diventa la principale.
        for (var i = 0; i < 4; i++) if (Sc(f)[i].Riprese.Count == 0) f.Esegui(new MettiRipresa(Sc(f)[i].Id, "m2"));
        f.AccendiAlternativa(Prima().Alternative[0].Ripresa.Id, true);
        f.Monta();
        Assert.Equal(["m2", "m3", "m2", "m2"], P(f).Video.Select(c => c.Materiale));
    }, ConCopione("copione-alternative"));

    [Fact]
    public Task IlConfineFraDueRipreseSiTira() => Fai(f =>
    {
        var clip = InfoMedia.Leggi(Campioni.Video("copione-confine.mp4", 640, 360, 30, 240));
        f.Esegui(new MettiKeyFrame(Sc(f)[1].Id, [clip, clip], null));
        f.Esegui(new ModificaRipresa(Sc(f)[1].Riprese[1].Id, Inizio: 60));
        Dispatcher.UIThread.RunJobs();
        List<int> Da() => [.. Storyboard.Quadri(P(f)).Where(q => q.Numero == 2).Select(q => q.Da)];
        Assert.Equal([300, 465], Da());
        Point Confine() => NellaScena(f, Da()[1]) + new Point(2, 0);
        void Tira(int di, RawInputModifiers con)
        {
            var (da, a) = (Confine(), Confine() + new Point(di * f.Tempo.ScalaAttuale, 0));
            f.MouseMove(da);
            f.MouseDown(da, MouseButton.Left);
            for (var i = 1; i <= 5; i++) { f.MouseMove(da + (a - da) * i / 5, con | RawInputModifiers.LeftMouseButton); Dispatcher.UIThread.RunJobs(); }
            f.MouseUp(a, MouseButton.Left, con);
            Dispatcher.UIThread.RunJobs();
        }

        // Si aggancia al verso (390), le altre scene restano ferme, e la clip parte da lì.
        Tira(-73, RawInputModifiers.None);
        Assert.Equal([300, 390], Da());
        Assert.Equal(60, Sc(f)[1].Riprese[1].Inizio);
        Assert.Equal([0, 300, 630, 810], Sc(f).Select(s => s.Da));
        Assert.Equal(Sc(f)[1].Id, f.Tempo.Scelto);
        Assert.Equal("Sposta il confine di una ripresa", f.Banco.Montaggio.CosaAnnulla);

        // Con Ctrl la clip resta a tempo, e il confine si ferma dove la clip non ha altre immagini.
        Tira(40, RawInputModifiers.Control);
        Assert.Equal(60 + Da()[1] - 390, Sc(f)[1].Riprese[1].Inizio);
        Assert.InRange(Da()[1], 425, 435);
        Tira(-125, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal((330, 0), (Da()[1], Sc(f)[1].Riprese[1].Inizio));

        // Dal pannello, un fotogramma alla volta.
        Clic(f, NellaScena(f, 550));
        f.Proprieta.ScegliRipresa(Sc(f)[1].Riprese[1].Id);
        Dispatcher.UIThread.RunJobs();
        var piu = f.Proprieta.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => b.Content as string == "+ 1");
        piu.BringIntoView();
        Aspetta(() => false, 1);
        f.CaptureRenderedFrame()!.Save(Campioni.Foto("confine-riprese.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        piu.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([300, 331], Da());
        Premi(f, "Riprese in parti uguali");
        Assert.Equal([300, 465], Da());
    }, ConCopione("copione-confine-riprese"));

    [Fact]
    public Task AccendereMentreSuonaNonFermaLaMusica() => Fai(f =>
    {
        f.Muto = true;
        var s = Sc(f)[1];
        f.Esegui(new MettiRipresa(s.Id, "m2"));
        f.Esegui(new MettiAlternativa(Sc(f)[1].Riprese[0].Id, "m3"));
        var id = Sc(f)[1].Riprese[0].Alternative[0].Ripresa.Id;
        var r = f.Riproduttore!;
        r.Vai(330);
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 330));
        Premi(f, PhysicalKey.Space);
        Assert.True(Aspetta(() => { f.RequestAnimationFrame(_ => { }); return r.InMoto && r.Posizione >= 345; }));
        var dove = r.Posizione;
        f.AccendiAlternativa(id, true);
        Assert.Equal("m3", f.Visto.Video[1].Materiale);
        Assert.True(Aspetta(() => { f.RequestAnimationFrame(_ => { }); return r.InMoto && r.Posizione > dove + 10; }));
        Assert.InRange(r.Posizione, dove, 630); // riparte da lì, non dall'inizio della ripresa
        Premi(f, PhysicalKey.Space);
        Assert.True(Aspetta(() => !r.InMoto));
        // Da fermi resta fermo.
        f.AccendiAlternativa(id, false);
        Aspetta(() => false, 1);
        Assert.False(r.InMoto);
    }, ConCopione("copione-suona"));

    [Fact]
    public Task LoStoryboardNonSiConfondeConIlVideo() => Fai(f =>
    {
        f.Esegui(new AggiungiClip("m2", null, 0, 600)); // un video più corto della musica
        Dispatcher.UIThread.RunJobs();
        Assert.False(f.StoryboardAcceso);
        Assert.Same(P(f), f.Visto);
        f.MostraStoryboard(true);
        Assert.NotSame(P(f), f.Visto);
        Assert.True(f.BottoneStoryboard.IsChecked);
        Assert.False(f.Testi.IsVisible);
        Clic(f, f.Tempo.TranslatePoint(new Point(f.Tempo.X(1500), 10), f)!.Value);
        Assert.True(Aspetta(() => f.Vista.Fotogramma is > 1490 and < 1510)); // si va oltre la fine del video
        Assert.Single(P(f).Video); // il montaggio non è cambiato
        // Scrivere sul video spegne lo storyboard.
        f.Riproduttore!.Vai(100);
        Aspetta(() => f.Tempo.Testina == 100);
        f.Tempo.Focus();
        Premi(f, PhysicalKey.T);
        Assert.False(f.StoryboardAcceso);
        Assert.True(f.StoScrivendo);
        Premi(f, PhysicalKey.Escape);

        // Testi solo come guida: non si prendono nemmeno con il mouse.
        f.Esegui(new TestiSoloGuida(true));
        f.Tempo.Scegli(null);
        f.Riproduttore!.Vai(450);
        Aspetta(() => f.Tempo.Testina == 450);
        Assert.False(f.Testi.HitTest(f.Testi.Riquadro(P(f).Testi[1]).Center));
        f.Esegui(new TestiSoloGuida(false));
        Assert.True(f.Testi.HitTest(f.Testi.Riquadro(P(f).Testi[1]).Center));
    }, ConCopione("copione-video"));

    [Fact]
    public Task LaRigaDAmbraSegueZoomEMisura() => Fai(f =>
    {
        f.Riproduttore!.Vai(900);
        Assert.True(Aspetta(() => f.Tempo.Testina == 900));
        void Giusta() => Assert.Equal(f.Tempo.X(900), f.Tempo.RigaDAmbra!.Value, 1.0);
        Giusta();
        f.Width = 1200;
        Aspetta(() => f.Tempo.Bounds.Width < 1210);
        Giusta();
        f.Tempo.Zoom(3);
        Giusta();
        f.Tempo.Scorri(0);
        if (f.Tempo.X(900) > f.Tempo.Bounds.Width) Assert.Null(f.Tempo.RigaDAmbra); else Giusta();
        f.Tempo.Scorri(1000);
        Assert.Null(f.Tempo.RigaDAmbra); // è a sinistra, fuori
        f.Tempo.MostraTutto();
        Giusta();
    }, ConCopione("copione-riga"));

    /// <summary>Con venti scene la linea del tempo costava 28 ms a disegno, e lo storyboard saltava un fotogramma su sei.</summary>
    [Fact]
    public Task LoStoryboardRestaFluido() => Fai(f =>
    {
        if (Environment.GetEnvironmentVariable("ESSENZA_CLIP_MISURE") != "1") Assert.Skip("Misure: ESSENZA_CLIP_MISURE=1");
        f.Esegui(new Gruppo("Tante scene", [.. Sc(f).Select(s => new MettiRipresa(s.Id, "m2")), .. Enumerable.Range(0, 16).Select(i => new DividiScena(850 + i * 50))]));
        f.Esegui(new Gruppo("Immagini", [.. Sc(f).Where(s => s.Riprese.Count == 0).Select(s => new MettiRipresa(s.Id, "m3"))]));
        // Il caso pesante: due alternative per ogni ripresa, e una è una clip che si guarda.
        f.Esegui(new ImportaMateriali([InfoMedia.Leggi(Campioni.Video("copione-fluido.mp4", 1280, 720, 30, 240))]));
        f.Esegui(new Gruppo("Alternative", [.. Sc(f).SelectMany(s => s.Riprese).SelectMany(x => new Comando[] { new MettiAlternativa(x.Id, "m4"), new MettiAlternativa(x.Id, P(f).Materiali[^1].Id) })]));
        f.Esegui(new Gruppo("Accese", [.. Sc(f).SelectMany(s => s.Riprese).Select(x => new AccendiAlternativa(x.Alternative[1].Ripresa.Id))]));
        Aspetta(() => false, 3);
        var r = f.Riproduttore!;
        r.Vai(800);
        Aspetta(() => f.Vista.Fotogramma == 800);
        _ = r.Riproduci(muto: true);
        Assert.True(Aspetta(() => r.InMoto));
        Assert.True(Aspetta(() => { f.RequestAnimationFrame(_ => { }); return r.Posizione >= 1100; }, 20));
        TestContext.Current.TestOutputHelper!.WriteLine($"storyboard, {Sc(f).Count} scene: mostrati {r.Mostrati}, saltati {r.Saltati}");
        Assert.True(r.Saltati <= 30);
        r.Pausa();
    }, ConCopione("copione-fluido"));

    [Fact]
    public Task SceltoUnPassaggioSiVedeSubitoEGira() => Fai(f =>
    {
        f.Muto = true;
        var id = Sc(f)[1].Id;
        f.Esegui(new Gruppo("Prepara", [new MettiRipresa(Sc(f)[0].Id, "m4"), new MettiRipresa(id, "m2"), new MettiRipresa(id, "m3")]));
        Clic(f, NellaScena(f, 450));
        var b = Sc(f)[1].Riprese[1];
        f.Proprieta.ScegliRipresa(b.Id); // la 2b comincia a 465
        Dispatcher.UIThread.RunJobs();
        var r = f.Riproduttore!;
        void Scegli(string nome)
        {
            f.Proprieta.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(x => x.Content as string == nome).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
        Scegli("Tendina");
        Assert.Equal((TipoTransizione.Tendina, 30), (Sc(f)[1].Riprese[1].Transizione!.Tipo, Sc(f)[1].Riprese[1].Dissolvenza!.Value));
        Assert.Null(Sc(f)[1].Riprese[0].Transizione);
        Assert.True(f.InGiro);
        Assert.True(Aspetta(() => r.InMoto && r.Posizione >= 480));
        f.Proprieta.GetVisualDescendants().OfType<Button>().First(x => x.Content as string == "Usa per tutte").BringIntoView();
        Aspetta(() => false, 1);
        Fotografa(f, "transizioni-pannello.png");
        // Arriva a 525 e ricomincia da 435, da solo.
        var massimo = 0;
        Assert.True(Aspetta(() => { massimo = Math.Max(massimo, r.Posizione); return massimo > 500 && r.InMoto && r.Posizione < 470; }));
        Assert.InRange(massimo, 501, 525);
        // Se ne prova un altro mentre gira: continua, con quello nuovo.
        Scegli("Lampo");
        Assert.True(Aspetta(() => r.InMoto && f.InGiro));
        // Il colore si sceglie dalla tavolozza, e il giro continua.
        f.Proprieta.GetVisualDescendants().OfType<Button>().First(x => ToolTip.GetTip(x) as string == "verde monitor").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("#4DE6A0", Sc(f)[1].Riprese[1].Transizione!.Colore);
        Assert.True(Aspetta(() => r.InMoto && f.InGiro));
        f.Proprieta.GetVisualDescendants().OfType<Button>().First(x => x.Content as string == "Usa per tutte").BringIntoView();
        Assert.True(Aspetta(() => r.InMoto && r.Posizione >= 471));
        Fotografa(f, "transizioni-colore.png");
        Premi(f, PhysicalKey.Space);
        Assert.False(r.InMoto || f.InGiro);
        Aspetta(() => false, 1);
        Assert.False(r.InMoto);

        Premi(f, "Usa per tutte");
        Assert.Equal((TipoTransizione.Lampo, 15), (P(f).TransizioneNuove.Tipo, P(f).DissolvenzaNuove));
        Assert.Equal("#4DE6A0", P(f).TransizioneNuove.Colore);
        Assert.All(Sc(f)[1].Riprese, x => Assert.Null(x.Dissolvenza));
        Assert.Equal([0, 15, 15], new LineaTempo(f.Visto).Tratti.Take(3).Select(t => t.Dissolvenza));
        // Spostarsi con il mouse ferma il giro, e dopo non riparte.
        Clic(f, Punto(f, 200, VistaTempo.Corsia.Copione));
        Assert.True(Aspetta(() => !f.InGiro));
    }, ConCopione("copione-passaggi"));

    [Fact]
    public Task FotoDelCopione() => Fai(f =>
    {
        var id = Sc(f).Select(s => s.Id).ToList();
        f.Esegui(new Gruppo("Prepara", [new ModificaScena(id[1], "Strofa 1", "Lei cammina scalza fra i fiori bianchi.\nLuce fredda della luna."), new ModificaScena(id[2], "Ritornello", "I fiori si aprono tutti insieme"),
            new MettiRipresa(id[0], "m4"), new MettiRipresa(id[1], "m2"), new MettiRipresa(id[1], "m3"), new MettiRipresa(id[3], "m2")]));
        Clic(f, NellaScena(f, 450));
        Aspetta(() => false, 3);
        Fotografa(f, "copione-finestra.png");
        f.Tempo.Scegli(null);
        f.Riproduttore!.Vai(700);
        Aspetta(() => false, 1);
        Fotografa(f, "copione-scheda.png");
    }, ConCopione("copione-foto"));
}
