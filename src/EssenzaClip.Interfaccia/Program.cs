using System.Net.Http.Json;
using Avalonia;
using EssenzaClip.Motore;

namespace EssenzaClip.Interfaccia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--mcp")) return PonteStdio.Avvia();
        var file = args.Where(a => !a.StartsWith("--")).Select(Path.GetFullPath).ToArray();
        // Una sola finestra: se Essenza Clip è già aperto, gli passo il file e mi fermo.
        if (MandaAllaFinestraAperta(file)) return 0;
        App.FileIniziali = file;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    private static bool MandaAllaFinestraAperta(string[] file)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(600) };
            return http.PostAsJsonAsync($"http://127.0.0.1:{Impostazioni.Carica().PortaMcp}/apri", file).GetAwaiter().GetResult().IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return false; }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // OpenGL di Windows parte molto prima di ANGLE (circa 300 ms in meno).
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
            .LogToTrace();
}
