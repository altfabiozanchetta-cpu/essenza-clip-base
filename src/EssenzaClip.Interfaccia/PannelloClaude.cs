using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Claude;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// Claude dentro la finestra: l'utente scrive cosa vuole e Claude lo fa sul montaggio aperto, con gli stessi strumenti MCP.
/// Ogni richiesta si può annullare tutta insieme.
/// </summary>
public sealed class PannelloClaude : UserControl
{
    private readonly Banco _banco;
    private readonly StackPanel _fogli = new() { Spacing = 14, Margin = new Thickness(0, 0, 10, 0) };
    private readonly ScrollViewer _scorri;
    private readonly WrapPanel _azioni = new() { ItemSpacing = 4, LineSpacing = 4 };
    private readonly TextBox _domanda = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, MaxHeight = 160,
        PlaceholderText = "Cosa faccio? Per esempio: metti il logo più piccolo",
    };
    private readonly TextBlock _stato = new() { Classes = { "secondario", "piccolo" }, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _invia, _ferma, _annullaTutto;
    private string? _sessione;
    private CancellationTokenSource? _lavoro;
    private (Montaggio Montaggio, Progetto Prima)? _punto;

    public PannelloClaude(Banco banco)
    {
        _banco = banco;
        _invia = Pulsante("Invia", "Invio. Per andare a capo: Maiusc+Invio", async () => await Invia(_domanda.Text ?? ""), "accento");
        _ferma = Pulsante("Ferma", "Claude si ferma. Quello che ha già fatto resta: si può annullare", () => _lavoro?.Cancel(), "pericolo");
        _ferma.IsVisible = false;
        _annullaTutto = Pulsante("Annulla tutto quello che ha fatto", "Il montaggio torna com'era prima dell'ultima richiesta", AnnullaTutto, "piccolo");
        _annullaTutto.IsVisible = false;
        var nuova = Pulsante("Ricomincia", "Claude dimentica la conversazione. Il montaggio non cambia", Ricomincia, "piccolo");
        _scorri = new ScrollViewer { Content = _fogli };

        var titolo = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = "Claude", FontSize = 17, FontWeight = FontWeight.Light, Foreground = Tinte.Chiaro },
                new Border { Width = 18, Height = 2, Background = Tinte.Ambra, HorizontalAlignment = HorizontalAlignment.Left },
            },
        };
        var testa = new Panel { Margin = new Thickness(0, 0, 0, 10), Children = { titolo, nuova } };
        nuova.HorizontalAlignment = HorizontalAlignment.Right;
        nuova.VerticalAlignment = VerticalAlignment.Top;
        var pulsanti = new DockPanel { Children = { _invia, _ferma, _stato } };
        DockPanel.SetDock(_invia, Dock.Right);
        DockPanel.SetDock(_ferma, Dock.Right);
        _stato.Margin = new Thickness(0, 0, 8, 0);
        _annullaTutto.HorizontalAlignment = HorizontalAlignment.Left;
        var basso = new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0), Children = { _annullaTutto, _azioni, _domanda, pulsanti } };

        var tutto = new DockPanel { Margin = new Thickness(14, 10), Children = { testa, basso, _scorri } };
        DockPanel.SetDock(testa, Dock.Top);
        DockPanel.SetDock(basso, Dock.Bottom);
        Content = tutto;

        // In Tunnel: altrimenti la casella si prende l'Invio e va a capo.
        _domanda.AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true;
            await Invia(_domanda.Text ?? "");
        }, RoutingStrategies.Tunnel);
    }

    private static Button Pulsante(string testo, string spiegazione, Action cosa, string classe)
    {
        var b = new Button { Content = testo, Classes = { classe }, Focusable = false };
        ToolTip.SetTip(b, spiegazione);
        b.Click += (_, _) => cosa();
        return b;
    }

    // Collegamenti con la finestra.
    /// <summary>Cosa sta guardando l'utente, a parole.</summary>
    public Func<string> Finestra { get; set; } = () => "";
    public Func<Impostazioni> Impostazioni { get; set; } = () => new();

    /// <summary>Chi risponde: Claude Code, oppure un finto Claude nelle prove.</summary>
    internal Func<RichiestaClaude, Action<string>, CancellationToken, Task<RispostaClaude>>? Rispondi { get; set; }
    internal bool InCorso => _lavoro is not null;
    internal string Stato => _stato.Text ?? "";
    internal bool SiAnnulla => _annullaTutto.IsVisible;
    internal TextBox Domanda => _domanda;
    internal IEnumerable<string> Scritti => _fogli.Children.OfType<SelectableTextBlock>().Select(t => t.Text ?? "");

    public void MettiAzioni(IEnumerable<AzioneClaude> azioni)
    {
        _azioni.Children.Clear();
        foreach (var a in azioni) _azioni.Children.Add(Pulsante(a.Nome.Replace("_", "__"), a.Istruzione, async () => await Invia(a.Istruzione, a.Nome), "piccolo"));
    }

    /// <summary>Mette una richiesta nella casella, senza mandarla: l'utente può aggiungere qualcosa.</summary>
    public void Proponi(string istruzione)
    {
        _domanda.Text = istruzione;
        _domanda.CaretIndex = istruzione.Length;
        Fuoco();
    }

    public void Fuoco() => Dispatcher.UIThread.Post(() => _domanda.Focus(), DispatcherPriority.Loaded);

    /// <summary>Uno strumento sta lavorando: l'utente vede a che punto è.</summary>
    public void Attivita(string cosa) { if (InCorso) _stato.Text = $"Claude {cosa}…"; }

    private SelectableTextBlock Foglio(string testo, IBrush colore)
    {
        var t = new SelectableTextBlock { Text = testo, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 20, Foreground = colore, SelectionBrush = Tinte.AmbraVelo };
        _fogli.Children.Add(t);
        Dispatcher.UIThread.Post(_scorri.ScrollToEnd, DispatcherPriority.Background);
        return t;
    }

    internal async Task Invia(string istruzione, string? nome = null)
    {
        if (string.IsNullOrWhiteSpace(istruzione) || InCorso) return;
        var imp = Impostazioni();
        var rispondi = Rispondi;
        if (rispondi is null)
        {
            if (ClaudeCodice.Trova(imp.ProgrammaClaude) is not { } programma)
            {
                _stato.Text = "Non trovo Claude Code (claude.exe). Installalo, oppure scrivi dov'è in impostazioni.json.";
                return;
            }
            rispondi = new ClaudeCodice(programma).ChiediAsync;
        }

        using var lavoro = _lavoro = new CancellationTokenSource();
        var m = _banco.Montaggio;
        _punto = (m, m.Progetto);
        (_ferma.IsVisible, _invia.IsVisible, _azioni.IsEnabled, _annullaTutto.IsVisible) = (true, false, false, false);
        _domanda.Text = "";
        _stato.Text = "Claude ci pensa…";
        Foglio(nome ?? istruzione.Trim(), Tinte.Secondario);
        var risposta = Foglio("", Tinte.Testo);
        Registro.Scrivi("Utente", $"chiede a Claude: {(istruzione.Length > 80 ? istruzione[..80] + "…" : istruzione)}");

        var richiesta = new RichiestaClaude(istruzione, Finestra(), imp.PortaMcp, _sessione, imp.ModelloClaude);
        var scritto = new StringBuilder();
        var inAttesa = false;
        void Pezzo(string p)
        {
            lock (scritto)
            {
                scritto.Append(p);
                if (inAttesa) return;
                inAttesa = true;
            }
            Dispatcher.UIThread.Post(() =>
            {
                // Se l'utente sta rileggendo più su, la lettura non gli scappa.
                var inFondo = _scorri.Offset.Y >= _scorri.Extent.Height - _scorri.Viewport.Height - 30;
                lock (scritto) (inAttesa, risposta.Text) = (false, scritto.ToString());
                if (inFondo) Dispatcher.UIThread.Post(_scorri.ScrollToEnd, DispatcherPriority.Background);
            }, DispatcherPriority.Background);
        }

        try
        {
            var r = await Task.Run(() => rispondi(richiesta, Pezzo, lavoro.Token), lavoro.Token);
            // Se la conversazione non si può riprendere, la prossima volta se ne comincia una nuova.
            _sessione = r.Errore ? null : r.Sessione ?? _sessione;
            lock (scritto) { scritto.Clear(); scritto.Append(r.Testo); }
            risposta.Text = r.Testo;
            if (r.Errore) risposta.Foreground = Tinte.Errore;
            _stato.Text = r.Errore ? "Non è riuscito." : "";
        }
        catch (OperationCanceledException) { _stato.Text = "Fermato."; }
        catch (Exception e) // Claude Code può mancare, o non partire: l'utente deve leggerlo qui
        {
            risposta.Text = e.Message;
            risposta.Foreground = Tinte.Errore;
            _stato.Text = "Non è riuscito.";
        }
        _lavoro = null;
        if (string.IsNullOrEmpty(risposta.Text)) _fogli.Children.Remove(risposta);
        (_ferma.IsVisible, _invia.IsVisible, _azioni.IsEnabled) = (false, true, true);
        AggiornaAnnulla();
    }

    /// <summary>Il pulsante c'è solo quando serve: stesso montaggio, e qualcosa da togliere.</summary>
    public void AggiornaAnnulla() =>
        _annullaTutto.IsVisible = !InCorso && _punto is { } p && ReferenceEquals(p.Montaggio, _banco.Montaggio) && p.Montaggio.PassiDa(p.Prima) > 0;

    private void AnnullaTutto()
    {
        if (_punto is not { } p) return;
        _punto = null;
        _stato.Text = p.Montaggio.AnnullaFino(p.Prima) > 0 ? "Tutto come prima. Con Ctrl+Y si rifà." : "";
        AggiornaAnnulla();
    }

    internal void Ricomincia()
    {
        _lavoro?.Cancel();
        _sessione = null;
        _fogli.Children.Clear();
        _stato.Text = "";
        _domanda.Focus();
    }

    public void Chiudi() => _lavoro?.Cancel();
}
