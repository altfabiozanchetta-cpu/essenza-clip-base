using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>I gesti del mouse sulla clip in trasparenza. Si ferma contro le vicine: se ne vede una sola per volta.</summary>
public static class RitoccoTrasparenza
{
    private static int Minimo(Progetto p) => Math.Max(1, p.Fotogrammi(0.2));

    private static ClipTrasparente Trova(Progetto p, string id) => p.Trasparenze[ModificaTrasparenza.Indice(p, id)];

    private static int FineCanzone(Progetto p) => Math.Max(new LineaTempo(p).Durata, Scene.Fine(p)) is > 0 and var f ? f : int.MaxValue / 4;

    /// <summary>Il posto libero intorno a lei, fra quella prima e quella dopo.</summary>
    private static (int Da, int A) Libero(Progetto p, ClipTrasparente t) =>
        (p.Trasparenze.Where(x => x.Id != t.Id && x.Da < t.Da).Select(x => x.Da + x.Durata).DefaultIfEmpty(0).Max(),
            p.Trasparenze.Where(x => x.Id != t.Id && x.Da > t.Da).Select(x => x.Da).DefaultIfEmpty(int.MaxValue / 4).Min());

    /// <summary>Tutta intera, più avanti o più indietro nella canzone.</summary>
    public static ModificaTrasparenza Sposta(Progetto p, string id, int sposta)
    {
        var t = Trova(p, id);
        var (da, a) = Libero(p, t);
        var ultimo = Math.Max(t.Da, Math.Min(a - t.Durata, FineCanzone(p) - Minimo(p)));
        return new(t with { Da = Math.Clamp(t.Da + sposta, da, Math.Max(da, ultimo)) });
    }

    /// <summary>Il bordo sinistro. La clip resta a tempo: si scopre o si copre un pezzo del file, le labbra non si spostano.</summary>
    public static ModificaTrasparenza Sinistra(Progetto p, string id, int sposta)
    {
        var t = Trova(p, id);
        var video = t.Materiale is { } m && p.Materiale(m).Tipo == TipoMateriale.Video;
        var minimo = Math.Max(Libero(p, t).Da - t.Da, video ? -t.Inizio : int.MinValue);
        // Non oltre la fine della clip, che può venire prima della fine dello spazio.
        var massimo = Math.Max(0, Trasparenze.Fine(p, t) - t.Da - Minimo(p));
        sposta = Math.Clamp(sposta, minimo, massimo);
        return new(t with { Da = t.Da + sposta, Durata = t.Durata - sposta, Inizio = video ? t.Inizio + sposta : t.Inizio });
    }

    /// <summary>Il bordo destro. Non va oltre la fine del file: lì non ci sarebbe più niente da vedere.</summary>
    public static ModificaTrasparenza Destra(Progetto p, string id, int sposta)
    {
        var t = Trova(p, id);
        var massimo = Libero(p, t).A - t.Da;
        if (t.Materiale is { } m) massimo = Math.Min(massimo, Math.Max(t.Durata, p.Materiale(m).Fotogrammi(p.Fps) - t.Inizio));
        return new(t with { Durata = Math.Clamp(t.Durata + sposta, Math.Min(t.Durata, Minimo(p)), massimo) });
    }

    /// <summary>La forma segue il mouse (in frazioni del quadro) e si attacca al centro quando ci passa vicino. Dà anche le guide da far vedere.</summary>
    public static (ClipTrasparente Clip, double? GuidaX, double? GuidaY) Muovi(ClipTrasparente t, double dx, double dy, double vicino)
    {
        double x = Math.Clamp(t.X + dx, 0, 1), y = Math.Clamp(t.Y + dy, 0, 1);
        double? gx = Math.Abs(x - 0.5) < vicino ? 0.5 : null, gy = Math.Abs(y - 0.5) < vicino ? 0.5 : null;
        return (t with { X = gx ?? x, Y = gy ?? y }, gx, gy);
    }

    /// <summary>Più larga o più alta, col centro fermo. Uguali = ingrandisce senza deformare.</summary>
    public static ClipTrasparente Ingrandisci(ClipTrasparente t, double largo, double alto)
    {
        const double min = 0.03, max = 2;
        if (largo == alto) largo = alto = Math.Clamp(largo, Math.Max(min / t.Larghezza, min / t.Altezza), Math.Min(max / t.Larghezza, max / t.Altezza));
        return t with { Larghezza = Math.Clamp(t.Larghezza * largo, min, max), Altezza = Math.Clamp(t.Altezza * alto, min, max) };
    }

    /// <summary>Quanto è larga rispetto all'altezza, come si vede: 1 = cerchio o quadrato.</summary>
    public static double Rapporto(Progetto p, ClipTrasparente t) => t.Larghezza * p.Larghezza / (t.Altezza * p.Altezza);

    /// <summary>Cambia le proporzioni e tiene, più o meno, la stessa grandezza.</summary>
    public static ClipTrasparente ConRapporto(Progetto p, ClipTrasparente t, double rapporto)
    {
        var k = Math.Sqrt(rapporto / Rapporto(p, t));
        double l = t.Larghezza * k, a = t.Altezza / k;
        var stringi = Math.Min(1, 2 / Math.Max(l, a));
        return t with { Larghezza = Math.Max(0.03, l * stringi), Altezza = Math.Max(0.03, a * stringi) };
    }
}
