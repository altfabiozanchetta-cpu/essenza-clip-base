using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

public enum Qualita
{
    /// <summary>libx264: file migliore, più lento.</summary>
    Buona,
    /// <summary>Il codificatore della scheda Intel: più veloce.</summary>
    Veloce,
}

/// <summary>Crea l'MP4 finale. Legge gli originali, non sovrascrive mai, e se si ferma a metà non lascia file rotti.</summary>
public static class Esportatore
{
    /// <returns>Il file creato (con un nome nuovo, se quello chiesto c'era già).</returns>
    public static async Task<string> Esporta(Progetto p, string destinazione, CopieLeggere copie, string programmaFfmpeg = "",
        Qualita qualita = Qualita.Buona, IProgress<double>? avanzamento = null, CancellationToken stop = default, bool volumeYouTube = false)
    {
        var durata = new LineaTempo(p).DurataVideo;
        if (durata == 0) throw new ErroreMontaggio("Non c'è nessuna clip da esportare.");
        var mancanti = FileProgetto.Mancanti(p);
        if (mancanti.Count > 0) throw new ErroreMontaggio($"Mancano dei file: {string.Join(", ", mancanti.Select(m => m.NomeFile))}.");

        destinazione = Path.GetFullPath(Path.ChangeExtension(destinazione, ".mp4"));
        Directory.CreateDirectory(Path.GetDirectoryName(destinazione)!);
        var codice = Guid.NewGuid().ToString("N")[..8];
        var parziale = Path.Combine(Path.GetDirectoryName(destinazione)!, $".{Path.GetFileNameWithoutExtension(destinazione)}.{codice}.parziale.mp4");
        var audio = Path.Combine(Path.GetTempPath(), $"essenza-clip-{codice}.wav");
        try
        {
            using (var mixer = await Mixer.Crea(p, copie, stop)) await Task.Run(() => ScriviWav(mixer, audio, stop), stop);
            var decibel = volumeYouTube ? await Task.Run(() => Guadagno(audio, programmaFfmpeg, stop), stop) : 0;
            await Task.Run(() => ScriviVideo(p, durata, audio, parziale, programmaFfmpeg, qualita, decibel, avanzamento, stop), stop);
            return MettiAlSuoPosto(parziale, destinazione);
        }
        finally
        {
            if (File.Exists(parziale)) File.Delete(parziale);
            if (File.Exists(audio)) File.Delete(audio);
        }
    }

    /// <summary>
    /// Di quanti decibel alzare o abbassare tutto per arrivare a −14 LUFS, il volume di YouTube.
    /// Un solo valore per tutto il brano: la dinamica della musica resta intatta. I picchi non passano mai −1 dB.
    /// </summary>
    internal static double Guadagno(string audio, string programma, CancellationToken stop)
    {
        var testo = Ffmpeg.Chiedi(programma, stop, "-i", audio, "-af", "loudnorm=print_format=json", "-f", "null", "-");
        double Valore(string nome) => Regex.Match(testo, $"\"{nome}\"\\s*:\\s*\"(-?[0-9.]+)\"") is { Success: true } m
            ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : double.NegativeInfinity;
        double volume = Valore("input_i"), picco = Valore("input_tp");
        if (volume < -60 || double.IsInfinity(picco)) return 0; // silenzio
        return Math.Min(-14 - volume, -1 - picco);
    }

    private static string MettiAlSuoPosto(string parziale, string destinazione)
    {
        var nome = Path.Combine(Path.GetDirectoryName(destinazione)!, Path.GetFileNameWithoutExtension(destinazione));
        for (var n = 1; ; n++)
        {
            var prova = n == 1 ? destinazione : $"{nome} ({n}).mp4";
            if (File.Exists(prova)) continue;
            try { File.Move(parziale, prova, overwrite: false); return prova; }
            catch (IOException) when (File.Exists(prova)) { }
        }
    }

    private static void ScriviVideo(Progetto p, int durata, string audio, string file, string programma, Qualita qualita, double decibel,
        IProgress<double>? avanzamento, CancellationToken stop)
    {
        string[] codec = qualita == Qualita.Buona
            ? ["-c:v", "libx264", "-preset", "veryfast", "-crf", "17"] // «fast» con i video veri del telefono è più lento della loro durata, e la differenza non si vede
            : ["-c:v", "h264_qsv", "-preset", "medium", "-global_quality", "20"];
        using var ffmpeg = new Ffmpeg(programma, p.Larghezza, p.Altezza, p.Fps, ["-i", audio],
        [
            "-map", "0:v", "-map", "1:a", .. Ffmpeg.Colori, .. codec, "-g", (p.Fps * 2).ToString(),
            .. decibel == 0 ? Array.Empty<string>() : ["-af", string.Create(CultureInfo.InvariantCulture, $"volume={decibel:0.00}dB")],
            "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", file,
        ]);

        // Uno compone e uno spedisce, con pochi quadri in mezzo (8 MB l'uno in Full HD), sempre gli stessi.
        const int quadri = 4;
        var info = new SKImageInfo(p.Larghezza, p.Altezza, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var liberi = new BlockingCollection<SKBitmap>();
        using var pronti = new BlockingCollection<SKBitmap>();
        var tutti = Enumerable.Range(0, quadri).Select(_ => new SKBitmap(info)).ToList();
        tutti.ForEach(liberi.Add);
        using var ferma = CancellationTokenSource.CreateLinkedTokenSource(stop);

        var compone = Task.Run(() =>
        {
            try
            {
                using var sorgenti = new Sorgenti();
                var compositore = new Compositore(p, sorgenti);
                for (var n = 0; n < durata; n++)
                {
                    var b = liberi.Take(ferma.Token);
                    using (var tela = new SKCanvas(b)) compositore.Disegna(tela, p.Larghezza, p.Altezza, n);
                    pronti.Add(b, ferma.Token);
                }
            }
            finally { pronti.CompleteAdding(); }
        });

        try
        {
            var fatti = 0;
            foreach (var b in pronti.GetConsumingEnumerable(ferma.Token))
            {
                ffmpeg.Scrivi(b.GetPixels(), b.RowBytes);
                liberi.Add(b);
                avanzamento?.Report((double)++fatti / durata);
            }
            compone.GetAwaiter().GetResult(); // se il compositore ha sbagliato, l'errore esce qui
            ffmpeg.Fine();
        }
        finally
        {
            ferma.Cancel();
            try { compone.Wait(); } catch (AggregateException) { }
            tutti.ForEach(b => b.Dispose());
        }
    }

    /// <summary>WAV a 32 bit con la virgola. Le misure nell'intestazione arrivano a 4 GB: circa tre ore.</summary>
    internal static void ScriviWav(Mixer mixer, string file, CancellationToken stop)
    {
        const int passo = OndaAudio.Frequenza;
        var dati = mixer.Campioni * OndaAudio.Canali * sizeof(float);
        if (dati > uint.MaxValue - 100) throw new ErroreMontaggio("Il montaggio è troppo lungo (oltre tre ore).");
        using var f = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 20);
        Span<byte> t = stackalloc byte[44];
        "RIFF"u8.CopyTo(t);
        BinaryPrimitives.WriteUInt32LittleEndian(t[4..], (uint)(36 + dati));
        "WAVEfmt "u8.CopyTo(t[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(t[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(t[20..], 3);
        BinaryPrimitives.WriteInt16LittleEndian(t[22..], OndaAudio.Canali);
        BinaryPrimitives.WriteInt32LittleEndian(t[24..], OndaAudio.Frequenza);
        BinaryPrimitives.WriteInt32LittleEndian(t[28..], OndaAudio.Frequenza * OndaAudio.Canali * sizeof(float));
        BinaryPrimitives.WriteInt16LittleEndian(t[32..], OndaAudio.Canali * sizeof(float));
        BinaryPrimitives.WriteInt16LittleEndian(t[34..], 32);
        "data"u8.CopyTo(t[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(t[40..], (uint)dati);
        f.Write(t);

        var blocco = new float[passo * OndaAudio.Canali];
        for (long n = 0; n < mixer.Campioni; n += passo)
        {
            stop.ThrowIfCancellationRequested();
            var pezzo = blocco.AsSpan(0, (int)Math.Min(passo, mixer.Campioni - n) * OndaAudio.Canali);
            mixer.Mescola(n, pezzo);
            f.Write(MemoryMarshal.AsBytes(pezzo));
        }
    }
}
