using System.Diagnostics;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Motore;

public enum StatoEsportazione { InCorso, Finita, Annullata, Fallita }

/// <summary>Un'esportazione: si può guardare a che punto è mentre lavora.</summary>
public sealed class Esportazione
{
    private readonly Stopwatch _orologio = Stopwatch.StartNew();
    internal readonly CancellationTokenSource Ferma = new();
    internal Task Lavoro = Task.CompletedTask;
    internal Progetto Progetto { get; init; } = new();

    public string File { get; internal set; } = "";
    public double DurataVideo { get; internal init; }
    public double Frazione { get; internal set; }
    public StatoEsportazione Stato { get; internal set; } = StatoEsportazione.InCorso;
    public string Errore { get; internal set; } = "";
    public TimeSpan Tempo => _orologio.Elapsed;
    internal void Basta() => _orologio.Stop();
}

/// <summary>
/// Il banco di lavoro: il montaggio aperto, le copie leggere e l'esportazione.
/// Ce n'è uno solo, e lo usano insieme la finestra e Claude. Si può chiamare da qualsiasi thread.
/// </summary>
public sealed class Banco : IDisposable
{
    private readonly Lock _blocco = new();
    private readonly string _ffmpeg;
    private Montaggio _montaggio;

    public CopieLeggere Copie { get; }
    public Montaggio Montaggio { get { lock (_blocco) return _montaggio; } }
    public Esportazione? Esportazione { get; private set; }

    /// <summary>Il progetto è cambiato, oppure se n'è aperto un altro.</summary>
    public event Action<Progetto>? Cambiato;
    public event Action<Esportazione>? EsportazioneCambiata;
    public event Action<string>? Avviso;

    public Banco(CopieLeggere copie, string programmaFfmpeg = "")
    {
        (Copie, _ffmpeg) = (copie, programmaFfmpeg);
        _montaggio = new Montaggio();
        Collega(_montaggio);
    }

    private void Collega(Montaggio m)
    {
        m.Cambiato += p => Cambiato?.Invoke(p);
        m.ErroreSalvataggio += e => Avviso?.Invoke("Salvataggio automatico non riuscito: " + e);
    }

    /// <summary>Passa a un altro montaggio. Quello di prima viene salvato: nel suo file, o nella cartella di recupero.</summary>
    /// <returns>Dove è stato salvato quello di prima; null se era vuoto.</returns>
    public string? Usa(Montaggio nuovo)
    {
        Montaggio vecchio;
        lock (_blocco) (vecchio, _montaggio) = (_montaggio, nuovo);
        Collega(nuovo);
        vecchio.Dispose();
        Cambiato?.Invoke(nuovo.Progetto);
        return File.Exists(vecchio.Percorso) ? vecchio.Percorso : null;
    }

    public string? Apri(string file)
    {
        // Se è lo stesso file già aperto, prima si scrivono le ultime modifiche: altrimenti si leggerebbe quello vecchio.
        var adesso = Montaggio;
        if (Path.GetFullPath(file).Equals(adesso.Percorso, StringComparison.OrdinalIgnoreCase) && File.Exists(file)) adesso.Salva();
        return Usa(Montaggio.Apri(file));
    }

    // ───────────── Esportazione ─────────────

    /// <summary>La cartella dei video finiti, quando l'utente non ne indica una: accanto al progetto, o in Video\Essenza Clip.</summary>
    public string DestinazioneProposta(bool storyboard = false)
    {
        var m = Montaggio;
        var cartella = m.HaUnFile ? Path.GetDirectoryName(m.Percorso)!
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Essenza Clip");
        var nome = string.Concat(m.Progetto.Nome.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.');
        return Path.Combine(cartella, (nome == "" ? "Video" : nome) + (storyboard ? " - storyboard" : "") + ".mp4");
    }

    /// <summary>Parte e torna subito. Esporta il montaggio com'è adesso: le modifiche fatte dopo non entrano.</summary>
    public Esportazione Esporta(string? destinazione = null, Qualita qualita = Qualita.Buona, bool volumeYouTube = false, bool storyboard = false)
    {
        var p = storyboard ? Storyboard.Calcola(Montaggio.Progetto) : Montaggio.Progetto;
        destinazione ??= DestinazioneProposta(storyboard);
        if (!Path.IsPathFullyQualified(destinazione)) throw new ErroreMontaggio("Scrivi il percorso intero del file, con il disco.");
        Esportazione e;
        lock (_blocco)
        {
            if (Esportazione is { Stato: StatoEsportazione.InCorso }) throw new ErroreMontaggio("C'è già un'esportazione in corso: aspetta che finisca o annullala.");
            if (p.Video.Count == 0) throw new ErroreMontaggio("Non c'è nessuna clip da esportare.");
            Esportazione = e = new Esportazione { Progetto = p, File = destinazione, DurataVideo = p.Secondi(new LineaTempo(p).DurataVideo) };
            e.Lavoro = Task.Run(() => Lavora(e, p, destinazione, qualita, volumeYouTube));
        }
        EsportazioneCambiata?.Invoke(e);
        return e;
    }

    /// <summary>
    /// Il pacchetto per YouTube, in una cartella nuova accanto al progetto. Se il montaggio di adesso è già esportato si usa quel video,
    /// altrimenti l'esportazione parte qui dentro.
    /// </summary>
    public (string Cartella, string Video, bool InCorso) PreparaYouTube(PaccoYouTube dati, double secondoMiniatura, string? immagineMiniatura = null)
    {
        dati.Controlla();
        var p = Montaggio.Progetto;
        var durata = new LineaTempo(p).DurataVideo;
        if (durata == 0) throw new ErroreMontaggio("Il montaggio è vuoto.");
        var pronta = Esportazione is { } e && ReferenceEquals(e.Progetto, p) && (e.Stato == StatoEsportazione.InCorso || (e.Stato == StatoEsportazione.Finita && File.Exists(e.File))) ? e : null;
        if (pronta is null && Esportazione is { Stato: StatoEsportazione.InCorso }) throw new ErroreMontaggio("C'è un'esportazione in corso di una versione diversa: aspetta che finisca o annullala.");
        var miniatura = immagineMiniatura is null ? PaccoYouTube.Miniatura(p, Math.Clamp(p.Fotogrammi(secondoMiniatura), 0, durata - 1)) : PaccoYouTube.Miniatura(immagineMiniatura);

        var proposta = DestinazioneProposta();
        var nome = Path.GetFileNameWithoutExtension(proposta);
        var cartella = Path.Combine(Path.GetDirectoryName(proposta)!, nome + " - YouTube");
        for (var n = 2; Directory.Exists(cartella); n++) cartella = Path.Combine(Path.GetDirectoryName(proposta)!, $"{nome} - YouTube ({n})");
        Directory.CreateDirectory(cartella);
        pronta ??= Esporta(Path.Combine(cartella, nome + ".mp4"));
        dati.Scrivi(cartella, pronta.File, miniatura);
        Registro.Scrivi("Clip", $"Pacchetto per YouTube in {cartella}");
        return (cartella, pronta.File, pronta.Stato == StatoEsportazione.InCorso);
    }

    private async Task Lavora(Esportazione e, Progetto p, string destinazione, Qualita qualita, bool volumeYouTube)
    {
        try
        {
            var avanza = new Avanza(x =>
            {
                var prima = (int)(e.Frazione * 100);
                e.Frazione = x;
                if ((int)(x * 100) != prima) EsportazioneCambiata?.Invoke(e);
            });
            e.File = await Esportatore.Esporta(p, destinazione, Copie, _ffmpeg, qualita, avanza, e.Ferma.Token, volumeYouTube);
            e.Frazione = 1;
            e.Basta();
            e.Stato = StatoEsportazione.Finita;
            Registro.Scrivi("Clip", $"Esportato {e.File}");
        }
        catch (OperationCanceledException) { e.Basta(); e.Stato = StatoEsportazione.Annullata; }
        catch (Exception x) // qualunque errore deve arrivare a chi guarda lo stato, non perdersi nel sottofondo
        {
            e.Basta();
            e.Errore = x.Message;
            e.Stato = StatoEsportazione.Fallita;
        }
        EsportazioneCambiata?.Invoke(e);
    }

    /// <summary>Ferma l'esportazione in corso e aspetta che abbia tolto il file a metà. Falso se non ce n'era una.</summary>
    public async Task<bool> AnnullaEsportazione()
    {
        if (Esportazione is not { Stato: StatoEsportazione.InCorso } e) return false;
        e.Ferma.Cancel();
        await e.Lavoro;
        return true;
    }

    public void Dispose()
    {
        if (Esportazione is { Stato: StatoEsportazione.InCorso } e)
        {
            e.Ferma.Cancel();
            e.Lavoro.Wait(TimeSpan.FromSeconds(8));
        }
        Montaggio.Dispose();
    }

    private sealed class Avanza(Action<double> a) : IProgress<double> { public void Report(double v) => a(v); }
}
