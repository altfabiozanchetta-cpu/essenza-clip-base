using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>Mette una clip in trasparenza, o solo il suo segnaposto. L'Id di «Clip» non conta: lo dà il progetto.</summary>
public sealed record MettiTrasparenza(ClipTrasparente Clip) : Comando
{
    public override string Descrizione => Clip.Materiale is null ? "Metti un segnaposto in trasparenza" : "Metti una clip in trasparenza";

    public override Progetto Applica(Progetto p)
    {
        (p, var id) = NuovoId(p, "f");
        return p with { Trasparenze = [.. p.Trasparenze.Add(Trasparenze.Controlla(p, Clip with { Id = id })).OrderBy(t => t.Da)] };
    }
}

public sealed record ModificaTrasparenza(ClipTrasparente Clip) : Comando
{
    public override string Descrizione => "Modifica la trasparenza";

    public override Progetto Applica(Progetto p)
    {
        var i = Indice(p, Clip.Id);
        return p with { Trasparenze = [.. p.Trasparenze.SetItem(i, Trasparenze.Controlla(p, Clip)).OrderBy(t => t.Da)] };
    }

    internal static int Indice(Progetto p, string id)
    {
        var i = p.Trasparenze.FindIndex(t => t.Id == id);
        return i >= 0 ? i : throw new ErroreMontaggio($"La clip in trasparenza «{id}» non c'è.");
    }
}

public sealed record TogliTrasparenza(string Id) : Comando
{
    public override string Descrizione => "Togli la trasparenza";
    public override Progetto Applica(Progetto p) => p with { Trasparenze = p.Trasparenze.RemoveAt(ModificaTrasparenza.Indice(p, Id)) };
}

/// <summary>Una nuova, con le regolazioni di partenza, nel primo posto libero da «Da» in poi. Senza materiale è un segnaposto.</summary>
/// <param name="Durata">Vuota = tutta la clip, oppure 5 secondi.</param>
public sealed record NuovaTrasparenza(int Da, int? Durata = null, string? Materiale = null) : Comando
{
    public override string Descrizione => Materiale is null ? "Metti un segnaposto in trasparenza" : "Metti una clip in trasparenza";

    public override Progetto Applica(Progetto p)
    {
        var m = Materiale is null ? null : p.Materiale(Materiale);
        var fine = Da + (long)(Durata ?? (m is { Tipo: TipoMateriale.Video } ? m.Fotogrammi(p.Fps) : p.Fotogrammi(AggiungiClip.SecondiImmagine)));
        var da = Da;
        foreach (var t in p.Trasparenze) if (da >= t.Da && da < t.Da + t.Durata) da = t.Da + t.Durata;
        fine = p.Trasparenze.Where(t => t.Da >= da).Select(t => (long)t.Da).Append(fine).Min();
        if (fine - da < Math.Max(1, p.Fotogrammi(0.2))) throw new ErroreMontaggio("Qui c'è già qualcosa in trasparenza: se ne vede una sola per volta.");
        return new MettiTrasparenza(Base(p) with { Materiale = Materiale, Da = da, Durata = (int)(fine - da) }).Applica(p);
    }

    /// <summary>Le regolazioni di partenza. In verticale una forma alta come il quadro sarebbe una striscia.</summary>
    public static ClipTrasparente Base(Progetto p)
    {
        var t = new ClipTrasparente { Id = "", Durata = 1 };
        return p.Altezza > p.Larghezza ? t with { X = 0.5, Larghezza = 0.9, Altezza = 0.6 } : t;
    }
}

/// <summary>La clip prende il posto del segnaposto, o di quella che c'era. Posto e regolazioni restano.</summary>
public sealed record RiempiTrasparenza(string Id, string Materiale) : Comando
{
    public override string Descrizione => "Metti la clip in trasparenza";
    public override Progetto Applica(Progetto p) => new ModificaTrasparenza(p.Trasparenze[ModificaTrasparenza.Indice(p, Id)] with { Materiale = Materiale, Inizio = 0 }).Applica(p);
}

/// <summary>File che arrivano da fuori: vanno tutti fra i materiali, e il primo che non è musica in trasparenza. Id vuoto = una nuova da «Da».</summary>
public sealed record ImportaInTrasparenza(IReadOnlyList<Materiale> File, string? Id, int Da = 0) : Comando
{
    public override string Descrizione => "Importa una clip in trasparenza";

    public override Progetto Applica(Progetto p)
    {
        var primo = File.FirstOrDefault(f => f.Tipo != TipoMateriale.Audio) ?? throw new ErroreMontaggio("In trasparenza va un video o un'immagine, non una musica.");
        p = new ImportaMateriali(File).Applica(p);
        var m = ImportaMateriali.Trova(p, primo.Percorso)!.Id;
        return Id is null ? new NuovaTrasparenza(Da, null, m).Applica(p) : new RiempiTrasparenza(Id, m).Applica(p);
    }
}
