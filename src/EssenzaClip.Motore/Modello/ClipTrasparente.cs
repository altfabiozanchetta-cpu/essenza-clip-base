namespace EssenzaClip.Motore.Modello;

public enum FormaTrasparente { Ellisse, Rettangolo }

/// <summary>
/// Una clip che emerge, sfumata, sopra le scene: per esempio chi canta sopra la piazza.
/// È legata alla canzone, come i versi: spostare una scena non la muove, e il labiale resta a tempo.
/// </summary>
public sealed record ClipTrasparente
{
    public required string Id { get; init; }
    /// <summary>Vuoto = solo il segnaposto: si vede nello storyboard, mai nel video.</summary>
    public string? Materiale { get; init; }
    /// <summary>Da dove si comincia a leggere il materiale.</summary>
    public int Inizio { get; init; }
    public int Da { get; init; }
    public required int Durata { get; init; }

    public FormaTrasparente Forma { get; init; } = FormaTrasparente.Ellisse;
    /// <summary>Il centro della forma e le sue misure, in frazioni del quadro.</summary>
    public double X { get; init; } = 0.72;
    public double Y { get; init; } = 0.5;
    public double Larghezza { get; init; } = 0.5;
    public double Altezza { get; init; } = 1;

    public double Opacita { get; init; } = 0.5;
    /// <summary>Quanta parte della forma sfuma verso il bordo: 0 = bordo netto, 1 = sfuma dal centro.</summary>
    public double Bordo { get; init; } = 0.6;
    /// <summary>Quanto è sfocata tutta la figura, da 0 a 1.</summary>
    public double Morbidezza { get; init; } = 0.15;
    /// <summary>Il fondo nero della clip sparisce e resta la figura. Spento in partenza: sulle scene chiare il volto si perderebbe.</summary>
    public bool TogliNero { get; init; }
    /// <summary>Quale parte della clip si vede dentro la forma.</summary>
    public Inquadratura Inquadratura { get; init; } = new();
    public int Entrata { get; init; } = 30;
    public int Uscita { get; init; } = 30;
}

public static class Trasparenze
{
    /// <summary>Dove finisce davvero: se la clip è più corta del suo spazio la figura sparisce con lei, non resta ferma.</summary>
    public static int Fine(Progetto p, ClipTrasparente t) =>
        t.Da + (t.Materiale is { } id ? Math.Min(t.Durata, Math.Max(0, p.Materiale(id).Fotogrammi(p.Fps) - t.Inizio)) : t.Durata);

    /// <summary>Quanto si vede in quel fotogramma, da 0 a 1: comprende l'opacità, l'entrata e l'uscita.</summary>
    public static double Presenza(Progetto p, ClipTrasparente t, int fotogramma)
    {
        var fine = Fine(p, t);
        if (fotogramma < t.Da || fotogramma >= fine) return 0;
        static double Morbido(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
        return t.Opacita * Morbido((fotogramma - t.Da + 1.0) / (t.Entrata + 1)) * Morbido((fine - fotogramma) / (t.Uscita + 1.0));
    }

    /// <summary>Le cose da sapere prima di esportare, dette a parole.</summary>
    public static IEnumerable<string> Avvisi(Progetto p) => p.Trasparenze.Select(t => (t.Id, Cosa: Avviso(p, t))).Where(x => x.Cosa is not null).Select(x => $"{x.Id}: {x.Cosa}");

    public static string? Avviso(Progetto p, ClipTrasparente t) =>
        t.Materiale is null ? "in trasparenza c'è solo il segnaposto, nel video non si vede niente"
        : Fine(p, t) < t.Da + t.Durata ? $"la clip in trasparenza finisce {p.Secondi(t.Da + t.Durata - Fine(p, t)):0.#} secondi prima del suo spazio" : null;

    internal static ClipTrasparente Controlla(Progetto p, ClipTrasparente t)
    {
        if (t.Da < 0 || t.Inizio < 0 || t.Durata < 1 || t.Entrata < 0 || t.Uscita < 0) throw new ErroreMontaggio("Tempi della clip in trasparenza non validi.");
        if (t.X is not (>= 0 and <= 1) || t.Y is not (>= 0 and <= 1)) throw new ErroreMontaggio("Il centro della forma deve stare dentro il quadro (da 0 a 1).");
        if (t.Larghezza is not (>= 0.03 and <= 2) || t.Altezza is not (>= 0.03 and <= 2)) throw new ErroreMontaggio("Le misure della forma vanno da 0,03 a 2 (1 = tutto il quadro).");
        if (t.Opacita is not (>= 0 and <= 1) || t.Bordo is not (>= 0 and <= 1) || t.Morbidezza is not (>= 0 and <= 1)) throw new ErroreMontaggio("Opacità, bordo e morbidezza vanno da 0 a 1.");
        if (t.Inquadratura is not { Zoom: >= 1 and <= 8, CentroX: >= 0 and <= 1, CentroY: >= 0 and <= 1 }) throw new ErroreMontaggio("L'ingrandimento va da 1 a 8 e il centro da 0 a 1.");
        if (t.Materiale is { } id && p.Materiale(id) is var m)
        {
            if (m.Tipo == TipoMateriale.Audio) throw new ErroreMontaggio($"«{m.NomeFile}» è un audio: in trasparenza va un video o un'immagine.");
            if (t.Inizio >= m.Fotogrammi(p.Fps)) throw new ErroreMontaggio($"«{m.NomeFile}» dura {m.Durata:0.##} secondi: il punto scelto va oltre la fine.");
        }
        if (p.Trasparenze.Find(x => x.Id != t.Id && x.Da < t.Da + t.Durata && t.Da < x.Da + x.Durata) is { } altra)
            throw new ErroreMontaggio($"In quel momento c'è già {altra.Id} in trasparenza: se ne vede una sola per volta.");
        return t;
    }
}
