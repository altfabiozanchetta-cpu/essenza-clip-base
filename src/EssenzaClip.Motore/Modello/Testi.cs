using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace EssenzaClip.Motore.Modello;

public enum Peso { Leggero, Normale, Grassetto }
public enum Allinea { Sinistra, Centro, Destra }
/// <summary>Quale bordo del testo sta fermo in Y: un sottotitolo di due righe cresce verso l'alto.</summary>
public enum Ancora { Alto, Mezzo, Basso }
/// <summary>Cosa aiuta a leggere il testo sopra qualsiasi immagine.</summary>
public enum Sostegno { Niente, Ombra, Contorno, Fascia }
public enum Comparsa { Niente, Dissolvenza, Salita, RigaPerRiga, Macchina }

/// <summary>
/// Com'è fatto un testo. Le grandezze sono frazioni del lato corto del video, i posti frazioni del quadro:
/// cambiando formato il testo resta della stessa misura e va a capo da solo.
/// </summary>
public sealed record Aspetto
{
    public string Carattere { get; init; } = "Georgia";
    public Peso Peso { get; init; } = Peso.Normale;
    public bool Corsivo { get; init; }
    public double Grandezza { get; init; } = 0.07;
    /// <summary>#RRGGBB.</summary>
    public string Colore { get; init; } = "#F0EBE0";
    public Allinea Allinea { get; init; } = Allinea.Centro;
    public Ancora Ancora { get; init; } = Ancora.Mezzo;
    /// <summary>Il punto fermo: in X il bordo (o il mezzo) secondo Allinea, in Y secondo Ancora.</summary>
    public double X { get; init; } = 0.5;
    public double Y { get; init; } = 0.5;
    /// <summary>Oltre questa larghezza si va a capo.</summary>
    public double Larghezza { get; init; } = 0.86;
    public double Interlinea { get; init; } = 1.25;
    /// <summary>Spazio in più fra le lettere, in frazioni della grandezza.</summary>
    public double Spaziatura { get; init; }
    public Sostegno Sostegno { get; init; } = Sostegno.Ombra;
    public Comparsa Comparsa { get; init; } = Comparsa.Dissolvenza;
    /// <summary>In fotogrammi.</summary>
    public int Entrata { get; init; } = 15;
    public int Uscita { get; init; } = 15;

    /// <summary>
    /// Lo stile è cambiato da «vecchio» a «nuovo»: si prende il nuovo, ma quello che in questo testo era stato ritoccato a mano resta.
    /// </summary>
    public Aspetto Segui(Aspetto vecchio, Aspetto nuovo)
    {
        static T S<T>(T mio, T prima, T dopo) => EqualityComparer<T>.Default.Equals(mio, prima) ? dopo : mio;
        // Posto, allineamento e ancora vanno insieme: presi uno per volta sposterebbero il testo in un punto che nessuno ha scelto.
        var fermo = (Allinea, Ancora, X, Y) == (vecchio.Allinea, vecchio.Ancora, vecchio.X, vecchio.Y);
        return new Aspetto
        {
            Carattere = S(Carattere, vecchio.Carattere, nuovo.Carattere), Peso = S(Peso, vecchio.Peso, nuovo.Peso), Corsivo = S(Corsivo, vecchio.Corsivo, nuovo.Corsivo),
            Grandezza = S(Grandezza, vecchio.Grandezza, nuovo.Grandezza), Colore = S(Colore, vecchio.Colore, nuovo.Colore),
            Allinea = fermo ? nuovo.Allinea : Allinea, Ancora = fermo ? nuovo.Ancora : Ancora, X = fermo ? nuovo.X : X, Y = fermo ? nuovo.Y : Y,
            Larghezza = S(Larghezza, vecchio.Larghezza, nuovo.Larghezza), Interlinea = S(Interlinea, vecchio.Interlinea, nuovo.Interlinea),
            Spaziatura = S(Spaziatura, vecchio.Spaziatura, nuovo.Spaziatura), Sostegno = S(Sostegno, vecchio.Sostegno, nuovo.Sostegno),
            Comparsa = S(Comparsa, vecchio.Comparsa, nuovo.Comparsa), Entrata = S(Entrata, vecchio.Entrata, nuovo.Entrata), Uscita = S(Uscita, vecchio.Uscita, nuovo.Uscita),
        };
    }
}

public sealed record StileTesto(string Nome, Aspetto Aspetto);

/// <summary>Una scritta sopra il video.</summary>
public sealed record ClipTesto
{
    public required string Id { get; init; }
    public required string Testo { get; init; }
    public int Da { get; init; }
    public required int Durata { get; init; }
    /// <summary>Il nome dello stile da cui viene; l'aspetto può avere ritocchi solo suoi.</summary>
    public required string Stile { get; init; }
    public required Aspetto Aspetto { get; init; }

    [JsonIgnore] public int A => Da + Durata;
    /// <summary>Il testo su una riga sola, per elenchi e linea del tempo.</summary>
    [JsonIgnore] public string InBreve => string.Join(" ", Testo.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>Gli stili pronti e quelli salvati dall'utente, che valgono in tutti i progetti.</summary>
public static class StiliTesto
{
    public const string Traduzione = "Traduzione";

    public static readonly ImmutableList<StileTesto> Pronti =
    [
        new("Titolo", new Aspetto { Grandezza = 0.11, Comparsa = Comparsa.Salita, Entrata = 24, Uscita = 18, Interlinea = 1.15 }),
        new("Frase", new Aspetto { Grandezza = 0.065, Corsivo = true, Larghezza = 0.7, Interlinea = 1.45, Comparsa = Comparsa.RigaPerRiga, Entrata = 27, Uscita = 24 }),
        new("Canzone", new Aspetto { Carattere = "Segoe UI", Grandezza = 0.056, Ancora = Ancora.Basso, Y = 0.83, Entrata = 6, Uscita = 6 }),
        new("Sottotitoli", new Aspetto { Carattere = "Segoe UI", Grandezza = 0.046, Ancora = Ancora.Basso, Y = 0.83, Sostegno = Sostegno.Fascia, Entrata = 3, Uscita = 3 }),
        new(Traduzione, new Aspetto { Carattere = "Segoe UI", Corsivo = true, Grandezza = 0.038, Colore = "#E0C48A", Ancora = Ancora.Alto, Y = 0.852, Entrata = 6, Uscita = 6 }),
        new("Nome", new Aspetto { Carattere = "Segoe UI", Grandezza = 0.05, Allinea = Allinea.Sinistra, Ancora = Ancora.Basso, X = 0.06, Y = 0.88, Larghezza = 0.6, Comparsa = Comparsa.Salita }),
    ];

    private static readonly Lock Blocco = new();
    private static string FileStili => Path.Combine(Percorsi.Radice, "stili.json");

    /// <summary>Vincono quelli del progetto, poi quelli salvati, poi quelli pronti.</summary>
    public static IReadOnlyList<StileTesto> Disponibili(Progetto p)
    {
        var tutti = Pronti.ToList();
        foreach (var s in Salvati().Concat(p.Stili))
        {
            var i = tutti.FindIndex(x => Uguali(x.Nome, s.Nome));
            if (i >= 0) tutti[i] = s; else tutti.Add(s);
        }
        return tutti;
    }

    public static StileTesto Trova(Progetto p, string nome)
    {
        var tutti = Disponibili(p);
        return tutti.FirstOrDefault(s => Uguali(s.Nome, nome.Trim()))
            ?? throw new ErroreMontaggio($"Lo stile «{nome}» non c'è. Ci sono: {string.Join(", ", tutti.Select(x => x.Nome))}.");
    }

    public static bool Uguali(string a, string b) => a.Equals(b, StringComparison.CurrentCultureIgnoreCase);

    public static IReadOnlyList<StileTesto> Salvati()
    {
        lock (Blocco) return Json.Leggi<List<StileTesto>>(FileStili)?.Where(s => s is { Nome.Length: > 0, Aspetto: not null }).ToList() ?? [];
    }

    /// <summary>Lo stile si ritrova anche negli altri progetti.</summary>
    public static void Salva(StileTesto stile) => Scrivi(stile.Nome, stile);

    /// <summary>Toglie uno stile salvato; se aveva cambiato uno di quelli pronti, torna com'era. Vero se c'era.</summary>
    public static bool Dimentica(string nome) => Scrivi(nome, null);

    private static bool Scrivi(string nome, StileTesto? stile)
    {
        lock (Blocco)
        {
            var tutti = Salvati().ToList();
            var i = tutti.FindIndex(s => Uguali(s.Nome, nome));
            if (i < 0 && stile is null) return false;
            if (stile is null) tutti.RemoveAt(i); else if (i >= 0) tutti[i] = stile; else tutti.Add(stile);
            Directory.CreateDirectory(Percorsi.Radice);
            Json.Scrivi(FileStili, tutti);
            return i >= 0;
        }
    }
}

public enum TipoMovimento { Fermo, Avvicina, Allontana, VersoDestra, VersoSinistra, VersoAlto, VersoBasso, Libero }

/// <summary>Movimento lento di camera dentro una clip, dall'inizio alla fine. Quanto: 0,15 = 15% di ingrandimento o di spostamento.</summary>
public sealed record Movimento
{
    public TipoMovimento Tipo { get; init; }
    public double Quanto { get; init; } = 0.15;
    /// <summary>Solo per Libero: dove si arriva, partendo dall'inquadratura della clip.</summary>
    public Inquadratura? Arrivo { get; init; }

    /// <summary>Partenza e arrivo.</summary>
    public (Inquadratura Da, Inquadratura A) Estremi(Inquadratura q)
    {
        // Per scorrere serve un margine: si ingrandisce quanto basta.
        var largo = q with { Zoom = q.Zoom * (1 + Quanto) };
        var m = Quanto / 2;
        Inquadratura Verso(double dx, double dy) => largo with { CentroX = Math.Clamp(q.CentroX + dx, 0, 1), CentroY = Math.Clamp(q.CentroY + dy, 0, 1) };
        return Tipo switch
        {
            TipoMovimento.Avvicina => (q, largo),
            TipoMovimento.Allontana => (largo, q),
            TipoMovimento.VersoDestra => (Verso(-m, 0), Verso(m, 0)),
            TipoMovimento.VersoSinistra => (Verso(m, 0), Verso(-m, 0)),
            TipoMovimento.VersoAlto => (Verso(0, m), Verso(0, -m)),
            TipoMovimento.VersoBasso => (Verso(0, -m), Verso(0, m)),
            TipoMovimento.Libero => (q, Arrivo ?? q),
            _ => (q, q),
        };
    }

    /// <summary>L'inquadratura a un punto della clip (0 = inizio, 1 = fine), con partenza e arrivo morbidi.</summary>
    public Inquadratura Punto(Inquadratura q, double t)
    {
        if (Tipo == TipoMovimento.Fermo) return q;
        var (da, a) = Estremi(q);
        t = Math.Clamp(t, 0, 1);
        t = t * t * (3 - 2 * t);
        double M(double x, double y) => x + (y - x) * t;
        // Lo zoom cresce in proporzione: così la velocità si vede uguale dall'inizio alla fine.
        return q with { Zoom = da.Zoom * Math.Pow(a.Zoom / da.Zoom, t), CentroX = M(da.CentroX, a.CentroX), CentroY = M(da.CentroY, a.CentroY) };
    }
}
