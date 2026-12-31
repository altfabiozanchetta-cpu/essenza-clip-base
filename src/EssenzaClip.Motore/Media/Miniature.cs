using System.Collections.Concurrent;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Motore.Media;

/// <summary>Un'immagine piccola, BGRA.</summary>
public sealed class Miniatura(byte[] dati, int larghezza, int altezza)
{
    public byte[] Dati { get; } = dati;
    public int Larghezza { get; } = larghezza;
    public int Altezza { get; } = altezza;
    /// <summary>La stessa immagine nel formato della finestra: la prepara lei, una volta sola.</summary>
    public object? PerLaFinestra { get; set; }
    internal long Uso;
}

/// <summary>
/// Le immagini piccole per l'elenco dei materiali e per la linea del tempo, e la forma dell'audio.
/// Si chiede e si ha subito la risposta: se non è pronta si prepara in sottofondo e poi arriva l'avviso Pronta.
/// </summary>
public sealed class Miniature : IDisposable
{
    public const int Altezza = 72, LarghezzaMassima = 128;
    /// <summary>Quanti valori al secondo ha la forma dell'audio.</summary>
    public const int PuntiOnda = 50;
    private const int Massime = 1500, InCoda = 200;

    private readonly CopieLeggere _copie;
    private readonly Thread _lavoro;
    private readonly Lock _blocco = new();
    private readonly AutoResetEvent _sveglia = new(false);
    private readonly Dictionary<string, Miniatura?> _pronte = []; // null = chiesta, oppure non leggibile
    private readonly LinkedList<(string Chiave, Materiale M, double Secondi, int Fps)> _coda = new();
    private readonly ConcurrentDictionary<string, float[]?> _onde = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _ferma = new();
    private long _uso;

    /// <summary>È arrivato qualcosa di nuovo (da un altro thread).</summary>
    public event Action? Pronta;

    public Miniature(CopieLeggere copie)
    {
        _copie = copie;
        _lavoro = new Thread(Lavora) { IsBackground = true, Name = "Miniature", Priority = ThreadPriority.BelowNormal };
        _lavoro.Start();
    }

    /// <param name="passo">Ogni quanti secondi ha senso un'immagine diversa: così cambiando zoom si riusano le stesse.</param>
    public Miniatura? Prendi(Materiale m, double secondi, int fps, double passo = 1)
    {
        if (m.Tipo == TipoMateriale.Audio) return null;
        passo = Math.Pow(2, Math.Round(Math.Log2(Math.Clamp(passo, 0.25, 64))));
        secondi = m.Tipo == TipoMateriale.Immagine ? 0 : Math.Min(Math.Round(secondi / passo) * passo, Math.Max(0, m.Durata - 0.05));
        var chiave = FormattableString.Invariant($"{m.Percorso}|{secondi:0.###}");
        lock (_blocco)
        {
            if (_pronte.TryGetValue(chiave, out var pronta))
            {
                if (pronta is not null) pronta.Uso = ++_uso;
                return pronta;
            }
            _pronte[chiave] = null;
            _coda.AddFirst((chiave, m, secondi, fps)); // prima quello che si guarda adesso
            if (_coda.Count > InCoda)
            {
                _pronte.Remove(_coda.Last!.Value.Chiave); // non serve più: se torna in vista si richiede
                _coda.RemoveLast();
            }
        }
        _sveglia.Set();
        return null;
    }

    /// <summary>Il volume massimo (0–1) in ogni cinquantesimo di secondo. Null finché non è pronto.</summary>
    public float[]? Onda(Materiale m)
    {
        if (!m.HaAudio) return null;
        if (_onde.TryGetValue(m.Percorso, out var onda)) return onda;
        if (_onde.TryAdd(m.Percorso, null)) _ = Task.Run(() => PreparaOnda(m));
        return null;
    }

    private async Task PreparaOnda(Materiale m)
    {
        try
        {
            using var audio = new OndaAudio(await _copie.Audio(m, _ferma.Token));
            const int passo = OndaAudio.Frequenza / PuntiOnda;
            var punti = new float[(int)(audio.Campioni / passo)];
            var blocco = new float[passo * OndaAudio.Canali * PuntiOnda];
            for (var i = 0; i < punti.Length; i += PuntiOnda)
            {
                _ferma.Token.ThrowIfCancellationRequested();
                audio.Leggi((long)i * passo, blocco);
                for (var n = 0; n < PuntiOnda && i + n < punti.Length; n++)
                {
                    var massimo = 0f;
                    foreach (var v in blocco.AsSpan(n * passo * OndaAudio.Canali, passo * OndaAudio.Canali)) massimo = Math.Max(massimo, Math.Abs(v));
                    punti[i + n] = Math.Min(1, massimo);
                }
            }
            _onde[m.Percorso] = punti;
            Pronta?.Invoke();
        }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException or OperationCanceledException) { } // resta senza disegno
    }

    private void Lavora()
    {
        Sorgenti? sorgenti = null;
        try
        {
            while (!_ferma.IsCancellationRequested)
            {
                (string Chiave, Materiale M, double Secondi, int Fps) c;
                lock (_blocco)
                {
                    c = _coda.First?.Value ?? default;
                    if (c.Chiave is not null) _coda.RemoveFirst();
                }
                if (c.Chiave is null)
                {
                    // Dopo un po' di calma si lasciano i file: l'utente deve poterli spostare.
                    if (!_sveglia.WaitOne(sorgenti is null ? Timeout.Infinite : 3000)) { sorgenti?.Dispose(); sorgenti = null; }
                    continue;
                }
                try
                {
                    sorgenti ??= new Sorgenti(_copie);
                    var fatta = Crea(sorgenti, c.M, c.Secondi, c.Fps);
                    lock (_blocco)
                    {
                        fatta.Uso = ++_uso;
                        _pronte[c.Chiave] = fatta;
                        if (_pronte.Count > Massime)
                            foreach (var x in _pronte.Where(x => x.Value is not null).OrderBy(x => x.Value!.Uso).Take(Massime / 3).ToList()) _pronte.Remove(x.Key);
                    }
                    Pronta?.Invoke();
                }
                catch (Exception) { } // un file che non si legge resta senza immagine: l'errore lo dice già l'anteprima
            }
        }
        finally { sorgenti?.Dispose(); }
    }

    private static Miniatura Crea(Sorgenti sorgenti, Materiale m, double secondi, int fps)
    {
        var scala = Math.Min((double)Altezza / m.Altezza, (double)LarghezzaMassima / m.Larghezza);
        int l = Math.Max(2, (int)(m.Larghezza * scala)), a = Math.Max(2, (int)(m.Altezza * scala));
        var immagine = sorgenti.Clip(m.Percorso, m, secondi, fps, l, a, out var buttare);
        try
        {
            var info = new SKImageInfo(l, a, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var b = new SKBitmap(info);
            using (var tela = new SKCanvas(b))
            {
                tela.Clear(SKColors.Black);
                tela.DrawImage(immagine, SKRect.Create(l, a), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
            return new Miniatura(b.GetPixelSpan().ToArray(), l, a);
        }
        finally { if (buttare) immagine.Dispose(); }
    }

    public void Dispose()
    {
        _ferma.Cancel();
        _sveglia.Set();
        _lavoro.Join();
    }
}
