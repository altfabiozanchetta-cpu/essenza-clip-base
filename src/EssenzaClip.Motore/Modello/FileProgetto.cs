using System.Collections.Immutable;
using System.Text.Json;

namespace EssenzaClip.Motore.Modello;

/// <summary>Il file .eclip: il progetto in JSON leggibile. I video non ci stanno dentro, solo dove sono.</summary>
public static class FileProgetto
{
    public const string Estensione = ".eclip";

    public static void Scrivi(string percorso, Progetto p)
    {
        var cartella = Path.GetDirectoryName(Path.GetFullPath(percorso))!;
        Directory.CreateDirectory(cartella);
        Json.Scrivi(percorso, p with { Versione = Progetto.VersioneAttuale, Materiali = p.Materiali.Select(m => m with { PercorsoRelativo = Relativo(cartella, m.Percorso) }).ToImmutableList() });
    }

    public static Progetto Leggi(string percorso)
    {
        if (!File.Exists(percorso)) throw new ErroreMontaggio($"Il progetto «{percorso}» non c'è.");
        Progetto? p;
        try { p = JsonSerializer.Deserialize<Progetto>(File.ReadAllText(percorso), Json.Opzioni); }
        catch (JsonException) { throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» è rovinato e non si può leggere. Il file resta com'è."); }
        if (p is null) throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» è vuoto.");
        if (p.Versione > Progetto.VersioneAttuale)
            throw new ErroreMontaggio("Questo progetto viene da una versione più nuova di Essenza Clip: aggiorna il programma.");
        if (p.Fps <= 0 || 48000 % p.Fps != 0) throw new ErroreMontaggio($"{p.Fps} fotogrammi al secondo non si possono usare.");

        var cartella = Path.GetDirectoryName(Path.GetFullPath(percorso))!;
        return p with { Materiali = p.Materiali.Select(m => Ritrova(cartella, m)).ToImmutableList() };
    }

    /// <summary>I file che non si trovano più.</summary>
    public static IReadOnlyList<Materiale> Mancanti(Progetto p) => p.Materiali.Where(m => !File.Exists(m.Percorso)).ToList();

    /// <summary>Se il file non è più dov'era, si prova accanto al progetto (cartella spostata tutta insieme).</summary>
    private static Materiale Ritrova(string cartella, Materiale m)
    {
        if (File.Exists(m.Percorso) || m.PercorsoRelativo is null) return m;
        var accanto = Path.GetFullPath(Path.Combine(cartella, m.PercorsoRelativo));
        return File.Exists(accanto) ? m with { Percorso = accanto } : m;
    }

    private static string? Relativo(string cartella, string percorso)
    {
        var r = Path.GetRelativePath(cartella, percorso);
        return Path.IsPathRooted(r) ? null : r; // su un altro disco non c'è un percorso relativo
    }
}
