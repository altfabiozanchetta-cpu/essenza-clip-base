using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Dove si può lasciare un'immagine o una clip del copione: su una ripresa, su un'alternativa, o in un posto ancora vuoto.</summary>
/// <param name="Ripresa">Se c'è già, il file prende il posto del suo.</param>
/// <param name="Nome">Come si dice a parole: «della 8b», «dell'alternativa 1».</param>
/// <param name="Di">Il posto vuoto è un'alternativa di questa ripresa.</param>
internal sealed record PostoRipresa(string Scena, string? Ripresa, string Nome = "", string? Di = null, int? Traccia = null)
{
    public Comando Metti(string materiale) =>
        Ripresa is not null ? new ModificaRipresa(Ripresa, materiale) : Di is not null ? new MettiAlternativa(Di, materiale, Traccia) : new MettiRipresa(Scena, materiale);

    public Comando Metti(IReadOnlyList<Materiale> file) => Ripresa is null && Di is not null ? new ImportaAlternative(Di, file, Traccia) : new MettiKeyFrame(Scena, file, Ripresa);

    public string Scritta(string file) => Ripresa is not null ? $"{file}: al posto {Nome}" : Di is not null ? $"{file}: un'altra versione {Nome}" : $"{file}: aggiungi";
}
