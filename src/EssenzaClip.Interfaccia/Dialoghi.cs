using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace EssenzaClip.Interfaccia;

/// <summary>Le piccole finestre di domanda, nello stile di Essenza: barretta d'ambra, titolo, testo, pulsanti.</summary>
internal static class Dialoghi
{
    private static Window Base(string titolo, double larghezza) => new()
    {
        Title = titolo,
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://EssenzaClip/Risorse/icona.png"))),
        Width = larghezza,
        SizeToContent = SizeToContent.Height,
        CanResize = false,
        ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
    };

    private static StackPanel Corpo(string titolo, params Control[] figli)
    {
        var p = new StackPanel { Margin = new Thickness(20, 16), Spacing = 10 };
        p.Children.Add(new Border { Width = 24, Height = 2, Background = Tinte.Ambra, HorizontalAlignment = HorizontalAlignment.Left });
        p.Children.Add(new TextBlock { Text = titolo, FontSize = 18, FontWeight = FontWeight.Light, Foreground = Tinte.Chiaro });
        p.Children.AddRange(figli);
        return p;
    }

    /// <summary>Una domanda con più risposte, una sotto l'altra. Restituisce il numero della risposta, −1 se lascia perdere.</summary>
    public static async Task<int> Domanda(Window padre, string titolo, string testo, params string[] risposte)
    {
        var w = Base(titolo, 460);
        var pulsanti = new StackPanel { Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
        for (var i = 0; i < risposte.Length; i++)
        {
            var n = i;
            var b = new Button { Content = risposte[i], Classes = { "accento" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            b.Click += (_, _) => w.Close(n);
            pulsanti.Children.Add(b);
        }
        var niente = new Button { Content = "Lascia com'è", HorizontalAlignment = HorizontalAlignment.Stretch };
        niente.Click += (_, _) => w.Close(-1);
        pulsanti.Children.Add(niente);
        w.Content = Corpo(titolo, new TextBlock { Text = testo, TextWrapping = TextWrapping.Wrap, Classes = { "secondario" } }, pulsanti);
        w.Opened += (_, _) => niente.Focus();
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(-1); };
        return await w.ShowDialog<int?>(padre) ?? -1;
    }

    /// <summary>Come dividere la canzone: il testo a strofe, "" per seguire le pause del canto, null se si lascia perdere.</summary>
    public static async Task<string?> Strofe(Window padre)
    {
        var w = Base("Proponi le scene", 520);
        var casella = new TextBox { AcceptsReturn = true, NewLine = "\n", Height = 260, FontSize = 14, TextWrapping = TextWrapping.Wrap, PlaceholderText = "Il testo della canzone, con una riga vuota fra una strofa e l'altra" };
        var strofe = new Button { Content = "Una scena per ogni strofa", Classes = { "accento" }, IsEnabled = false };
        var pause = new Button { Content = "Segui le pause del canto" };
        var annulla = new Button { Content = "Annulla" };
        casella.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) strofe.IsEnabled = !string.IsNullOrWhiteSpace(casella.Text); };
        strofe.Click += (_, _) => w.Close(casella.Text);
        pause.Click += (_, _) => w.Close("");
        annulla.Click += (_, _) => w.Close(null);
        w.Content = Corpo("Proponi le scene",
            new TextBlock { Text = "Se hai il testo diviso in strofe incollalo qui: i tagli vengono meglio. Altrimenti seguo le pause del canto. È solo una proposta, poi la cambi come vuoi.", TextWrapping = TextWrapping.Wrap, Classes = { "secondario" } },
            casella, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { annulla, pause, strofe } });
        w.Opened += (_, _) => casella.Focus();
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(null); };
        return await w.ShowDialog<string?>(padre);
    }

    /// <summary>Chiede una riga di testo. Null se annullato.</summary>
    public static async Task<string?> Chiedi(Window padre, string titolo, string iniziale, string pulsante)
    {
        var w = Base(titolo, 380);
        var casella = new TextBox { Text = iniziale };
        var ok = new Button { Content = pulsante, Classes = { "accento" }, IsDefault = true };
        var annulla = new Button { Content = "Annulla" };
        ok.Click += (_, _) => w.Close(casella.Text);
        annulla.Click += (_, _) => w.Close(null);
        w.Content = Corpo(titolo, casella, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { annulla, ok } });
        w.Opened += (_, _) => { casella.Focus(); casella.SelectAll(); };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(null); };
        return await w.ShowDialog<string?>(padre);
    }
}
