using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>
/// Velocità, verso e accelerazione di una clip del video o di una ripresa del copione. Vuoto = com'è.
/// La durata sulla linea del tempo resta uguale. Se il file non basta: con la musica la clip resta ferma in fondo, così il resto è a tempo;
/// senza musica si accorcia.
/// </summary>
public sealed record ImpostaAndatura(string Id, double? Velocita = null, bool? AlContrario = null, double? Accelerazione = null) : ComandoCopione
{
    public override string Descrizione => AlContrario is { } v ? v ? "Clip al contrario" : "Clip nel suo verso" : Accelerazione is not null ? "Cambia l'accelerazione di una clip" : "Cambia la velocità di una clip";

    public override Progetto Applica(Progetto p)
    {
        if (p.Video.Exists(c => c.Id == Id)) return Comando.Cambia(p, Id, c =>
        {
            var file = Fotogrammi(p, c.Materiale);
            var (a, inizio) = Nuova(c.Andatura, c.Inizio, c.Durata, file);
            c = c with { Velocita = a.Velocita, AlContrario = a.AlContrario, Accelerazione = a.Accelerazione, Inizio = inizio, Muta = c.Muta || !a.Normale };
            if (a.Basta(inizio, c.Durata, file)) return c with { FermaInFondo = false };
            return p.Audio.Count > 0 || c.FermaInFondo ? c with { FermaInFondo = true } : c with { Durata = a.Mossi(inizio, file) };
        });

        if (Scene.Riprese(p).FirstOrDefault(x => x.Id == Id) is not { } r) throw new ErroreMontaggio($"«{Id}» non è una clip del video né una ripresa.");
        if (r.Materiale is null) throw new ErroreMontaggio("Questa ripresa non ha ancora una clip.");
        var suo = Fotogrammi(p, r.Materiale);
        // Fuori dalla musica una ripresa non ha spazio: vale tutto il file.
        var quadri = Storyboard.Quadri(p);
        var posto = quadri.ToList().FindIndex(q => q.Ha(Id));
        var durata = posto < 0 ? suo : quadri[posto].Durata + Storyboard.Entra(p, quadri, posto + 1);
        var (nuova, da) = Nuova(r.Andatura, r.Inizio, durata, suo);
        return Cambia(p, Id, x => x with { Andatura = nuova, Inizio = da });
    }

    private (Andatura, int) Nuova(Andatura a, int inizio, int durata, int file)
    {
        // Prima il verso: si vede lo stesso pezzo di file, girato.
        if (AlContrario is { } v && v != a.AlContrario) (a, inizio) = (a with { AlContrario = v }, a.Girato(inizio, durata, file));
        return ((a with { Velocita = Velocita ?? a.Velocita, Accelerazione = Accelerazione ?? a.Accelerazione }).Controllata(), inizio);
    }

    private static int Fotogrammi(Progetto p, string materiale) => p.Materiale(materiale) is { Tipo: TipoMateriale.Video } m
        ? m.Fotogrammi(p.Fps) : throw new ErroreMontaggio("Un'immagine non ha una velocità: serve una clip video.");
}
