using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Motore.Media;

/// <summary>
/// Le copie leggere: video piccoli (960×540 al massimo) facili da scorrere, e l'audio già decodificato.
/// Servono all'anteprima. L'esportazione legge sempre i video originali (l'audio decodificato è identico all'originale).
/// Si possono sempre rifare: la cartella ha un limite di spazio e si tolgono quelle usate da più tempo.
/// </summary>
public sealed class CopieLeggere(string cartella, int limiteGB, string programmaFfmpeg = "")
{
    private const string EstensioneVideo = ".leggera.mp4";
    private const string EstensioneAudio = ".audio.f32";
    public const int LatoLungo = 960, LatoCorto = 540;

    private readonly ConcurrentDictionary<string, Lazy<Task<string>>> _lavori = new();
    private readonly SemaphoreSlim _unoAllaVolta = new(1);

    public string Cartella { get; } = cartella;

    /// <summary>La copia del video se è già pronta, altrimenti null (intanto si usa l'originale).</summary>
    public string? VideoPronto(Materiale m, int fps)
    {
        var f = Nome(m.Percorso, $"v1-{fps}", EstensioneVideo);
        return File.Exists(f) ? f : null;
    }

    /// <summary>I video già piccoli non hanno bisogno di una copia… ma quelli con pochi fotogrammi chiave sì: si fa sempre, costa poco.</summary>
    public Task<string> Video(Materiale m, int fps, CancellationToken stop = default) =>
        Lavoro(Nome(m.Percorso, $"v1-{fps}", EstensioneVideo), f => CreaVideo(m, fps, f, stop), _unoAllaVolta, stop);

    public Task<string> Audio(Materiale m, CancellationToken stop = default) =>
        Lavoro(Nome(m.Percorso, "a1", EstensioneAudio), f => OndaAudio.Estrai(m.Percorso, f, stop), null, stop);

    private async Task<string> Lavoro(string finale, Action<string> crea, SemaphoreSlim? turno, CancellationToken stop)
    {
        var lavoro = _lavori.GetOrAdd(finale, _ => new Lazy<Task<string>>(() => Task.Run(async () =>
        {
            if (File.Exists(finale))
            {
                try { File.SetLastAccessTimeUtc(finale, DateTime.UtcNow); } catch (IOException) { }
                return finale;
            }
            if (turno is not null) await turno.WaitAsync(stop);
            try
            {
                Directory.CreateDirectory(Cartella);
                // Si lavora su un nome provvisorio: una copia a metà non sembra mai pronta.
                var parziale = Path.Combine(Cartella, $"{Guid.NewGuid():N}.parziale{Path.GetExtension(finale)}");
                try
                {
                    crea(parziale);
                    File.Move(parziale, finale, overwrite: true);
                }
                finally { if (File.Exists(parziale)) File.Delete(parziale); }
                Pulisci();
                return finale;
            }
            finally { turno?.Release(); }
        }, CancellationToken.None)));
        try { return await lavoro.Value; }
        catch { _lavori.TryRemove(finale, out _); throw; } // la prossima volta si riprova
    }

    /// <summary>Fatta con lo stesso lettore dell'esportazione: stessi colori, stessa rotazione, stessi istanti.</summary>
    private void CreaVideo(Materiale m, int fps, string destinazione, CancellationToken stop)
    {
        var verticale = m.Altezza > m.Larghezza;
        using var lettore = new LettoreVideo(m.Percorso, verticale ? LatoCorto : LatoLungo, verticale ? LatoLungo : LatoCorto);
        // H.264 vuole misure pari.
        var larghezza = lettore.LarghezzaUscita / 2 * 2;
        var altezza = lettore.AltezzaUscita / 2 * 2;
        using var uscita = new Ffmpeg(programmaFfmpeg, larghezza, altezza, fps, [],
            [.. Ffmpeg.Colori, "-c:v", "libx264", "-preset", "ultrafast", "-crf", "18", "-g", "10", "-bf", "0", destinazione]);
        var totale = Math.Max(1, m.Fotogrammi(fps));
        for (var n = 0; n < totale; n++)
        {
            stop.ThrowIfCancellationRequested();
            var q = lettore.Leggi((double)n / fps);
            uscita.Scrivi(q.Dati, q.Passo);
        }
        uscita.Fine();
    }

    /// <summary>Il nome cambia se il file cambia: una copia vecchia non si usa mai per sbaglio.</summary>
    private string Nome(string percorso, string tipo, string estensione)
    {
        var f = new FileInfo(percorso);
        if (!f.Exists) throw new ErroreMontaggio($"Il file «{percorso}» non c'è.");
        var chiave = $"{f.FullName.ToLowerInvariant()}|{f.Length}|{f.LastWriteTimeUtc.Ticks}|{tipo}";
        return Path.Combine(Cartella, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(chiave)))[..24] + estensione);
    }

    /// <summary>Oltre il limite toglie le copie più vecchie, mai quelle usate in questa sessione. Tocca solo i file fatti da lei.</summary>
    internal void Pulisci()
    {
        var copie = new DirectoryInfo(Cartella).GetFiles()
            .Where(f => f.Name.EndsWith(EstensioneVideo) || f.Name.EndsWith(EstensioneAudio))
            .OrderBy(f => f.LastAccessTimeUtc).ToList();
        var spazio = copie.Sum(f => f.Length);
        foreach (var f in copie)
        {
            if (spazio <= (long)limiteGB << 30) return;
            if (_lavori.ContainsKey(f.FullName)) continue;
            try { spazio -= f.Length; f.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
