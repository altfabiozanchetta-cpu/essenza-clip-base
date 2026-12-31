using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>Incolli un testo lungo e ogni riga diventa una scritta già in fila. Dice prima cosa succederà.</summary>
internal sealed class DialogoRighe : Window
{
    private readonly Progetto _progetto;
    private readonly int _testina;
    private readonly TextBox _testo = new() { AcceptsReturn = true, Height = 260, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Incolla qui il testo: ogni riga diventa una scritta" };
    private readonly TextBlock _cosa = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 36, Foreground = Tinte.Ambra };
    private readonly ComboBox _stile = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly RadioButton _inizio = new() { Content = "Dall'inizio del video", GroupName = "da" }, _qui = new() { Content = "Da dove sta la riga d'ambra", GroupName = "da" };
    private readonly CheckBox _strofe = new() { Content = "Una scritta per ogni strofa, non per ogni riga" }, _traduzione = new() { Content = "È la traduzione delle righe che ci sono già" };
    private readonly Button _metti = new() { Content = "Metti nel video", Classes = { "accento" } };

    internal TextBox Testo => _testo;
    internal CheckBox Traduzione => _traduzione;
    internal string Cosa => _cosa.Text ?? "";
    internal Comando? Comando { get; private set; }

    internal DialogoRighe(Progetto p, int testina, string? testo)
    {
        (_progetto, _testina) = (p, testina);
        Title = "Tante righe insieme";
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://EssenzaClip/Risorse/icona.png")));
        (Width, SizeToContent, CanResize, ShowInTaskbar, WindowStartupLocation) = (560, SizeToContent.Height, false, false, WindowStartupLocation.CenterOwner);

        _stile.ItemsSource = StiliTesto.Disponibili(p).Select(s => s.Nome).ToList();
        _stile.SelectedItem = "Canzone";
        _inizio.IsChecked = testina == 0;
        _qui.IsChecked = testina != 0;
        _traduzione.IsVisible = MettiTraduzione.DaTradurre(p).Count > 0;

        var apri = new Button { Content = "Apri un file…" };
        ToolTip.SetTip(apri, "Testi .txt, canzoni con i tempi .lrc, sottotitoli .srt");
        apri.Click += async (_, _) => await Apri();
        var annulla = new Button { Content = "Annulla" };
        annulla.Click += (_, _) => Close(null);
        _metti.Click += (_, _) => Close(Comando);

        var stile = new Grid { ColumnDefinitions = new ColumnDefinitions("60,*") };
        stile.Children.AddRange([new TextBlock { Text = "Stile", VerticalAlignment = VerticalAlignment.Center }, _stile]);
        Grid.SetColumn(_stile, 1);
        var sotto = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(apri, Dock.Left);
        sotto.Children.AddRange([apri, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { annulla, _metti } }]);
        Content = new StackPanel
        {
            Margin = new Thickness(20, 16), Spacing = 10,
            Children =
            {
                new Border { Width = 24, Height = 2, Background = Tinte.Ambra, HorizontalAlignment = HorizontalAlignment.Left },
                new TextBlock { Text = "Tante righe insieme", FontSize = 18, FontWeight = FontWeight.Light, Foreground = Tinte.Chiaro },
                _testo, _traduzione, _strofe, stile,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children = { _inizio, _qui } },
                _cosa, sotto,
            },
        };

        _testo.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) Guarda(); };
        _stile.SelectionChanged += (_, _) => Guarda();
        foreach (var b in new ToggleButton[] { _inizio, _qui, _strofe, _traduzione }) b.IsCheckedChanged += (_, _) => Guarda();
        Opened += async (_, _) =>
        {
            _testo.Focus();
            // Se si è appena copiato un testo di più righe, di solito è quello.
            if (testo is null && await Copiato() is { } c && c.Trim().Contains('\n') && c.Length < 100_000 && string.IsNullOrEmpty(_testo.Text))
            {
                _testo.Text = c.Trim();
                _testo.SelectAll();
            }
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(null); };
        _testo.Text = testo ?? "";
        Guarda();
    }

    private async Task<string?> Copiato()
    {
        try { return Clipboard is { } c ? await c.TryGetTextAsync() : null; }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TimeoutException or InvalidOperationException) { return null; } // appunti occupati da un altro programma
    }

    private async Task Apri()
    {
        var tipo = new FilePickerFileType("Testi, canzoni a tempo, sottotitoli") { Patterns = ["*.txt", "*.lrc", "*.srt"] };
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Apri un testo", FileTypeFilter = [tipo] });
        if (scelti.Count == 0) return;
        try { _testo.Text = RigheTesto.LeggiFile(scelti[0].Path.LocalPath); }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { _cosa.Text = e.Message; }
    }

    /// <summary>Prova da parte e racconta il risultato: così non ci sono sorprese.</summary>
    private void Guarda()
    {
        Comando = null;
        try
        {
            var righe = RigheTesto.Leggi(_testo.Text ?? "", _strofe.IsChecked == true);
            var traduce = _traduzione is { IsVisible: true, IsChecked: true };
            var conTempi = righe.Count > 0 && righe.All(r => r.Da is not null);
            _stile.IsEnabled = !traduce;
            _inizio.IsEnabled = _qui.IsEnabled = !traduce && !conTempi;
            _strofe.IsEnabled = !conTempi;
            _cosa.Text = "";
            if (righe.Count > 0)
            {
                Comando c = traduce && !conTempi ? new MettiTraduzione([.. righe.Select(r => r.Testo)])
                    : new MettiTesti(righe, conTempi ? MettiTesti.InizioCanzone(_progetto) : _qui.IsChecked == true ? _testina : 0, null,
                        traduce ? StiliTesto.Traduzione : _stile.SelectedItem as string ?? "Canzone");
                var nuovi = c.Applica(_progetto).Testi.Skip(_progetto.Testi.Count).ToList();
                _cosa.Text = (nuovi.Count == 1 ? "1 scritta" : $"{nuovi.Count} scritte") + (conTempi ? ", con i tempi del testo."
                    : traduce ? ", ognuna insieme alla sua riga originale."
                    : $", in fila da {Ora(nuovi[0].Da)} a {Ora(nuovi[^1].A)}. Poi le puoi mettere a tempo con la musica.");
                Comando = c;
            }
        }
        catch (ErroreMontaggio e) { _cosa.Text = e.Message; }
        _metti.IsEnabled = Comando is not null;

        string Ora(int f) => Foglio.Ora(_progetto.Secondi(f));
    }

    public static Task<Comando?> Chiedi(Window padre, Progetto p, int testina, string? testo) => new DialogoRighe(p, testina, testo).ShowDialog<Comando?>(padre);
}
