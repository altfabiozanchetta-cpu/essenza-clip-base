using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Dove si può lasciare una clip da far vedere in trasparenza: al posto del segnaposto, o in un punto libero della sua riga.</summary>
/// <param name="Id">Quella che c'è già; vuoto = una nuova che comincia da «Da».</param>
internal sealed record PostoTrasparenza(string? Id, int Da)
{
    public Comando Metti(string materiale) => Id is null ? new NuovaTrasparenza(Da, null, materiale) : new RiempiTrasparenza(Id, materiale);
    public Comando Metti(IReadOnlyList<Materiale> file) => new ImportaInTrasparenza(file, Id, Da);
    public string Scritta(string file) => Id is null ? $"{file}: in trasparenza da qui" : $"{file}: in trasparenza, al suo posto";
}
