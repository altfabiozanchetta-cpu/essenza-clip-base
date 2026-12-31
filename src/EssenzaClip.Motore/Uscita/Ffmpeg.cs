using System.Diagnostics;
using System.Globalization;
using System.Text;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// ffmpeg.exe come programma separato, che riceve le immagini BGRA una dopo l'altra e le scrive in un video.
/// Se si blocca o sbaglia, Essenza Clip resta in piedi.
/// </summary>
public sealed unsafe class Ffmpeg : IDisposable
{
    private readonly Process _processo;
    private readonly StringBuilder _errori = new();
    private readonly int _larghezza, _altezza;

    public Ffmpeg(string programma, int larghezza, int altezza, int fps, IEnumerable<string> altriIngressi, IEnumerable<string> uscita)
    {
        (_larghezza, _altezza) = (larghezza, altezza);
        var avvio = new ProcessStartInfo(Trova(programma))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true,
        };
        string[] ingresso =
        [
            "-hide_banner", "-loglevel", "error", "-nostats", "-n", // -n: mai sovrascrivere
            "-f", "rawvideo", "-pixel_format", "bgra", "-video_size", $"{larghezza}x{altezza}",
            "-framerate", fps.ToString(CultureInfo.InvariantCulture), "-i", "pipe:0",
        ];
        foreach (var a in ingresso.Concat(altriIngressi).Concat(uscita)) avvio.ArgumentList.Add(a);
        try { _processo = Process.Start(avvio)!; }
        catch (System.ComponentModel.Win32Exception) { throw new ErroreMontaggio("Non trovo ffmpeg: controlla «ProgrammaFfmpeg» nelle impostazioni."); }
        // Gli errori si leggono intanto: se il tubo si riempie, ffmpeg si ferma ad aspettare e noi pure.
        _processo.ErrorDataReceived += (_, e) => { if (e.Data is not null && _errori.Length < 8000) lock (_errori) _errori.AppendLine(e.Data); };
        _processo.BeginErrorReadLine();
    }

    /// <summary>Quello scelto nelle impostazioni; se non c'è, quello accanto a Essenza Clip; se no, quello nel PATH.</summary>
    public static string Trova(string? scelto)
    {
        if (!string.IsNullOrWhiteSpace(scelto)) return scelto;
        var accanto = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe");
        return File.Exists(accanto) ? accanto : "ffmpeg";
    }

    public void Scrivi(nint dati, int passo)
    {
        var tubo = _processo.StandardInput.BaseStream;
        try
        {
            if (passo == _larghezza * 4) tubo.Write(new ReadOnlySpan<byte>((void*)dati, passo * _altezza));
            else
                for (var r = 0; r < _altezza; r++) tubo.Write(new ReadOnlySpan<byte>((byte*)dati + (long)r * passo, _larghezza * 4));
        }
        catch (IOException) { Fine(); throw; }
    }

    /// <summary>Chiude il video e controlla che sia andato tutto bene.</summary>
    public void Fine()
    {
        try { _processo.StandardInput.Close(); } catch (IOException) { }
        _processo.WaitForExit();
        if (_processo.ExitCode == 0) return;
        string testo;
        lock (_errori) testo = _errori.ToString().Trim();
        throw new ErroreMontaggio($"ffmpeg si è fermato (codice {_processo.ExitCode}): {testo}");
    }

    public void Dispose()
    {
        if (!_processo.HasExited)
        {
            try { _processo.Kill(true); _processo.WaitForExit(5000); } catch (InvalidOperationException) { }
        }
        _processo.Dispose();
    }

    /// <summary>Lancia ffmpeg per un conto, senza immagini da mandare. Restituisce quello che scrive.</summary>
    public static string Chiedi(string programma, CancellationToken stop, params string[] argomenti)
    {
        var avvio = new ProcessStartInfo(Trova(programma), ["-hide_banner", "-nostats", "-nostdin", .. argomenti])
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(avvio)!;
        using var ferma = stop.Register(() => { try { p.Kill(true); } catch (InvalidOperationException) { } });
        var testo = p.StandardError.ReadToEnd();
        p.WaitForExit();
        stop.ThrowIfCancellationRequested();
        return p.ExitCode == 0 ? testo : throw new ErroreMontaggio($"ffmpeg si è fermato (codice {p.ExitCode}): {testo.Trim()}");
    }

    /// <summary>Da BGRA a yuv420p con i colori giusti (BT.709), scritti anche nel file: altrimenti ogni lettore indovina.</summary>
    public static readonly string[] Colori =
    [
        "-vf", "scale=in_range=full:out_range=limited:out_color_matrix=bt709:flags=bicubic+accurate_rnd+full_chroma_int,format=yuv420p,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
        "-color_range", "tv", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
    ];
}
