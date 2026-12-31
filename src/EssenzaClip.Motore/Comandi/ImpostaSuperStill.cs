using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>Mette, cambia o toglie (vuoto) il super still di una clip del video o di una ripresa del copione.</summary>
public sealed record ImpostaSuperStill(string Id, SuperStill? Still) : ComandoCopione
{
    public override string Descrizione => Still is null ? "Togli il super still" : "Super still";

    public override Progetto Applica(Progetto p)
    {
        if (p.Video.Exists(c => c.Id == Id)) return Comando.Cambia(p, Id, c => c with { Still = Still });
        if (Scene.Riprese(p).FirstOrDefault(x => x.Id == Id) is not { } r) throw new ErroreMontaggio($"«{Id}» non è una clip del video né una ripresa.");
        if (r.Materiale is null) throw new ErroreMontaggio("Questa ripresa non ha ancora una clip.");
        Still?.Controllato(p.Materiale(r.Materiale), p.Fps);
        return Cambia(p, Id, x => x with { Still = Still });
    }
}
