using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore;

/// <summary>Un logo dell'elenco. «File» è la copia tenuta dal programma, non l'immagine di partenza.</summary>
public sealed record Logo(string Nome, string File);

/// <summary>
/// I loghi di chi usa il programma: copiati in una cartella sua, così restano anche se l'originale si sposta.
/// Togliere un logo lo toglie solo dall'elenco: il file resta, perché i montaggi già fatti lo usano.
/// </summary>
/// <param name="cartella">Dove stanno le copie e l'elenco.</param>
/// <param name="iniziali">I loghi che ci sono già la prima volta; se non c'è, l'elenco parte vuoto.</param>
public sealed class Loghi(string cartella, string? iniziali = null)
{
    private sealed record Voce(string Nome, string File);
    private sealed record Scritto(List<Voce> Loghi, string? Predefinito);

    private static Loghi? _miei;
    private readonly Lock _chiave = new();
    private string Indice => Path.Combine(cartella, "loghi.json");

    /// <summary>Quelli di chi usa il programma. L'elenco parte vuoto, a meno che accanto al programma ci sia una cartella «loghi».</summary>
    public static Loghi Miei
    {
        get
        {
            var qui = Path.Combine(Percorsi.Radice, "loghi");
            return _miei is { } m && m.Cartella == qui ? m : _miei = new Loghi(qui, Path.Combine(AppContext.BaseDirectory, "loghi"));
        }
    }

    private string Cartella => cartella;

    public IReadOnlyList<Logo> Elenco()
    {
        lock (_chiave) return [.. Leggi().Loghi.Select(Pronto)];
    }

    /// <summary>Quello che si usa quando non se ne indica uno. Null se l'elenco è vuoto.</summary>
    public Logo? Predefinito()
    {
        lock (_chiave)
        {
            var s = Leggi();
            return (s.Loghi.Find(v => Uguale(v.Nome, s.Predefinito)) ?? s.Loghi.FirstOrDefault()) is { } v ? Pronto(v) : null;
        }
    }

    public Logo? Trova(string nome)
    {
        lock (_chiave) return Leggi().Loghi.Find(v => Uguale(v.Nome, nome)) is { } v ? Pronto(v) : null;
    }

    /// <summary>Copia l'immagine nella cartella dei loghi e la mette nell'elenco. La stessa immagine non si ripete.</summary>
    public Logo Aggiungi(string percorso, string? nome = null)
    {
        var m = InfoMedia.Leggi(percorso);
        if (m.Tipo != TipoMateriale.Immagine) throw new ErroreMontaggio($"«{m.NomeFile}» non è un'immagine: per il logo serve un PNG o un'altra immagine.");
        lock (_chiave)
        {
            var s = Leggi();
            var v = Copia(s, m.Percorso, nome);
            Salva(s);
            return Pronto(v);
        }
    }

    public void Togli(string nome)
    {
        lock (_chiave)
        {
            var s = Leggi();
            var v = Cerca(s, nome);
            s.Loghi.Remove(v);
            Salva(s with { Predefinito = Uguale(v.Nome, s.Predefinito) ? null : s.Predefinito });
        }
    }

    public void ScegliPredefinito(string nome)
    {
        lock (_chiave)
        {
            var s = Leggi();
            Salva(s with { Predefinito = Cerca(s, nome).Nome });
        }
    }

    /// <summary>Vero se quel file è un logo: uno dell'elenco, o uno tolto.</summary>
    public bool Riconosce(string percorso)
    {
        return string.Equals(Path.GetDirectoryName(percorso), Path.GetFullPath(cartella), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Falso se lo sfondo è pieno: sul video si vedrebbe un rettangolo.</summary>
    public static bool HaTrasparenza(string percorso)
    {
        using var b = SKBitmap.Decode(percorso);
        return b is not null && b.AlphaType != SKAlphaType.Opaque && b.Pixels.Any(p => p.Alpha < 250);
    }

    private static bool Uguale(string a, string? b) => string.Equals(a, b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private Logo Pronto(Voce v) => new(v.Nome, Path.GetFullPath(Path.Combine(cartella, v.File)));

    private static Voce Cerca(Scritto s, string nome) => s.Loghi.Find(v => Uguale(v.Nome, nome))
        ?? throw new ErroreMontaggio($"Il logo «{nome}» non c'è nell'elenco.");

    private Voce Copia(Scritto s, string percorso, string? nome)
    {
        var dati = File.ReadAllBytes(percorso);
        bool Stessa(string f) => File.Exists(f) && new FileInfo(f).Length == dati.Length && File.ReadAllBytes(f).AsSpan().SequenceEqual(dati);
        if (s.Loghi.Find(v => Stessa(Path.Combine(cartella, v.File))) is { } gia) return gia;

        var pulito = string.IsNullOrWhiteSpace(nome) ? Path.GetFileNameWithoutExtension(percorso).Replace('-', ' ').Replace('_', ' ').Trim() : nome.Trim();
        var libero = pulito;
        for (var i = 2; s.Loghi.Exists(v => Uguale(v.Nome, libero)); i++) libero = $"{pulito} {i}";

        // Un file già in cartella non si riscrive mai: può servire a un montaggio.
        Directory.CreateDirectory(cartella);
        var (radice, estensione) = (Path.GetFileNameWithoutExtension(percorso), Path.GetExtension(percorso));
        var file = radice + estensione;
        for (var i = 2; File.Exists(Path.Combine(cartella, file)) && !Stessa(Path.Combine(cartella, file)); i++) file = $"{radice} {i}{estensione}";
        if (!File.Exists(Path.Combine(cartella, file))) File.WriteAllBytes(Path.Combine(cartella, file), dati);
        var nuova = new Voce(libero, file);
        s.Loghi.Add(nuova);
        return nuova;
    }

    private Scritto Leggi()
    {
        if (Json.Leggi<Scritto>(Indice) is { Loghi: not null } s) return s with { Loghi = [.. s.Loghi.Where(v => File.Exists(Path.Combine(cartella, v.File)))] };
        var primo = new Scritto([], null);
        if (File.Exists(Indice) || iniziali is null || !Directory.Exists(iniziali)) return primo; // elenco rovinato: non si scrive sopra da soli
        foreach (var f in InfoMedia.Cartella(iniziali, TipoMateriale.Immagine)) Copia(primo, f, null);
        if (primo.Loghi.Count == 0) return primo;
        // Il nome più corto per primo: è il predefinito.
        primo.Loghi.Sort((a, b) => a.Nome.Length.CompareTo(b.Nome.Length));
        primo = primo with { Predefinito = primo.Loghi[0].Nome };
        Salva(primo);
        return primo;
    }

    private void Salva(Scritto s)
    {
        Directory.CreateDirectory(cartella);
        Json.Scrivi(Indice, s);
    }
}
