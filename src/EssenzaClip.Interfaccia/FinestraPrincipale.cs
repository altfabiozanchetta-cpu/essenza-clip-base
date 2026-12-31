using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Claude;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// La finestra: materiali a sinistra, anteprima al centro, proprietà a destra, linea del tempo sotto.
/// Qui c'è com'è fatta e come segue il montaggio; le azioni dell'utente stanno in FinestraAzioni.cs.
/// </summary>
public sealed partial class FinestraPrincipale : Window
{
    private readonly VistaAnteprima _vista = new() { Margin = new Thickness(8, 0) };
    private readonly VistaTesti _testi;
    private readonly VistaTempo _tempo;
    private readonly VistaMateriali _materiali;
    private readonly VistaProprieta _proprieta;
    private readonly PannelloClaude _pannello;
    private readonly ColumnDefinition _colonnaDestra = new(270, GridUnitType.Pixel);
    private readonly Button _conClaude;
    private readonly Miniature _miniature;
    private readonly ScrollBar _barra = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(VistaTempo.Testa, 0, 0, 0), AllowAutoHide = false };
    private readonly TextBlock _ora = new() { VerticalAlignment = VerticalAlignment.Center, Width = 150, Foreground = Tinte.Chiaro };
    private readonly Button _play, _annulla, _ripeti, _dividi, _togli, _nome, _esporta, _progettoMenu;
    private readonly TextBlock _stato = new() { Classes = { "piccolo" }, Margin = new Thickness(12, 5), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _claude = new() { Classes = { "secondario", "piccolo" }, Margin = new Thickness(12, 5), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _esportato = new() { Classes = { "stato", "acceso" }, IsVisible = false, Focusable = false };
    private readonly Border _fantasma = new()
    {
        Background = Tinte.Superficie, BorderBrush = Tinte.Ambra, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3),
        Padding = new Thickness(8, 4), IsVisible = false,
    };
    private readonly Canvas _sopra = new() { IsHitTestVisible = false };
    private readonly DispatcherTimer _messaggio = new() { Interval = TimeSpan.FromSeconds(8) };

    private readonly CancellationTokenSource _chiusa = new();
    private readonly Impostazioni _impostazioni = Impostazioni.Carica();
    private readonly ServerMcp? _server;
    private readonly Banco _banco;
    private Montaggio? _montaggio;
    private Progetto _progetto = new();
    private string _usati = "", _preparazione = "";
    private bool _preparo, _inProva, _barraDaCodice, _chiudoComunque;
    private int? _ritorno;

    internal Banco Banco => _banco;
    internal Riproduttore? Riproduttore => _vista.Riproduttore;
    internal VistaAnteprima Vista => _vista;
    internal VistaTempo Tempo => _tempo;
    internal VistaMateriali Materiali => _materiali;
    internal VistaProprieta Proprieta => _proprieta;
    internal PannelloClaude Pannello => _pannello;
    internal string Stato => _stato.Text ?? "";

    public FinestraPrincipale() : this([], false) { }

    public FinestraPrincipale(string[] file, bool modoProva, CopieLeggere? copie = null)
    {
        var imp = _impostazioni;
        _banco = new Banco(copie ?? new CopieLeggere(imp.CartellaCopie, imp.LimiteCopieGB, imp.ProgrammaFfmpeg), imp.ProgrammaFfmpeg);
        _miniature = new Miniature(_banco.Copie);
        _testi = new VistaTesti(_vista) { Margin = _vista.Margin };
        _trasparenza = new VistaTrasparenza(_vista) { Margin = _vista.Margin };
        _still = new VistaStill(_vista) { Margin = _vista.Margin };
        _tempo = new VistaTempo(_miniature);
        _materiali = new VistaMateriali(_miniature);
        _proprieta = new VistaProprieta { Miniature = _miniature };
        Title = "Essenza Clip";
        (Width, Height, MinWidth, MinHeight) = (1440, 880, 980, 620);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Opened += (_, _) =>
        {
            // Su uno schermo piccolo la linea del tempo finirebbe sotto la barra di Windows.
            if (Screens.ScreenFromWindow(this) is { } s && (s.WorkingArea.Height < (Height + 40) * s.Scaling || s.WorkingArea.Width < Width * s.Scaling)) WindowState = WindowState.Maximized;
        };
        using (var icona = AssetLoader.Open(new Uri("avares://EssenzaClip/Risorse/icona.png"))) Icon = new WindowIcon(icona);

        _play = Pulsante("▶", "Avvia e ferma (spazio)", async () => await PlayPausa());
        (_play.Width, _play.HorizontalContentAlignment) = (44, HorizontalAlignment.Center);
        _annulla = Pulsante("↶", "Annulla (Ctrl+Z)", Annulla);
        _ripeti = Pulsante("↷", "Ripeti (Ctrl+Y)", Ripeti);
        _dividi = Pulsante("Dividi", "Divide la clip, o la scena scelta, dove sta la riga d'ambra (S)", Dividi);
        _togli = Pulsante("Togli", "Toglie quello che è scelto (Canc)", Togli);
        _nome = Pulsante("", "Cambia nome", async () => await Rinomina());
        _nome.Classes.Add("stato");
        _progettoMenu = Pulsante("Progetto ▾", "Nuovo, apri, salva", MostraMenuProgetto);
        _esporta = Pulsante("Esporta ▾", "Crea il video MP4 (Ctrl+E)", MostraMenuEsporta);
        _esporta.Classes.Add("accento");

        _conClaude = Pulsante("Claude", "Chiedi a Claude di lavorare sul montaggio (Ctrl+K)", () => MostraPannello(!_pannello!.IsVisible));
        _pannello = new PannelloClaude(_banco) { IsVisible = false, Finestra = CosaGuardaUtente, Impostazioni = () => _impostazioni };
        _pannello.MettiAzioni(AzioniClaude.Carica());

        _sopra.Children.Add(_fantasma);
        Content = new Panel { Children = { Disponi(), _sopra } };

        CollegaViste();
        AddHandler(KeyDownEvent, Tasti, RoutingStrategies.Tunnel);
        _messaggio.Tick += (_, _) => { _messaggio.Stop(); MostraStato(); };
        Closing += Chiudendo;
        Closed += (_, _) =>
        {
            _server?.FermaInSottofondo();
            _pannello.Chiudi();
            _chiusa.Cancel();
            _messaggio.Stop();
            Riproduttore?.Dispose();
            _miniature.Dispose();
            _banco.Dispose(); // ferma l'esportazione e salva
        };

        var r = new Riproduttore(_progetto, _banco.Copie);
        r.Finito += () => Dispatcher.UIThread.Post(() => { if (_giro is not null) Rigira(); else AggiornaTempi(); });
        r.Errore += m => Dispatcher.UIThread.Post(() => Dici(m));
        _vista.Riproduttore = r;
        // Il banco avvisa da qualsiasi thread: si torna su quello della finestra e si guarda l'ultimo stato.
        _banco.Cambiato += _ => Dispatcher.UIThread.Post(Mostra);
        _banco.Avviso += m => Dispatcher.UIThread.Post(() => Dici(m));
        _banco.EsportazioneCambiata += e => Dispatcher.UIThread.Post(() => MostraEsportazione(e));
        if (!modoProva)
        {
            _server = new ServerMcp(_banco, imp.PortaMcp, c => Dispatcher.UIThread.Post(() => { _claude.Text = $"● Claude: {c}"; _pannello.Attivita(c); }), f =>
            {
                if (f.Length > 0) Apri(f[0]);
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
            });
            Opened += async (_, _) =>
            {
                try { await _server.AvviaAsync(); }
                catch (IOException) { _claude.Text = $"Claude non può collegarsi: la porta {imp.PortaMcp} è occupata."; }
            };
        }

        Mostra();
        if (file.Length > 0) Apri(file[0]);
    }

    private static Button Pulsante(string testo, string spiegazione, Action cosa)
    {
        var b = new Button { Content = testo, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(b, spiegazione);
        b.Click += (_, _) => cosa();
        return b;
    }

    private static StackPanel Fila(HorizontalAlignment dove, params Control[] figli)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = dove, VerticalAlignment = VerticalAlignment.Center };
        s.Children.AddRange(figli);
        return s;
    }

    private Grid Disponi()
    {
        Bitmap icona;
        using (var f = AssetLoader.Open(new Uri("avares://EssenzaClip/Risorse/icona.png"))) icona = Bitmap.DecodeToHeight(f, 56);
        _nome.FontSize = 14;
        var alto = new Panel
        {
            Margin = new Thickness(12, 8),
            Children =
            {
                Fila(HorizontalAlignment.Left, new Image { Source = icona, Width = 28, Height = 28 }, _nome),
                Fila(HorizontalAlignment.Right, _conClaude, _progettoMenu, _esporta),
            },
        };

        var centro = new Grid { ColumnDefinitions = [new ColumnDefinition(270, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star), _colonnaDestra] };
        var sinistra = new Border { Child = _materiali, BorderBrush = Tinte.Linea, BorderThickness = new Thickness(0, 0, 1, 0) };
        var destra = new Border { Child = new Panel { Children = { _proprieta, _pannello } }, BorderBrush = Tinte.Linea, BorderThickness = new Thickness(1, 0, 0, 0) };
        var mezzo = new Panel { Children = { _casella, _vista, _trasparenza, _testi, _still, _targa } };
        centro.Children.AddRange([sinistra, mezzo, destra]);
        Grid.SetColumn(mezzo, 1);
        Grid.SetColumn(destra, 2);

        var comandi = new Panel
        {
            Margin = new Thickness(12, 8),
            Children =
            {
                Fila(HorizontalAlignment.Left, _annulla, _ripeti, _dividi, _togli, Pulsante("+ Testo", "Scrivi sul video, dove sta la riga d'ambra (T)", () => NuovoTesto())),
                Fila(HorizontalAlignment.Center, _play, _ora, _bottoneStoryboard),
                Fila(HorizontalAlignment.Right,
                    Pulsante("−", "Rimpicciolisci (Ctrl+rotella)", () => _tempo.Zoom(1 / 1.5)),
                    Pulsante("Tutto", "Vedi tutto il montaggio (Ctrl+0)", _tempo.MostraTutto),
                    Pulsante("+", "Ingrandisci (Ctrl+rotella)", () => _tempo.Zoom(1.5))),
            },
        };

        var basso = new DockPanel();
        var destraBasso = Fila(HorizontalAlignment.Right, _esportato, _claude);
        DockPanel.SetDock(destraBasso, Dock.Right);
        basso.Children.AddRange([destraBasso, _stato]);

        var tutto = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto,Auto") };
        Control[] righe = [alto, centro, comandi, _tempo, _barra, basso];
        for (var i = 0; i < righe.Length; i++) Grid.SetRow(righe[i], i);
        tutto.Children.AddRange(righe);
        return tutto;
    }

    private void CollegaViste()
    {
        _vista.Cambiata += AggiornaTempi;
        _vista.Trascinata += SpostaInquadratura;
        _vista.TrascinamentoPerso += FineProva;

        _tempo.Vai += f => { LasciaSagoma(); _giro = null; Riproduttore?.Vai(f); AggiornaTempi(); };
        _tempo.SceltaCambiata += MostraScelta;
        _tempo.InProva += Prova;
        _tempo.ProvaFinita += FineProva;
        _tempo.Fatto += (c, testina) => Esegui(c, testina);
        _tempo.VistaCambiata += () =>
        {
            _barraDaCodice = true;
            _barra.Maximum = _tempo.ScorriMassimo;
            _barra.ViewportSize = _tempo.Pagina;
            _barra.LargeChange = _tempo.Pagina * 0.8;
            _barra.SmallChange = _tempo.Pagina * 0.1;
            _barra.Value = _tempo.Scorrimento;
            _barra.Opacity = _tempo.ScorriMassimo > 0.5 ? 1 : 0; // il posto resta: la finestra non salta
            _barraDaCodice = false;
        };
        _barra.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty && !_barraDaCodice) _tempo.Scorri(_barra.Value); };

        _materiali.Importa += async () => await ScegliFile();
        _materiali.Fatto += c => Esegui(c);
        _materiali.MostraFile += m => MostraNellaCartella(m.Percorso);
        _materiali.Ritrova += async m => await Ritrova(m);
        _materiali.Trascina += TrascinaMateriale;

        _proprieta.InProva += ProvaComando;
        _proprieta.Fatto += (c, _) =>
        {
            var passaggio = c as ImpostaTransizione;
            Esegui(c, _inProva && passaggio is null ? Riproduttore?.Posizione : null);
            // Scelto un passaggio, lo si vede subito.
            if (passaggio is not null) GuardaPassaggio(passaggio.Id);
        };
        _proprieta.MettiLogo += MettiLogo;
        _proprieta.CaricaLogo += async () => await CaricaLogo();
        _proprieta.TogliLogo += TogliLogo;
        _proprieta.Dividi += Dividi;
        CollegaTesti();
        CollegaCopione();
        CollegaTrasparenza();
        CollegaStill();

        _esportato.Click += (_, _) => { if (_esportato.Tag is string f && File.Exists(f)) MostraNellaCartella(f); };
        _miniature.Pronta += () => Dispatcher.UIThread.Post(() => { _tempo.InvalidateVisual(); _materiali.AggiornaImmagini(); _proprieta.AggiornaImmagini(); }, DispatcherPriority.Background);

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            var file = e.DataTransfer.TryGetFiles()?.Select(f => f.Path.LocalPath).ToArray() ?? [];
            var posto = _proprieta.IsEffectivelyVisible ? _proprieta.Arriva(e.GetPosition(_proprieta)) : null;
            _proprieta.Arriva(null);
            if (file.Length > 0) await Ricevi(file, e.GetPosition(_tempo), posto, e.GetPosition(_trasparenza));
        });
    }

    // ───────────── Seguire il montaggio ─────────────

    private void Mostra()
    {
        var m = _banco.Montaggio;
        var p = m.Progetto;
        var nuovo = !ReferenceEquals(m, _montaggio);
        if (Riproduttore is not { } r || (!nuovo && ReferenceEquals(p, _progetto) && !_inProva)) return;
        var prima = _progetto;
        (_montaggio, _progetto, _inProva, _giro) = (m, p, false, null);
        if (nuovo) { (_aTempo, _testi.Avviso) = (null, null); _proprieta.LasciaCampo(); }
        DecidiStoryboard(prima, p, nuovo);
        var testina = nuovo ? 0 : _ritorno ?? _tempo.Testina;
        _ritorno = null;
        r.Aggiorna(_visto);
        r.Vai(testina);
        _tempo.Mostra(p, nuovo);
        _materiali.Mostra(p);
        MostraScelta();
        _nome.Content = p.Nome;
        Title = $"{p.Nome} · Essenza Clip";
        if (m.HaUnFile) _impostazioni.Ricorda(m.Percorso);
        AggiornaTempi();
        MostraStato();

        // Claude ha cambiato qualcosa mentre l'utente scrive: si continua a scrivere, a meno che la scritta non ci sia più.
        if (_scrivo is { } scritta) { if (nuovo || p.Testi.All(t => t.Id != scritta)) LasciaScrittura(); else MostraScritto(); }

        // Le copie servono solo se cambiano i video usati.
        var usati = string.Join("|", Usati(p).Select(x => x.Percorso));
        if (usati == _usati) return;
        _usati = usati;
        if (!_preparo) _ = PreparaCopie();
    }

    private void MostraScelta()
    {
        LasciaSagoma();
        _proprieta.Mostra(_progetto, _tempo.Scelto);
        _vista.SiTrascina = !_storyboard && _progetto.Video.Any(c => c.Id == _tempo.Scelto);
        if (Riproduttore is { } r) r.Intero = _progetto.Testi.Any(t => t.Id == _tempo.Scelto) ? _tempo.Scelto : null;
        MostraTesti();
        _togli.IsEnabled = _tempo.Scelto is not null && ScenaScelta is null;
        _dividi.IsEnabled = _progetto.Video.Count > 0 || HaScene(_progetto);
        var m = _banco.Montaggio;
        _annulla.IsEnabled = m.CosaAnnulla is not null;
        _ripeti.IsEnabled = m.CosaRipeti is not null;
        _pannello.AggiornaAnnulla();
        ToolTip.SetTip(_annulla, m.CosaAnnulla is { } a ? $"Annulla: {a} (Ctrl+Z)" : "Annulla (Ctrl+Z)");
        ToolTip.SetTip(_ripeti, m.CosaRipeti is { } b ? $"Ripeti: {b} (Ctrl+Y)" : "Ripeti (Ctrl+Y)");
    }

    // ───────────── Claude ─────────────

    /// <summary>Il pannello di Claude prende il posto delle proprietà, un poco più largo.</summary>
    internal void MostraPannello(bool si)
    {
        (_pannello.IsVisible, _proprieta.IsVisible) = (si, !si);
        AllargaDestra();
        _conClaude.Classes.Set("accento", si);
        if (si) _pannello.Fuoco(); else _tempo.Focus();
    }

    private string CosaGuardaUtente()
    {
        var p = _progetto;
        var s = $"Montaggio: «{p.Nome}», {Racconto.Breve(p)}.\nLa riga d'ambra è al secondo {p.Secondi(_tempo.Testina):0.##}.";
        var sotto = new LineaTempo(p).Visibili(_tempo.Testina).Select(t => $"{p.Materiale(t.Clip.Materiale).NomeFile} ({t.Clip.Id})").ToList();
        if (sotto.Count > 0) s += $" Lì si vede: {string.Join(" e ", sotto)}.";
        if (HaScene(p)) s += $"\nCopione: la riga d'ambra è nella ripresa {Storyboard.NomeA(p, _tempo.Testina)}. L'utente guarda {(_storyboard ? "lo storyboard" : "il montaggio")}.";
        return s + (_tempo.Scelto is { } id ? $"\nHa scelto: {id}." : "\nNon ha scelto niente.");
    }

    private void MostraTesti()
    {
        if (Riproduttore is not { } r) return;
        var f = r.InMoto ? _vista.Fotogramma : r.Posizione;
        _testi.Mostra(_progetto, f, _tempo.Scelto, r.InMoto);
        _trasparenza.Mostra(_progetto, f, _tempo.Scelto, r.InMoto, _storyboard);
        MostraStill();
    }

    /// <summary>Un messaggio per qualche secondo, poi torna lo stato normale.</summary>
    private void Dici(string messaggio)
    {
        _stato.Text = messaggio;
        _stato.Foreground = Tinte.Ambra;
        _messaggio.Stop();
        _messaggio.Start();
    }

    private void MostraStato()
    {
        if (_messaggio.IsEnabled) return;
        _stato.Foreground = Tinte.Secondario;
        var p = _progetto;
        var mancanti = FileProgetto.Mancanti(p);
        _stato.Text = mancanti.Count > 0 ? $"Non trovo più: {string.Join(", ", mancanti.Select(m => m.NomeFile))}. Tasto destro sul materiale per indicare dov'è."
            : _preparazione != "" ? _preparazione
            : p.Video.Count == 0 && HaScene(p) ? $"{p.Copione!.Scene.Count} scene · {Foglio.Ora(p.Secondi(Scene.Fine(p)))} · " + (Storyboard.Mancanti(p) is { Count: > 0 } v ? $"manca il key frame in: {string.Join(", ", v.Select(x => x.Numero))}" : "tutti i key frame ci sono")
            : p.Video.Count == 0 ? "Trascina dei file nella finestra, oppure chiedi a Claude"
            : $"{p.Video.Count} clip · {Foglio.Ora(p.Secondi(new LineaTempo(p).Durata))} · {p.Larghezza}×{p.Altezza} · " +
              (_banco.Montaggio.HaUnFile ? "si salva da solo" : "si salva da solo, ma non ha ancora un nome");
    }

    private void AggiornaTempi()
    {
        if (Riproduttore is not { } r) return;
        var p = _progetto;
        _play.Content = r.InMoto || _giro is not null ? "❚❚" : "▶";
        var f = r.InMoto ? _vista.Fotogramma : r.Posizione;
        _ora.Text = $"{Ora(f)} / {Ora(new LineaTempo(_visto).Durata)}";
        MostraTesti();
        if (_inProva) return; // durante una prova si guarda un altro punto, ma la testina resta dov'era
        _tempo.Testina = f;
        if (r.InMoto) _tempo.Segui();

        string Ora(int n) => $"{n / p.Fps / 60:00}:{n / p.Fps % 60:00},{n % p.Fps:00}";
    }

    private static List<Materiale> Usati(Progetto p) =>
        p.Video.Select(c => c.Materiale).Concat(Scene.Riprese(p).Select(r => r.Materiale).Concat(p.Trasparenze.Select(t => t.Materiale)).OfType<string>()).Distinct().Select(p.Materiale).Where(m => m.Tipo == TipoMateriale.Video && File.Exists(m.Percorso)).ToList();

    /// <summary>Una copia alla volta, sempre per il montaggio di adesso. Durante un'esportazione si aspetta: il PC serve a quella.</summary>
    private async Task PreparaCopie()
    {
        _preparo = true;
        var falliti = new HashSet<string>();
        try
        {
            while (true)
            {
                var p = _progetto;
                var video = Usati(p);
                var fare = video.Where(m => !falliti.Contains(m.Percorso) && _banco.Copie.VideoPronto(m, p.Fps) is null).ToList();
                if (fare.Count == 0) break;
                if (_banco.Esportazione is { Stato: StatoEsportazione.InCorso }) { await Task.Delay(500, _chiusa.Token); continue; }
                _preparazione = $"Preparo l'anteprima fluida: {video.Count - fare.Count + 1} di {video.Count}. Intanto puoi lavorare.";
                MostraStato();
                try { await _banco.Copie.Video(fare[0], p.Fps, _chiusa.Token); Riproduttore?.CopiePronte(); }
                catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException)
                {
                    falliti.Add(fare[0].Percorso); // l'anteprima usa l'originale
                    Registro.Scrivi("Clip", $"Copia leggera non riuscita: {e.Message}");
                }
            }
        }
        catch (OperationCanceledException) { return; }
        finally { (_preparo, _preparazione) = (false, ""); }
        MostraStato();
    }

    private void MostraEsportazione(Esportazione e)
    {
        _esporta.Content = e.Stato == StatoEsportazione.InCorso ? $"Ferma ({e.Frazione * 100:0}%)" : "Esporta ▾";
        _esportato.IsVisible = e.Stato == StatoEsportazione.Finita;
        if (e.Stato == StatoEsportazione.Finita)
        {
            _esportato.Content = $"Video pronto: {Path.GetFileName(e.File)} · mostra nella cartella".Replace("_", "__");
            _esportato.Tag = e.File;
        }
        else if (e.Stato == StatoEsportazione.Fallita) Dici($"Esportazione non riuscita: {e.Errore}");
        else if (e.Stato == StatoEsportazione.Annullata) Dici("Esportazione fermata.");
    }

    private static void MostraNellaCartella(string file) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false })?.Dispose();
}
