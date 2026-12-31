using System.Runtime.InteropServices;
using EssenzaClip.Motore.Modello;
using FFmpeg.AutoGen.Abstractions;
using FFmpeg.AutoGen.Bindings.DynamicallyLoaded;

namespace EssenzaClip.Motore.Media;

/// <summary>Carica le DLL di FFmpeg (cartella «ffmpeg» accanto al programma) e traduce i suoi errori.</summary>
public static unsafe class Libreria
{
    private static readonly Lock _blocco = new();
    private static bool _pronta;

    public static void Prepara()
    {
        lock (_blocco)
        {
            if (_pronta) return;
            var cartella = Path.Combine(AppContext.BaseDirectory, "ffmpeg");
            if (!File.Exists(Path.Combine(cartella, "avformat-62.dll")))
                throw new ErroreMontaggio($"Mancano le librerie FFmpeg 8.1 in {cartella}.");
            DynamicallyLoadedBindings.LibrariesPath = cartella;
            DynamicallyLoadedBindings.Initialize();
            ffmpeg.av_log_set_level(ffmpeg.AV_LOG_FATAL);
            _pronta = true;
        }
    }

    public static string Messaggio(int errore)
    {
        const int lungo = 256;
        var b = stackalloc byte[lungo];
        ffmpeg.av_strerror(errore, b, lungo);
        return Marshal.PtrToStringUTF8((nint)b) ?? errore.ToString();
    }

    /// <summary>Gli errori di FFmpeg sono numeri negativi.</summary>
    public static int Controlla(int esito, string cosa) =>
        esito >= 0 ? esito : throw new ErroreMontaggio($"{cosa}: {Messaggio(esito)}");

    internal static double Secondi(AVRational r) => r.den == 0 ? 0 : (double)r.num / r.den;

    /// <summary>L'istante zero del file: alcuni file cominciano da un tempo diverso da zero.</summary>
    internal static double Origine(AVFormatContext* f) =>
        f->start_time == ffmpeg.AV_NOPTS_VALUE ? 0 : f->start_time / (double)ffmpeg.AV_TIME_BASE;

    internal static AVFormatContext* Apri(string percorso)
    {
        Prepara();
        if (!File.Exists(percorso)) throw new ErroreMontaggio($"Il file «{percorso}» non c'è.");
        AVFormatContext* f = null;
        var nome = $"«{Path.GetFileName(percorso)}» non si può leggere";
        Controlla(ffmpeg.avformat_open_input(&f, percorso, null, null), nome);
        var esito = ffmpeg.avformat_find_stream_info(f, null);
        if (esito < 0) { ffmpeg.avformat_close_input(&f); Controlla(esito, nome); }
        return f;
    }

    internal static AVCodecContext* ApriDecodificatore(AVStream* flusso, string percorso)
    {
        var codec = ffmpeg.avcodec_find_decoder(flusso->codecpar->codec_id);
        if (codec == null) throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}»: tipo di file non supportato.");
        var c = ffmpeg.avcodec_alloc_context3(codec);
        try
        {
            Controlla(ffmpeg.avcodec_parameters_to_context(c, flusso->codecpar), "Decodificatore");
            c->pkt_timebase = flusso->time_base;
            c->thread_count = 0; // quanti ne servono
            Controlla(ffmpeg.avcodec_open2(c, codec, null), $"«{Path.GetFileName(percorso)}»");
            return c;
        }
        catch { ffmpeg.avcodec_free_context(&c); throw; }
    }
}
