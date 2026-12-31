using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Test;

public static class Avvio
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Fase 3: la finestra disegnata in memoria, usata con mouse e tastiera come farebbe l'utente.</summary>
public partial class FinestraProve
{
    private static readonly Lazy<HeadlessUnitTestSession> Sessione = new(() => { App.ModoProva = true; return HeadlessUnitTestSession.StartNew(typeof(Avvio)); });

    private static bool Aspetta(Func<bool> pronto, int secondi = 10)
    {
        var limite = DateTime.Now.AddSeconds(secondi);
        do
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            if (pronto()) return true;
            Thread.Sleep(10);
        } while (DateTime.Now < limite);
        return false;
    }

    private static Task Fai(Action<FinestraPrincipale> prova, string? file = null) => Sessione.Value.Dispatch(() =>
    {
        _ = Campioni.Cartella;
        var f = new FinestraPrincipale(file is null ? [] : [file], true, Campioni.Copie);
        f.Show();
        Aspetta(() => f.Tempo.Bounds.Width > 0);
        try { prova(f); }
        finally { f.Close(); }
    }, TestContext.Current.CancellationToken);

    private static void Fotografa(Control f, string nome)
    {
        var foto = new RenderTargetBitmap(new PixelSize((int)f.Bounds.Width, (int)f.Bounds.Height));
        foto.Render(f);
#pragma warning disable CS0618
        foto.Save(Campioni.Foto(nome));
#pragma warning restore CS0618
    }

    private static Progetto P(FinestraPrincipale f) => f.Banco.Montaggio.Progetto;
    private static string Ordine(FinestraPrincipale f) => string.Join(" ", P(f).Video.Select(c => c.Id));

    private static Point Punto(FinestraPrincipale f, double fotogramma, VistaTempo.Corsia corsia = VistaTempo.Corsia.Video) =>
        f.Tempo.TranslatePoint(new Point(f.Tempo.X(fotogramma), f.Tempo.Riga(corsia).Y + 20), f)!.Value;

    private static void Trascina(FinestraPrincipale f, Point da, Point a, bool lascia = true)
    {
        f.MouseMove(da);
        f.MouseDown(da, MouseButton.Left);
        for (var i = 1; i <= 5; i++) { f.MouseMove(da + (a - da) * i / 5, RawInputModifiers.LeftMouseButton); Dispatcher.UIThread.RunJobs(); }
        if (lascia) f.MouseUp(a, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Clic(FinestraPrincipale f, Point p) { f.MouseMove(p); f.MouseDown(p, MouseButton.Left); f.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }

    private static void Premi(FinestraPrincipale f, PhysicalKey k, RawInputModifiers con = RawInputModifiers.None) { f.KeyPressQwerty(k, con); f.KeyReleaseQwerty(k, con); Dispatcher.UIThread.RunJobs(); }

    /// <summary>Tre clip (v5, v6, v7) da 100 fotogrammi prese dalla metà dei file, e una musica (a8).</summary>
    private static string TreClip(string nome)
    {
        var p = Campioni.Importa(new Progetto { Nome = "Prova della finestra" },
            Campioni.Video("finestra-rosso.mp4", 1280, 720, 30, 300, new SKColor(150, 50, 50)), Campioni.Video("finestra-verde.mp4", 1280, 720, 30, 300, new SKColor(40, 130, 70)),
            Campioni.Video("finestra-blu.mp4", 1280, 720, 30, 300, new SKColor(50, 60, 160)), Campioni.Nota("nota-finestra.wav", 9))
            .Fai(new AggiungiClip("m1", null, 100, 100), new AggiungiClip("m2", null, 100, 100), new AggiungiClip("m3", null, 100, 100), new AggiungiAudio("m4"));
        var file = Campioni.File(nome + ".eclip");
        FileProgetto.Scrivi(file, p);
        return file;
    }

    [Fact]
    public Task ApreUnProgettoEMostraIlFotogrammaGiusto() => Fai(f =>
    {
        Assert.True(Aspetta(() => f.Riproduttore!.Mostrati > 0));
        f.Riproduttore!.Vai(123);
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 123));
        Assert.Equal(123, f.Tempo.Testina);
        Premi(f, PhysicalKey.ArrowRight);
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 124));
        Premi(f, PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        Assert.True(Aspetta(() => f.Vista.Fotogramma == 94));
        // Sul righello: la testina va dove si preme.
        Clic(f, f.Tempo.TranslatePoint(new Point(f.Tempo.X(200), 10), f)!.Value);
        Assert.Equal(200, f.Tempo.Testina, 1.0);
    }, TreClip("apre"));

    [Fact]
    public Task TrascinareUnaClipCambiaLOrdine() => Fai(f =>
    {
        Trascina(f, Punto(f, 50), Punto(f, 290));
        Assert.Equal("v6 v7 v5", Ordine(f));
        Assert.Equal("v5", f.Tempo.Scelto);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal("v5 v6 v7", Ordine(f));
        Premi(f, PhysicalKey.ArrowRight, RawInputModifiers.Control);
        Assert.Equal("v6 v5 v7", Ordine(f));
        // Lasciata dov'era: nessun comando in più.
        var prima = P(f);
        Trascina(f, Punto(f, 40), Punto(f, 60));
        Assert.Same(prima, P(f));
    }, TreClip("ordine"));

    [Fact]
    public Task TirareIBordiAccorciaEAllunga() => Fai(f =>
    {
        // Fine della prima clip, poco prima del confine.
        var fine = Punto(f, 100) - new Point(3, 0);
        Trascina(f, fine, fine - new Point(40 * f.Tempo.ScalaAttuale, 0));
        Assert.Equal((100, 60.0), (P(f).Video[0].Inizio, P(f).Video[0].Durata), (a, b) => a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) <= 1);

        // Inizio della seconda, verso sinistra: riprende un pezzo del file.
        var inizio = Punto(f, P(f).Video[0].Durata) + new Point(3, 0);
        Trascina(f, inizio, inizio - new Point(30 * f.Tempo.ScalaAttuale, 0), lascia: false);
        Assert.Equal(100, P(f).Video[1].Durata); // finché non si lascia non cambia niente
        Assert.True(f.Tempo.Trascina);
        Premi(f, PhysicalKey.Escape);
        Assert.False(f.Tempo.Trascina);
        f.MouseUp(inizio, MouseButton.Left);
        Assert.Equal(100, P(f).Video[1].Durata);

        Trascina(f, inizio, inizio - new Point(30 * f.Tempo.ScalaAttuale, 0));
        Assert.Equal(130, P(f).Video[1].Durata, 1.0);
        Assert.Equal(70, P(f).Video[1].Inizio, 1.0);
    }, TreClip("bordi"));

    [Fact]
    public Task DividereETogliere() => Fai(f =>
    {
        f.Riproduttore!.Vai(140);
        Aspetta(() => f.Vista.Fotogramma == 140);
        Premi(f, PhysicalKey.S);
        Assert.Equal([100, 40, 60, 100], P(f).Video.Select(c => c.Durata));
        Clic(f, Punto(f, 120));
        Premi(f, PhysicalKey.Delete);
        Assert.Equal([100, 60, 100], P(f).Video.Select(c => c.Durata));
        Assert.Null(f.Tempo.Scelto);
        // Togliere la musica con lo stesso tasto.
        Clic(f, Punto(f, 50, VistaTempo.Corsia.Audio));
        Assert.Equal("a8", f.Tempo.Scelto);
        Premi(f, PhysicalKey.Delete);
        Assert.Empty(P(f).Audio);
    }, TreClip("dividere"));

    [Fact]
    public Task IMaterialiSiTrascinanoNelMontaggio() => Fai(f =>
    {
        var file = new[] { Campioni.Video("finestra-rosso.mp4", 1280, 720, 30, 300, new SKColor(150, 50, 50)), Campioni.Nota("nota-finestra.wav", 9) };
        _ = f.Ricevi(file);
        Assert.True(Aspetta(() => P(f).Materiali.Count == 2));
        Aspetta(() => f.Materiali.Righe.Count == 2 && f.Materiali.Righe[1].Bounds.Height > 0);
        Assert.Empty(P(f).Video);

        var prima = f.Materiali.Righe[0].TranslatePoint(new Point(40, 20), f)!.Value;
        Trascina(f, prima, Punto(f, 30));
        Assert.Equal("m1", Assert.Single(P(f).Video).Materiale);
        Aspetta(() => f.Materiali.Righe[1].Bounds.Height > 0);
        var musica = f.Materiali.Righe[1].TranslatePoint(new Point(40, 20), f)!.Value;
        Trascina(f, musica, Punto(f, 100, VistaTempo.Corsia.Audio));
        Assert.Equal(100, Assert.Single(P(f).Audio).Da, 1.0);
        // Lasciato fuori dalla linea del tempo: niente.
        var ora = P(f);
        Aspetta(() => f.Materiali.Righe[0].Bounds.Height > 0);
        Trascina(f, f.Materiali.Righe[0].TranslatePoint(new Point(40, 20), f)!.Value, new Point(700, 200));
        Assert.Same(ora, P(f));
        // File lasciati da Esplora risorse proprio sulla linea del tempo: importati e messi.
        _ = f.Ricevi([Campioni.Video("finestra-verde.mp4", 1280, 720, 30, 300, new SKColor(40, 130, 70))], new Point(f.Tempo.X(5), 80));
        Assert.True(Aspetta(() => P(f).Video.Count == 2));
        Assert.Equal("finestra-verde.mp4", P(f).Materiale(P(f).Video[0].Materiale).NomeFile);
    });

    [Fact]
    public Task LAnteprimaTrascinataCambiaLInquadratura() => Fai(f =>
    {
        f.Esegui(ImpostaFormato.DaNome("9:16"));
        Assert.True(Aspetta(() => f.Vista.Quadro is { Width: > 0 } q && q.Height > q.Width));
        Clic(f, Punto(f, 50));
        var centro = f.Vista.TranslatePoint(f.Vista.Quadro.Center, f)!.Value;
        var meta = new Point(f.Vista.Quadro.Width / 2, 0);
        Trascina(f, centro, centro + meta);
        Assert.True(P(f).Video[0].Inquadratura.CentroX < 0.45);
        Assert.Equal(0.5, P(f).Video[1].Inquadratura.CentroX);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control); // tutto il trascinamento è un passo solo
        Assert.Equal(0.5, P(f).Video[0].Inquadratura.CentroX);
    }, TreClip("inquadra"));

    [Fact]
    public Task IlCursoreDellaDissolvenzaEUnPassoSolo() => Fai(f =>
    {
        f.Muto = true;
        f.Esegui(new ImpostaTransizione(Durata: 3));
        Aspetta(() => false, 1); // il pannello si è ricostruito: il cursore deve prendere il suo posto
        var cursore = f.Proprieta.GetVisualDescendants().OfType<Slider>().Last(); // «Quanto dura», dopo i due del nero
        cursore.BringIntoView();
        Aspetta(() => false, 1);
        var da = cursore.TranslatePoint(new Point(10, cursore.Bounds.Height / 2), f)!.Value;
        Trascina(f, da, da + new Point(cursore.Bounds.Width / 3, 0));
        Assert.All(P(f).Video, c => Assert.InRange(c.Dissolvenza, 15, 50));
        Assert.Equal("Passaggio fra tutte le clip", f.Banco.Montaggio.CosaAnnulla);
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.All(P(f).Video, c => Assert.Equal(3, c.Dissolvenza));
    }, TreClip("cursore"));

    [Fact]
    public Task SeLeClipSonoCorteSiPropongonoSoloLeStradeBuone() => Fai(f =>
    {
        // 10 secondi di clip contro 9 di musica: si accorcia e basta.
        f.Esegui(new AdattaAllaMusica());
        Assert.Equal(270, new LineaTempo(P(f)).DurataVideo);
        // Tolta una clip ne restano 6 su 9: rallentare sarebbe troppo.
        f.Esegui(new TogliClip("v7"));
        Assert.Equal(["Ripeti le clip", "Finisci prima la musica, sfumando"], f.Strade(new AdattaAllaMusica()).Select(s => s.Nome));
    }, TreClip("corte"));

    [Fact]
    public Task ClaudeCambiaMentreUtenteTrascina() => Fai(f =>
    {
        Trascina(f, Punto(f, 50), Punto(f, 290), lascia: false);
        f.Banco.Montaggio.Esegui(new TogliClip("v5"), "Claude");
        Dispatcher.UIThread.RunJobs();
        f.MouseUp(Punto(f, 150), MouseButton.Left);
        Assert.Equal("v6 v7", Ordine(f)); // il trascinamento si lascia perdere, senza errori
    }, TreClip("insieme"));

    [Fact]
    public Task LoZoomTieneFermoIlPuntoSottoIlMouse() => Fai(f =>
    {
        var x = f.Tempo.X(150);
        var punto = Punto(f, 150);
        f.MouseWheel(punto, new Vector(0, 5), RawInputModifiers.Control);
        Assert.Equal(x, f.Tempo.X(150), 1.0);
        Assert.True(f.Tempo.ScorriMassimo > 0);
        Premi(f, PhysicalKey.Digit0, RawInputModifiers.Control);
        Assert.Equal(0, f.Tempo.ScorriMassimo, 0.5);
    }, TreClip("zoom"));

    [Fact]
    public Task ConLaFinestraIntornoLAnteprimaRestaFluida() => Fai(f =>
    {
        if (Environment.GetEnvironmentVariable("ESSENZA_CLIP_MISURE") != "1") Assert.Skip("Misure: ESSENZA_CLIP_MISURE=1");
        f.Esegui(new ImpostaDissolvenza(20));
        Aspetta(() => false, 3); // copie, miniature e onda
        var r = f.Riproduttore!;
        _ = r.Riproduci(muto: true);
        Assert.True(Aspetta(() => r.InMoto));
        // La finestra finta si addormenta se un giro non cambia niente: la si sveglia da fuori. Quella vera non ne ha bisogno (misurato).
        Assert.True(Aspetta(() => { f.RequestAnimationFrame(_ => { }); return !r.InMoto; }, 20));
        var disegno = System.Diagnostics.Stopwatch.StartNew();
        using (var foto = new RenderTargetBitmap(new PixelSize((int)f.Tempo.Bounds.Width, (int)f.Tempo.Bounds.Height)))
            for (var i = 0; i < 50; i++) foto.Render(f.Tempo);
        TestContext.Current.TestOutputHelper!.WriteLine($"finestra intera, disegnata dal processore: mostrati {r.Mostrati}, saltati {r.Saltati}; linea del tempo {disegno.Elapsed.TotalMilliseconds / 50:0.0} ms");
        // Anche quanti se ne vedono: con l'immagine ferma i saltati possono essere zero.
        // Il 90% perché qui disegna tutto il processore; nella finestra vera se ne vede circa il 99%.
        var durata = new LineaTempo(P(f)).Durata;
        Assert.InRange(r.Mostrati, durata * 0.9, durata + 1);
        Assert.True(r.Saltati <= durata * 0.1);
    }, TreClip("fluida"));

    [Fact]
    public Task FotoDellaFinestra() => Fai(f =>
    {
        f.Esegui(new ImpostaDissolvenza(20));
        f.Esegui(new MettiLogo(Motore.Media.InfoMedia.Leggi(Campioni.LogoDiProva)));
        f.Riproduttore!.Vai(90);
        Clic(f, Punto(f, 130));
        Aspetta(() => false, 4); // il tempo per miniature e onda
        Fotografa(f, "fase3-finestra.png");
        f.Nuovo();
        Aspetta(() => false, 1);
        Assert.Equal("Trascina dei file nella finestra, oppure chiedi a Claude", f.Stato);
    }, TreClip("foto"));
}
