using System.Text.Json.Serialization;

namespace EssenzaClip.Motore.Modello;

/// <summary>
/// Come si percorre una clip: quanto in fretta, in che verso, e se cambia passo per strada.
/// Il conto «che punto del file si vede adesso» sta solo qui: lo usano compositore, linea del tempo e comandi.
/// «Inizio» è sempre il fotogramma del file da cui si parte. Al contrario, da lì si torna indietro.
/// </summary>
/// <param name="Velocita">La velocità media: 1 = normale. L'accelerazione non la cambia, quindi il pezzo di file consumato resta quello.</param>
/// <param name="Accelerazione">0 = costante; sopra lo zero parte piano e finisce veloce, sotto il contrario. A 0,6 si va da 0,4 a 1,6 volte la media.</param>
public sealed record Andatura(double Velocita = 1, bool AlContrario = false, double Accelerazione = 0)
{
    public const double Minima = 0.1, Massima = 10, AccelerazioneMassima = 0.9, AccelerazioneSolita = 0.65;

    /// <summary>Come è stata girata: solo così si può sentire il suo audio.</summary>
    [JsonIgnore] public bool Normale => Velocita == 1 && !AlContrario && Accelerazione == 0;
    [JsonIgnore] public int Verso => AlContrario ? -1 : 1;

    public int Consumo(int durata) => (int)Math.Ceiling(durata * Velocita - 1e-6);

    /// <summary>Quanti fotogrammi del file ci sono da lì in poi, nel verso in cui si va.</summary>
    public int Disponibili(int inizio, int file) => AlContrario ? inizio + 1 : file - inizio;

    public bool Basta(int inizio, int durata, int file) => Consumo(durata) <= Disponibili(inizio, file);

    /// <summary>Per quanti fotogrammi della linea del tempo la clip può muoversi, prima di finire il file.</summary>
    public int Mossi(int inizio, int file) => Math.Max(1, (int)(Disponibili(inizio, file) / Velocita + 1e-6));

    /// <summary>Quanti fotogrammi del file sono passati dopo «n» della linea del tempo.</summary>
    private double Strada(double n, double mossi)
    {
        var x = Math.Clamp(n / mossi, 0, 1);
        return mossi * Velocita * ((1 - Accelerazione) * x + Accelerazione * x * x);
    }

    private double InMoto(int inizio, int durata, int file) => Math.Min(durata, Disponibili(inizio, file) / Velocita);

    /// <summary>Il punto del file, in fotogrammi, che si vede «n» fotogrammi dopo l'inizio della clip.</summary>
    /// <remarks>Un fotogramma dura da un numero intero al successivo: all'indietro ci si entra dalla fine, poco prima del successivo.</remarks>
    public double NelFile(int inizio, int durata, int file, double n) =>
        Math.Clamp(inizio + (AlContrario ? Orlo : 0) + Verso * Fatti(inizio, durata, file, n), 0, Math.Max(0, file - 1 + Orlo));

    /// <summary>Il fotogramma da cui ripartire per continuare da lì.</summary>
    public int Riparti(int inizio, int durata, int file, double n) => Math.Clamp((int)Math.Round(inizio + Verso * Fatti(inizio, durata, file, n)), 0, file - 1);

    private double Fatti(int inizio, int durata, int file, double n) => Accelerazione == 0 ? n * Velocita : Strada(n, InMoto(inizio, durata, file));

    private const double Orlo = 0.85;

    /// <summary>Da dove partire per far vedere lo stesso pezzo di file nell'altro verso.</summary>
    public int Girato(int inizio, int durata, int file) =>
        inizio + Verso * (Math.Clamp(Consumo(durata), 1, Math.Max(1, Disponibili(inizio, file))) - 1);

    /// <summary>Le due metà di una clip divisa: insieme fanno la stessa strada, con lo stesso cambio di passo.</summary>
    public (Andatura Prima, Andatura Dopo) Dividi(int inizio, int durata, int file, int punto)
    {
        if (Accelerazione == 0) return (this, this);
        var q = punto / InMoto(inizio, durata, file);
        if (q >= 1) return (this, this with { Accelerazione = 0 });
        Andatura Con(double velocita, double accelerazione) => this with { Velocita = Math.Clamp(velocita, Minima, Massima), Accelerazione = Math.Clamp(accelerazione, -AccelerazioneMassima, AccelerazioneMassima) };
        double a = Accelerazione, prima = 1 - a + a * q, dopo = 1 + a * q;
        return (Con(Velocita * prima, a * q / prima), Con(Velocita * dopo, a * (1 - q) / dopo));
    }

    internal Andatura Controllata()
    {
        if (Velocita is not (>= Minima and <= Massima)) throw new ErroreMontaggio("La velocità va da 0,1 a 10.");
        if (Accelerazione is not (>= -AccelerazioneMassima and <= AccelerazioneMassima)) throw new ErroreMontaggio("L'accelerazione va da −0,9 a 0,9 (0 = costante).");
        return this;
    }

    /// <summary>A parole; vuoto se è normale.</summary>
    public override string ToString() => string.Join(", ", new[]
    {
        Velocita == 1 ? "" : $"velocità {Velocita:0.###}", AlContrario ? "al contrario" : "",
        Accelerazione > 0 ? "parte piano e finisce veloce" : Accelerazione < 0 ? "parte veloce e finisce piano" : "",
    }.Where(x => x != ""));
}
