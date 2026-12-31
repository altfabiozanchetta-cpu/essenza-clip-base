namespace EssenzaClip.Motore.Claude;

/// <summary>Un pulsante del pannello di Claude: un'istruzione pronta.</summary>
public sealed class AzioneClaude
{
    public string Nome { get; set; } = "";
    public string Istruzione { get; set; } = "";
}

/// <summary>Le azioni rapide, in azioni-claude.json: l'utente o Claude possono aggiungerne o cambiarle.</summary>
public static class AzioniClaude
{
    public static string Percorso => Path.Combine(Percorsi.Radice, "azioni-claude.json");

    public const string YouTube = "Prepara il pacchetto per YouTube con youtube_prepara. Scrivi tu titolo, descrizione e tag partendo dal montaggio e dai testi. " +
                                  "Per la miniatura guarda il montaggio e scegli il fotogramma più bello. Alla fine dimmi titolo e descrizione, così li controllo.";

    /// <summary>La prima volta crea il file con quelle di base. Se il file è rotto, valgono quelle di base.</summary>
    public static List<AzioneClaude> Carica()
    {
        var lette = Json.Leggi<List<AzioneClaude>>(Percorso)?.Where(a => a.Nome.Length > 0 && a.Istruzione.Length > 0).ToList();
        if (lette is { Count: > 0 }) return lette;
        if (!File.Exists(Percorso))
        {
            try { Json.Scrivi(Percorso, DiBase()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return DiBase();
    }

    public static List<AzioneClaude> DiBase() =>
    [
        new() { Nome = "Controlla", Istruzione = "Guarda tutto il montaggio, anche nelle dissolvenze e nei testi. Dimmi cosa non va, in pochi punti. Non cambiare niente." },
        new() { Nome = "Anima le immagini", Istruzione = "Dai un movimento lento di camera a ogni immagine ferma. Guarda ogni immagine e scegli il movimento giusto: il soggetto deve restare nel quadro." },
        new() { Nome = "Per YouTube", Istruzione = YouTube },
    ];
}
