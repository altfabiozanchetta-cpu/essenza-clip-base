namespace EssenzaClip.Motore.Modello;

/// <summary>Una clip messa al suo posto: da Da (compreso) a A (escluso), con la dissolvenza davvero usata.</summary>
public sealed record Tratto(ClipVideo Clip, int Da, int A, int Dissolvenza);

/// <summary>
/// La linea del tempo calcolata dal progetto: dove comincia e finisce ogni clip.
/// Durata = somma delle clip − somma delle dissolvenze, perché nella dissolvenza due clip si sovrappongono.
/// </summary>
public sealed class LineaTempo
{
    public IReadOnlyList<Tratto> Tratti { get; }
    public int DurataVideo { get; }
    /// <summary>Quella del video; se il video non c'è ancora, quella dell'audio e dei testi.</summary>
    public int Durata { get; }

    public LineaTempo(Progetto p)
    {
        Tratti = Calcola(p.Video);
        DurataVideo = Tratti.Count == 0 ? 0 : Tratti[^1].A;
        Durata = DurataVideo > 0 ? DurataVideo : p.Audio.Select(a => a.Da + a.Durata).Concat(p.Testi.Select(t => t.A)).DefaultIfEmpty(0).Max();
    }

    public static IReadOnlyList<Tratto> Calcola(IReadOnlyList<ClipVideo> clip)
    {
        var tratti = new List<Tratto>(clip.Count);
        var fine = 0;
        for (var i = 0; i < clip.Count; i++)
        {
            // Mai più di metà di ognuna delle due clip: così tre clip non si sovrappongono mai.
            var d = i == 0 ? 0 : Math.Min(clip[i].Dissolvenza, Math.Min(clip[i - 1].Durata, clip[i].Durata) / 2);
            var da = fine - d;
            fine = da + clip[i].Durata;
            tratti.Add(new Tratto(clip[i], da, fine, d));
        }
        return tratti;
    }

    /// <summary>Le clip visibili in un fotogramma: una, oppure due durante una dissolvenza (prima quella che esce).</summary>
    public IEnumerable<Tratto> Visibili(int fotogramma) => Tratti.Where(t => fotogramma >= t.Da && fotogramma < t.A);

    public Tratto Tratto(string id) =>
        Tratti.FirstOrDefault(t => t.Clip.Id == id) ?? throw new ErroreMontaggio($"La clip «{id}» non c'è nella traccia video.");

    /// <summary>Quanto c'è della clip che entra (0–1) durante la sua dissolvenza. Il primo fotogramma non è mai a zero.</summary>
    public static float Presenza(Tratto t, int fotogramma) =>
        fotogramma - t.Da >= t.Dissolvenza ? 1f : (fotogramma - t.Da + 1f) / (t.Dissolvenza + 1f);
}
