using System.Collections.Immutable;

namespace EssenzaClip.Motore.Modello;

/// <summary>Un punto della sagoma, in frazioni dell'immagine: 0 = sinistra/alto, 1 = destra/basso. Può stare un poco fuori.</summary>
public sealed record PuntoSagoma(double X, double Y);

/// <summary>
/// Una parte della clip resta sospesa in un istante, il resto si muove con la sua andatura.
/// La sagoma sta sull'immagine e non sul quadro: se la camera si muove, la segue.
/// </summary>
public sealed record SuperStill
{
    public const int PuntiMassimi = 200;
    public const double BordoMassimo = 0.1, BordoSolito = 0.012;

    /// <summary>Il fotogramma del file che resta fermo.</summary>
    public required int Istante { get; init; }
    /// <summary>I punti intorno alla figura, in ordine. Vuota = resta ferma tutta l'immagine: serve mentre la si disegna.</summary>
    public ImmutableList<PuntoSagoma> Sagoma { get; init; } = [];
    /// <summary>Falso: è ferma la figura dentro la sagoma. Vero: è fermo tutto il resto.</summary>
    public bool SfondoFermo { get; init; }
    /// <summary>Quanto è sfumato il bordo, in frazioni del lato corto dell'immagine.</summary>
    public double Bordo { get; init; } = BordoSolito;

    /// <summary>La linea morbida che passa per tutti i punti, a pezzi: da, due maniglie, a. La stessa per il disegno e per la finestra.</summary>
    public static IEnumerable<(PuntoSagoma Da, PuntoSagoma Prima, PuntoSagoma Dopo, PuntoSagoma A)> Curva(IReadOnlyList<PuntoSagoma> p)
    {
        for (var i = 0; i < p.Count; i++)
        {
            var (o, a, b, c) = (p[(i + p.Count - 1) % p.Count], p[i], p[(i + 1) % p.Count], p[(i + 2) % p.Count]);
            var lungo = Distanza(a, b) / 3;
            yield return (a, Verso(a, o, b, lungo), Verso(b, c, a, lungo), b);
        }

        // La maniglia segue la direzione fra i vicini, ma non è mai più lunga di un terzo del pezzo: così la linea non fa cappi.
        static PuntoSagoma Verso(PuntoSagoma da, PuntoSagoma dietro, PuntoSagoma avanti, double lungo)
        {
            double x = (avanti.X - dietro.X) / 6, y = (avanti.Y - dietro.Y) / 6, l = Math.Sqrt(x * x + y * y);
            var k = l > lungo ? lungo / l : 1;
            return new(da.X + x * k, da.Y + y * k);
        }
        static double Distanza(PuntoSagoma a, PuntoSagoma b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    /// <summary>Un punto sul bordo dell'immagine va portato fuori, se no lì la sfumatura mangerebbe la figura.</summary>
    public static PuntoSagoma AlBordo(double x, double y)
    {
        return new(Fuori(x), Fuori(y));
        static double Fuori(double v) => v <= 0.01 ? Math.Min(v, 0) - 0.15 : v >= 0.99 ? Math.Max(v, 1) + 0.15 : v;
    }

    internal SuperStill Controllato(Materiale m, int fps)
    {
        if (m.Tipo != TipoMateriale.Video) throw new ErroreMontaggio("Il super still serve a una clip video: un'immagine è già ferma.");
        if (Istante < 0 || Istante >= m.Fotogrammi(fps)) throw new ErroreMontaggio($"L'istante da fermare è fuori dalla clip, che dura {m.Durata:0.##} secondi.");
        if (Sagoma.Count is 1 or 2) throw new ErroreMontaggio("Per una sagoma servono almeno tre punti.");
        if (Sagoma.Count > PuntiMassimi) throw new ErroreMontaggio($"Troppi punti nella sagoma: al massimo {PuntiMassimi}.");
        if (Sagoma.Any(p => p.X is not (>= -1 and <= 2) || p.Y is not (>= -1 and <= 2))) throw new ErroreMontaggio("I punti della sagoma vanno da 0 a 1: 0 = sinistra o alto, 1 = destra o basso.");
        if (Bordo is not (>= 0 and <= BordoMassimo)) throw new ErroreMontaggio("Il bordo del super still va da 0 a 0,1.");
        return this;
    }
}
