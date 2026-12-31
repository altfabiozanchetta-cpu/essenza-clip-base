using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace EssenzaClip.Interfaccia;

public partial class App : Application
{
    /// <summary>I file da aprire passati sulla riga di comando (o da Esplora risorse).</summary>
    public static string[] FileIniziali { get; set; } = [];

    /// <summary>Vero nelle prove: niente server MCP, niente sessione.</summary>
    public static bool ModoProva { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new FinestraPrincipale(FileIniziali, ModoProva);
        base.OnFrameworkInitializationCompleted();
    }
}
