using System.Diagnostics;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>
/// Video di prova creati sul momento, mai i video dell'utente. Ogni fotogramma porta scritto il suo numero
/// (16 quadrati bianchi o neri in mezzo), così una prova sa esattamente quale immagine sta guardando.
/// </summary>
public static class Campioni
{
    private static readonly Lock _blocco = new();
    private static string? _cartella;

    public static string Cartella
    {
        get
        {
            lock (_blocco)
            {
                if (_cartella is not null) return _cartella;
                foreach (var d in Directory.GetDirectories(Path.GetTempPath(), "essenza-clip-prove-*"))
                {
                    if (!int.TryParse(Path.GetFileName(d)["essenza-clip-prove-".Length..], out var pid)) continue;
                    try { Process.GetProcessById(pid); continue; } catch (ArgumentException) { }
                    try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                _cartella = Path.Combine(Path.GetTempPath(), "essenza-clip-prove-" + Environment.ProcessId);
                Directory.CreateDirectory(_cartella);
                Percorsi.Imposta(Path.Combine(_cartella, "dati"));
                // Due loghi inventati, già nell'elenco: nel programma vero l'elenco parte vuoto.
                CreaLoghi(Path.Combine(_cartella, "loghi di prova"));
                foreach (var l in new[] { "anello.png", "anello-doppio.png" }) Loghi.Miei.Aggiungi(Path.Combine(_cartella, "loghi di prova", l));
                return _cartella;
            }
        }
    }

    public static CopieLeggere Copie { get; } = new(Path.Combine(Cartella, "copie"), 50);

    public static string File(string nome) => Path.Combine(Cartella, nome);

    /// <summary>Per le foto da guardare e da tenere.</summary>
    public static string Foto(string nome)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !System.IO.File.Exists(Path.Combine(d.FullName, "EssenzaClip.slnx"))) d = d.Parent;
        var c = Path.Combine(d!.FullName, "build", "foto");
        Directory.CreateDirectory(c);
        return Path.Combine(c, nome);
    }

    // ───────────── Il numero scritto nelle immagini ─────────────

    private static SKRect Casella(int i, int larghezza, int altezza)
    {
        // Due righe di otto, in mezzo: resta visibile anche con un ritaglio quadrato o verticale.
        var lato = Math.Min(larghezza, altezza) / 12f;
        return SKRect.Create(larghezza / 2f + (i % 8 - 4) * lato, altezza / 2f + (i / 8 - 1) * lato, lato, lato);
    }

    public static void Scrivi(SKCanvas c, int larghezza, int altezza, int numero, SKColor fondo)
    {
        c.Clear(fondo);
        using var p = new SKPaint();
        for (var i = 0; i < 16; i++)
        {
            p.Color = (numero >> i & 1) == 1 ? SKColors.White : SKColors.Black;
            c.DrawRect(Casella(i, larghezza, altezza), p);
        }
    }

    public static int LeggiNumero(SKBitmap b)
    {
        var n = 0;
        for (var i = 0; i < 16; i++)
        {
            var r = Casella(i, b.Width, b.Height);
            if (b.GetPixel((int)r.MidX, (int)r.MidY).Green > 127) n |= 1 << i;
        }
        return n;
    }

    public static unsafe SKBitmap Copia(Quadro q)
    {
        var b = new SKBitmap(new SKImageInfo(q.Larghezza, q.Altezza, SKColorType.Bgra8888, SKAlphaType.Opaque));
        for (var r = 0; r < q.Altezza; r++)
            Buffer.MemoryCopy((byte*)q.Dati + (long)r * q.Passo, (byte*)b.GetPixels() + (long)r * b.RowBytes, b.RowBytes, q.Larghezza * 4);
        return b;
    }

    // ───────────── Creazione dei file ─────────────

    public static string Video(string nome, int larghezza, int altezza, int fps, int fotogrammi, SKColor? fondo = null, string[]? codec = null, string? audio = null)
    {
        var file = File(nome);
        lock (_blocco)
        {
            if (System.IO.File.Exists(file)) return file;
            using var f = new Ffmpeg("", larghezza, altezza, fps, audio is null ? [] : ["-i", audio],
                [.. Ffmpeg.Colori, .. codec ?? ["-c:v", "libx264", "-preset", "veryfast", "-crf", "14"], .. audio is null ? Array.Empty<string>() : ["-c:a", "aac", "-b:a", "192k"], file]);
            using var b = new SKBitmap(new SKImageInfo(larghezza, altezza, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var c = new SKCanvas(b);
            for (var n = 0; n < fotogrammi; n++)
            {
                Scrivi(c, larghezza, altezza, n, fondo ?? new SKColor(60, 90, 140));
                f.Scrivi(b.GetPixels(), b.RowBytes);
            }
            f.Fine();
        }
        return file;
    }

    public static void Esegui(params string[] argomenti)
    {
        var a = new ProcessStartInfo(Ffmpeg.Trova(null)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var x in (string[])["-hide_banner", "-loglevel", "error", "-y", .. argomenti]) a.ArgumentList.Add(x);
        using var p = Process.Start(a)!;
        var errori = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException(errori);
    }

    /// <summary>Un «bip» di 50 ms all'inizio di ogni secondo, a 1000 Hz.</summary>
    public static string Bip(string nome, int secondi, params string[] codec)
    {
        var file = File(nome);
        lock (_blocco)
            if (!System.IO.File.Exists(file))
                Esegui([.. (string[])["-f", "lavfi", "-i", $"aevalsrc='if(lt(mod(t,1),0.05),0.8*sin(2*PI*1000*t),0)':s=44100:d={secondi}", "-ac", "2"], .. codec, file]);
        return file;
    }

    public static string Nota(string nome, int secondi, int hertz = 440)
    {
        var file = File(nome);
        lock (_blocco)
            if (!System.IO.File.Exists(file)) Esegui("-f", "lavfi", "-i", $"sine=frequency={hertz}:sample_rate=44100:duration={secondi}", file);
        return file;
    }

    /// <summary>Un anello d'ambra su fondo trasparente. Accanto c'è «anello-doppio.png».</summary>
    public static string LogoDiProva => Path.Combine(Cartella, "loghi di prova", "anello.png");

    private static void CreaLoghi(string cartella)
    {
        Directory.CreateDirectory(cartella);
        foreach (var (nome, anelli) in new[] { ("anello.png", 1), ("anello-doppio.png", 2) })
        {
            using var b = new SKBitmap(new SKImageInfo(1000, 1000, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(b))
            {
                c.Clear(SKColors.Transparent);
                using var p = new SKPaint { Color = new SKColor(0xE0, 0xA8, 0x3A), Style = SKPaintStyle.Stroke, StrokeWidth = 40, IsAntialias = true };
                for (var i = 0; i < anelli; i++) c.DrawCircle(500, 500, 478 - i * 120, p);
            }
            using var dati = b.Encode(SKEncodedImageFormat.Png, 100);
            System.IO.File.WriteAllBytes(Path.Combine(cartella, nome), dati.ToArray());
        }
    }

    /// <summary>Un progetto con questi file già importati, nell'ordine (m1, m2…).</summary>
    public static Progetto Importa(Progetto p, params string[] file) => new ImportaMateriali([.. file.Select(InfoMedia.Leggi)]).Applica(p);

    public static Progetto Fai(this Progetto p, params Comando[] comandi) => comandi.Aggregate(p, (q, c) => c.Applica(q));

    public static SKBitmap Disegna(Progetto p, int fotogramma, int larghezza = 0, CopieLeggere? copie = null)
    {
        larghezza = larghezza == 0 ? p.Larghezza : larghezza;
        var altezza = (int)Math.Round((double)p.Altezza * larghezza / p.Larghezza);
        var b = new SKBitmap(new SKImageInfo(larghezza, altezza, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var s = new Sorgenti(copie);
        using var c = new SKCanvas(b);
        new Compositore(p, s).Disegna(c, larghezza, altezza, fotogramma);
        return b;
    }

    public static void Salva(SKBitmap b, string percorso)
    {
        using var d = b.Encode(SKEncodedImageFormat.Png, 100);
        using var f = System.IO.File.Create(percorso);
        d.SaveTo(f);
    }

    /// <summary>Quanto si somigliano due immagini, in decibel: sopra 35 a occhio sono uguali.</summary>
    public static unsafe double Somiglianza(SKBitmap a, SKBitmap b)
    {
        Assert.Equal((a.Width, a.Height), (b.Width, b.Height));
        double somma = 0;
        byte* x = (byte*)a.GetPixels(), y = (byte*)b.GetPixels();
        for (var r = 0; r < a.Height; r++)
            for (var c = 0; c < a.Width * 4; c++)
            {
                if (c % 4 == 3) continue;
                double d = x[r * a.RowBytes + c] - y[r * b.RowBytes + c];
                somma += d * d;
            }
        var media = somma / (a.Width * (double)a.Height * 3);
        return media == 0 ? 99 : 10 * Math.Log10(255 * 255 / media);
    }
}
