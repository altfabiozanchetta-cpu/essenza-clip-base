using EssenzaClip.Motore.Modello;
using FFmpeg.AutoGen.Abstractions;
using SkiaSharp;

namespace EssenzaClip.Motore.Media;

/// <summary>Guarda un file e dice cos'è: video, immagine o audio, quanto dura e quanto è grande.</summary>
public static unsafe class InfoMedia
{
    public static readonly string[] Immagini = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];
    public static readonly string[] Video = [".mp4", ".mov", ".mkv", ".webm", ".avi", ".m4v"];
    public static readonly string[] Audio = [".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus"];

    /// <summary>Il materiale non ha ancora un Id: lo dà il progetto quando si importa.</summary>
    public static Materiale Leggi(string percorso)
    {
        percorso = Path.GetFullPath(percorso);
        if (!File.Exists(percorso)) throw new ErroreMontaggio($"Il file «{percorso}» non c'è.");
        return Immagini.Contains(Path.GetExtension(percorso).ToLowerInvariant()) ? LeggiImmagine(percorso) : LeggiVideoOAudio(percorso);
    }

    /// <summary>I file usabili di una cartella, in ordine di nome come in Esplora risorse (2 prima di 10).</summary>
    public static IReadOnlyList<string> Cartella(string cartella, params TipoMateriale[] tipi)
    {
        if (!Directory.Exists(cartella)) throw new ErroreMontaggio($"La cartella «{cartella}» non c'è.");
        var estensioni = new List<string>();
        if (tipi.Length == 0 || tipi.Contains(TipoMateriale.Video)) estensioni.AddRange(Video);
        if (tipi.Length == 0 || tipi.Contains(TipoMateriale.Immagine)) estensioni.AddRange(Immagini);
        if (tipi.Length == 0 || tipi.Contains(TipoMateriale.Audio)) estensioni.AddRange(Audio);
        return Directory.GetFiles(cartella)
            .Where(f => estensioni.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => Path.GetFileName(f), StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("it-IT"), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.NumericOrdering))
            .ToList();
    }

    private static Materiale LeggiImmagine(string percorso)
    {
        using var c = SKCodec.Create(percorso) ?? throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» non è un'immagine leggibile.");
        var girata = c.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        return new Materiale
        {
            Id = "", Tipo = TipoMateriale.Immagine, Percorso = percorso,
            Larghezza = girata ? c.Info.Height : c.Info.Width,
            Altezza = girata ? c.Info.Width : c.Info.Height,
        };
    }

    private static Materiale LeggiVideoOAudio(string percorso)
    {
        var f = Libreria.Apri(percorso);
        try
        {
            var video = ffmpeg.av_find_best_stream(f, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, null, 0);
            // La copertina dentro un mp3 sembra un video, ma non lo è.
            if (video >= 0 && (f->streams[video]->disposition & ffmpeg.AV_DISPOSITION_ATTACHED_PIC) != 0) video = -1;
            var audio = ffmpeg.av_find_best_stream(f, AVMediaType.AVMEDIA_TYPE_AUDIO, -1, -1, null, 0);
            if (video < 0 && audio < 0) throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» non ha né immagini né audio.");

            var totale = f->duration == ffmpeg.AV_NOPTS_VALUE ? 0 : f->duration / (double)ffmpeg.AV_TIME_BASE;
            if (video < 0)
                return new Materiale { Id = "", Tipo = TipoMateriale.Audio, Percorso = percorso, Durata = totale, HaAudio = true };

            // Conta la durata delle immagini: l'audio a volte è un poco più lungo.
            var s = f->streams[video];
            var durata = s->duration == ffmpeg.AV_NOPTS_VALUE ? totale : s->duration * Libreria.Secondi(s->time_base);
            if (totale > 0) durata = Math.Min(durata, totale);
            if (durata <= 0) throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}»: non si capisce quanto dura.");
            var (larghezza, altezza, _, _) = LettoreVideo.Misura(f, s);
            return new Materiale
            {
                Id = "", Tipo = TipoMateriale.Video, Percorso = percorso, Durata = durata,
                Larghezza = larghezza, Altezza = altezza, HaAudio = audio >= 0,
            };
        }
        finally { ffmpeg.avformat_close_input(&f); }
    }
}
