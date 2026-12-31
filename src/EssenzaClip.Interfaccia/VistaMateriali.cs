using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>I file importati. Si trascinano sulla linea del tempo, oppure si mettono in fondo con il + o con un doppio clic.</summary>
internal sealed class VistaMateriali : DockPanel
{
    private readonly Miniature _miniature;
    private readonly StackPanel _elenco = new() { Spacing = 2, Margin = new Thickness(6, 0) };
    private readonly TextBlock _vuoto = new()
    {
        Text = "Trascina qui video, immagini e musica, anche una cartella intera.",
        Classes = { "secondario" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 6),
    };
    private readonly Button _tutti = new() { Content = "Metti tutto in fila", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(10, 6), Focusable = false };
    private readonly Dictionary<string, Image> _immagini = [];
    private Progetto _progetto = new();
    private (Materiale M, Point Da, bool Mosso)? _t;

    public event Action? Importa;
    public event Action<Comando>? Fatto;
    public event Action<Materiale>? Ritrova;
    public event Action<Materiale>? MostraFile;
    /// <summary>Trascinamento: il materiale, il mouse, e se è stato lasciato. Materiale nullo = lasciato perdere.</summary>
    public event Action<Materiale?, PointerEventArgs?, bool>? Trascina;

    internal IReadOnlyList<Control> Righe => _elenco.Children;

    public VistaMateriali(Miniature miniature)
    {
        _miniature = miniature;
        var importa = new Button { Content = "+ Importa", Classes = { "accento", "piccolo" }, Focusable = false };
        ToolTip.SetTip(importa, "Aggiungi file (Ctrl+I)");
        importa.Click += (_, _) => Importa?.Invoke();
        var alto = new DockPanel { Margin = new Thickness(12, 8, 10, 6) };
        SetDock(importa, Dock.Right);
        alto.Children.AddRange([importa, new TextBlock { Text = "Materiali", VerticalAlignment = VerticalAlignment.Center }]);
        SetDock(alto, Dock.Top);
        SetDock(_tutti, Dock.Bottom);
        _tutti.Click += (_, _) => Fatto?.Invoke(new MettiNelMontaggio(NonUsati()));
        Children.AddRange([alto, _tutti, new ScrollViewer { Content = new StackPanel { Children = { _vuoto, _elenco } } }]);
        Costruisci();
    }

    private List<string> NonUsati()
    {
        // La musica insieme alle clip solo se non ce n'è già una; il logo, che è un'immagine, è già usato.
        var usati = Usati();
        return _progetto.Materiali.Where(m => !usati.Contains(m.Id) && File.Exists(m.Percorso) && (m.Tipo != TipoMateriale.Audio || _progetto.Audio.Count == 0)).Select(m => m.Id).ToList();
    }

    private HashSet<string> Usati() => [.. _progetto.Video.Select(c => c.Materiale), .. _progetto.Audio.Select(a => a.Materiale), .. _progetto.Grafica.Select(g => g.Materiale), .. _progetto.Trasparenze.Select(t => t.Materiale).OfType<string>(), .. KeyFrame(_progetto)];

    private static IEnumerable<string> KeyFrame(Progetto p) => Scene.Riprese(p).Select(r => r.Materiale).OfType<string>();

    public void Mostra(Progetto p)
    {
        var uguale = ReferenceEquals(p.Materiali, _progetto.Materiali) && ReferenceEquals(p.Video, _progetto.Video) && ReferenceEquals(p.Audio, _progetto.Audio) && ReferenceEquals(p.Grafica, _progetto.Grafica) && ReferenceEquals(p.Trasparenze, _progetto.Trasparenze) && KeyFrame(p).SequenceEqual(KeyFrame(_progetto));
        _progetto = p;
        if (!uguale) Costruisci();
    }

    private void Costruisci()
    {
        _elenco.Children.Clear();
        _immagini.Clear();
        if (_t is not null) { _t = null; Trascina?.Invoke(null, null, false); }
        var usati = Usati();
        foreach (var m in _progetto.Materiali) _elenco.Children.Add(Riga(m, usati.Contains(m.Id)));
        _vuoto.IsVisible = _progetto.Materiali.Count == 0;
        _tutti.IsVisible = NonUsati().Count > 1;
        AggiornaImmagini();
    }

    public void AggiornaImmagini()
    {
        foreach (var m in _progetto.Materiali)
            if (_immagini.TryGetValue(m.Id, out var i) && i.Source is null && _miniature.Prendi(m, Math.Min(1, m.Durata / 2), _progetto.Fps) is { } mini)
                i.Source = Tinte.Immagine(mini);
    }

    private Border Riga(Materiale m, bool usato)
    {
        var manca = !File.Exists(m.Percorso);
        Control figura;
        if (m.Tipo == TipoMateriale.Audio) figura = new TextBlock { Text = "♪", FontSize = 20, Foreground = Tinte.Ambra, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        else figura = _immagini[m.Id] = new Image { Stretch = Stretch.Uniform };
        var sotto = manca ? "Non si trova più" : (m.Tipo == TipoMateriale.Immagine ? "immagine" : Foglio.Ora(m.Durata)) + (usato ? " · in uso" : "");

        var metti = new Button { Content = "+", Classes = { "piccolo" }, Focusable = false, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !manca };
        ToolTip.SetTip(metti, "Metti in fondo al montaggio");
        metti.Click += (_, _) => Metti(m);
        var testo = new StackPanel
        {
            Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = m.NomeFile, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tinte.Chiaro },
                new TextBlock { Text = sotto, Classes = { "piccolo" }, Foreground = manca ? Tinte.Errore : Tinte.Secondario },
            },
        };
        var dentro = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*,Auto"), Height = 46 };
        dentro.Children.AddRange([new Border { Background = Tinte.Nero, CornerRadius = new CornerRadius(3), ClipToBounds = true, Child = figura }, testo, metti]);
        Grid.SetColumn(testo, 1);
        Grid.SetColumn(metti, 2);

        var riga = new Border { Child = dentro, Padding = new Thickness(4), CornerRadius = new CornerRadius(3), Classes = { "materiale" }, Tag = m };
        ToolTip.SetTip(riga, m.Percorso);

        var mettiVoce = new MenuItem { Header = "Metti in fondo al montaggio", IsEnabled = !manca };
        mettiVoce.Click += (_, _) => Metti(m);
        var ritrova = new MenuItem { Header = "Indica dov'è il file…" };
        ritrova.Click += (_, _) => Ritrova?.Invoke(m);
        var mostra = new MenuItem { Header = "Mostra nella cartella", IsEnabled = !manca };
        mostra.Click += (_, _) => MostraFile?.Invoke(m);
        var togli = new MenuItem { Header = "Togli dai materiali (il file resta)", IsEnabled = !usato };
        togli.Click += (_, _) => Fatto?.Invoke(new TogliMateriale(m.Id));
        riga.ContextMenu = new ContextMenu { ItemsSource = new[] { mettiVoce, ritrova, mostra, togli } };

        riga.PointerPressed += (_, e) =>
        {
            if (manca || !e.GetCurrentPoint(riga).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) { _t = null; Metti(m); return; }
            _t = (m, e.GetPosition(this), false);
            e.Pointer.Capture(riga);
        };
        riga.PointerMoved += (_, e) =>
        {
            if (_t is not { } t) return;
            var qui = e.GetPosition(this);
            if (!t.Mosso && Math.Abs(qui.X - t.Da.X) + Math.Abs(qui.Y - t.Da.Y) < 6) return;
            _t = t with { Mosso = true };
            Trascina?.Invoke(m, e, false);
        };
        riga.PointerReleased += (_, e) =>
        {
            if (_t is not { } t) return;
            _t = null;
            e.Pointer.Capture(null);
            if (t.Mosso) Trascina?.Invoke(m, e, true);
        };
        riga.PointerCaptureLost += (_, _) =>
        {
            if (_t is not { Mosso: true }) { _t = null; return; }
            _t = null;
            Trascina?.Invoke(null, null, false);
        };
        return riga;
    }

    private void Metti(Materiale m) => Fatto?.Invoke(new MettiNelMontaggio([m.Id]));
}
