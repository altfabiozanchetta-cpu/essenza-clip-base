using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>
/// Il montaggio aperto: il progetto di adesso, la storia per annulla e ripeti, il file e il salvataggio automatico.
/// Si può usare da più thread (finestra e Claude).
/// </summary>
public sealed class Montaggio : IDisposable
{
    private const int PassiMassimi = 500;

    private readonly Lock _blocco = new();
    private readonly LinkedList<(Progetto Prima, string Cosa)> _annulla = new();
    private readonly Stack<(Progetto Dopo, string Cosa)> _ripeti = new();
    private readonly Timer _salvataggio;
    private Progetto _progetto;
    private Progetto? _salvato;

    /// <summary>Il file .eclip. Finché l'utente non ne sceglie uno, si salva nella cartella di recupero.</summary>
    public string Percorso { get; private set; }
    public bool HaUnFile { get; private set; }

    /// <summary>Avvisa dopo ogni cambiamento, sul thread di chi l'ha fatto.</summary>
    public event Action<Progetto>? Cambiato;
    /// <summary>Il salvataggio automatico non è riuscito (disco pieno, file bloccato…).</summary>
    public event Action<string>? ErroreSalvataggio;

    public Montaggio(Progetto? progetto = null)
    {
        _progetto = progetto ?? new Progetto();
        Percorso = NomeLibero(Percorsi.Recupero, $"{DateTime.Now:yyyy-MM-dd HH.mm.ss.fff}");
        _salvataggio = new Timer(_ => SalvataggioAutomatico());
    }

    public Progetto Progetto { get { lock (_blocco) return _progetto; } }
    public bool DaSalvare { get { lock (_blocco) return !ReferenceEquals(_progetto, _salvato); } }
    public string? CosaAnnulla { get { lock (_blocco) return _annulla.Last?.Value.Cosa; } }
    public string? CosaRipeti { get { lock (_blocco) return _ripeti.TryPeek(out var r) ? r.Cosa : null; } }

    public Progetto Esegui(Comando comando, string chi = "Utente")
    {
        Progetto nuovo;
        lock (_blocco)
        {
            nuovo = comando.Applica(_progetto);
            _annulla.AddLast((_progetto, comando.Descrizione));
            if (_annulla.Count > PassiMassimi) _annulla.RemoveFirst();
            _ripeti.Clear();
            _progetto = nuovo;
        }
        DopoIlCambio(nuovo, chi, comando.Descrizione);
        return nuovo;
    }

    /// <summary>Restituisce cosa è stato annullato, o null se non c'era nulla.</summary>
    public string? Annulla(string chi = "Utente")
    {
        Progetto nuovo;
        string cosa;
        lock (_blocco)
        {
            if (_annulla.Last is null) return null;
            (nuovo, cosa) = _annulla.Last.Value;
            _annulla.RemoveLast();
            _ripeti.Push((_progetto, cosa));
            // Gli identificativi non si riusano nemmeno dopo un annulla: Claude potrebbe ricordare quelli vecchi.
            _progetto = nuovo = nuovo with { Contatore = Math.Max(nuovo.Contatore, _progetto.Contatore) };
        }
        DopoIlCambio(nuovo, chi, $"Annulla: {cosa}");
        return cosa;
    }

    /// <summary>Quante modifiche ci sono dopo quel punto; 0 se non c'è più nella storia.</summary>
    public int PassiDa(Progetto punto)
    {
        lock (_blocco)
        {
            var passi = 0;
            for (var n = _annulla.Last; n is not null; n = n.Previous)
            {
                passi++;
                if (ReferenceEquals(n.Value.Prima, punto)) return passi;
            }
            return 0;
        }
    }

    /// <summary>Annulla tutto quello che è successo dopo quel punto. Restituisce quante modifiche ha tolto.</summary>
    public int AnnullaFino(Progetto punto, string chi = "Utente")
    {
        var passi = PassiDa(punto);
        for (var i = 0; i < passi; i++) Annulla(chi);
        return passi;
    }

    public string? Ripeti(string chi = "Utente")
    {
        Progetto nuovo;
        string cosa;
        lock (_blocco)
        {
            if (!_ripeti.TryPop(out var r)) return null;
            (nuovo, cosa) = r;
            _annulla.AddLast((_progetto, cosa));
            _progetto = nuovo;
        }
        DopoIlCambio(nuovo, chi, $"Ripeti: {cosa}");
        return cosa;
    }

    private void DopoIlCambio(Progetto nuovo, string chi, string cosa)
    {
        Registro.Scrivi(chi, cosa);
        _salvataggio.Change(2000, Timeout.Infinite);
        Cambiato?.Invoke(nuovo);
    }

    private void SalvataggioAutomatico()
    {
        try { Salva(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErroreSalvataggio?.Invoke(e.Message); }
    }

    /// <summary>Salva nel file di adesso.</summary>
    public void Salva()
    {
        lock (_blocco)
        {
            if (ReferenceEquals(_progetto, _salvato)) return;
            FileProgetto.Scrivi(Percorso, _progetto);
            _salvato = _progetto;
        }
    }

    /// <summary>Salva in un file nuovo, scelto dall'utente. Non sovrascrive mai un altro file.</summary>
    public void SalvaCome(string percorso, string chi = "Utente")
    {
        percorso = Path.GetFullPath(Path.ChangeExtension(percorso, FileProgetto.Estensione));
        lock (_blocco)
        {
            if (File.Exists(percorso) && !percorso.Equals(Percorso, StringComparison.OrdinalIgnoreCase))
                throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» esiste già: scegli un altro nome.");
            FileProgetto.Scrivi(percorso, _progetto);
            Percorso = percorso;
            HaUnFile = true;
            _salvato = _progetto;
        }
        Registro.Scrivi(chi, $"Salva il progetto in {percorso}");
    }

    public static Montaggio Apri(string percorso)
    {
        var p = FileProgetto.Leggi(percorso);
        percorso = Path.GetFullPath(percorso);
        // Uno di quelli recuperati non ha ancora un nome scelto dall'utente.
        var recuperato = Path.GetDirectoryName(percorso)!.Equals(Path.GetFullPath(Percorsi.Recupero), StringComparison.OrdinalIgnoreCase);
        var m = new Montaggio(p) { Percorso = percorso, HaUnFile = !recuperato };
        m._salvato = p;
        return m;
    }

    /// <summary>I montaggi che l'utente non ha ancora salvato con un nome, dal più recente. Quelli vuoti non contano.</summary>
    public static IReadOnlyList<(string File, string Nome, DateTime Quando)> SenzaNome(int quanti)
    {
        var trovati = new List<(string, string, DateTime)>();
        if (!Directory.Exists(Percorsi.Recupero)) return trovati;
        foreach (var f in new DirectoryInfo(Percorsi.Recupero).GetFiles("*" + FileProgetto.Estensione).OrderByDescending(f => f.LastWriteTime).Take(50))
        {
            if (trovati.Count == quanti) break;
            try
            {
                var p = FileProgetto.Leggi(f.FullName);
                if (p.Materiali.Count > 0) trovati.Add((f.FullName, p.Nome, f.LastWriteTime));
            }
            catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { } // rovinato: il file resta lì
        }
        return trovati;
    }

    private static string NomeLibero(string cartella, string nome)
    {
        Directory.CreateDirectory(cartella);
        var percorso = Path.Combine(cartella, nome + FileProgetto.Estensione);
        for (var n = 2; File.Exists(percorso); n++) percorso = Path.Combine(cartella, $"{nome} ({n}){FileProgetto.Estensione}");
        return percorso;
    }

    public void Dispose()
    {
        // Prima si ferma il timer (aspettando quello in corso), poi l'ultimo salvataggio.
        using (var fermo = new ManualResetEvent(false))
            if (_salvataggio.Dispose(fermo)) fermo.WaitOne();
        bool vuoto;
        lock (_blocco) vuoto = !HaUnFile && _annulla.Count == 0;
        if (!vuoto) SalvataggioAutomatico();
    }
}
