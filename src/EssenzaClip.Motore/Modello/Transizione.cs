namespace EssenzaClip.Motore.Modello;

/// <summary>Come si passa da una clip alla successiva. Lo stacco netto non è qui: è un passaggio che dura zero.</summary>
public enum TipoTransizione { Dissolvenza, Nero, Lampo, Sfocatura, Tendina, Scivola, Luce }

/// <summary>Da che parte va il movimento.</summary>
public enum Verso { Destra, Sinistra, Alto, Basso }

public sealed record Transizione
{
    public TipoTransizione Tipo { get; init; }
    public Verso Verso { get; init; }
    /// <summary>#RRGGBB, per i tipi che ne hanno uno; vuoto = quello solito.</summary>
    public string? Colore { get; init; }
    /// <summary>1 = normale, da 0 a 2. Che cosa regola dipende dal tipo: sfocatura, morbidezza del bordo, scia, luce.</summary>
    public double Forza { get; init; } = 1;

    /// <summary>Il colore di partenza del tipo; nullo = il tipo non ha un colore.</summary>
    public static string? ColoreSolito(TipoTransizione t) => t switch
    {
        TipoTransizione.Nero => "#000000", TipoTransizione.Lampo => "#FFFFFF", TipoTransizione.Luce => "#FF8C3C", _ => null,
    };

    /// <summary>Quello che si vede davvero.</summary>
    public string? ColoreVero() => Colore ?? ColoreSolito(Tipo);

    public static bool HaForza(TipoTransizione t) => t is not (TipoTransizione.Dissolvenza or TipoTransizione.Nero);

    public static bool HaVerso(TipoTransizione t) => t is TipoTransizione.Tendina or TipoTransizione.Scivola or TipoTransizione.Luce;

    /// <summary>Quanto dura di solito, in secondi: ogni effetto ha il suo respiro.</summary>
    public static double Solita(TipoTransizione t) => t switch
    {
        TipoTransizione.Lampo => 0.5, TipoTransizione.Scivola => 0.7, TipoTransizione.Nero or TipoTransizione.Luce => 1.2, TipoTransizione.Tendina => 1, _ => 0.8,
    };

    public static string Nome(TipoTransizione t) => t switch
    {
        TipoTransizione.Nero => "Dal nero", TipoTransizione.Lampo => "Lampo", TipoTransizione.Sfocatura => "Sfocatura",
        TipoTransizione.Tendina => "Tendina", TipoTransizione.Scivola => "Scivola", TipoTransizione.Luce => "Luce", _ => "Dissolvenza",
    };

    /// <summary>Il nome di questo passaggio: con un colore chiaro, «dal nero» diventa «dal bianco».</summary>
    public string NomeSuo() => Tipo == TipoTransizione.Nero && Colore is { } c && Convert.ToInt32(c[1..3], 16) + Convert.ToInt32(c[3..5], 16) + Convert.ToInt32(c[5..7], 16) > 384 ? "Dal bianco" : Nome(Tipo);

    /// <summary>A parole, per Claude: «tendina verso destra».</summary>
    public override string ToString() => NomeSuo().ToLowerInvariant() + (!HaVerso(Tipo) ? "" : Verso switch
    {
        Verso.Destra => " verso destra", Verso.Sinistra => " verso sinistra", Verso.Alto => " verso l'alto", _ => " verso il basso",
    }) + (Colore is null ? "" : " " + Colore) + (Forza == 1 ? "" : $" forza {Forza:0.##}");
}
