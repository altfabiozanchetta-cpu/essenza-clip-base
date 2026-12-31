namespace EssenzaClip.Motore;

/// <summary>Le impostazioni del programma, in impostazioni.json. Poche e con valori sensati.</summary>
public sealed class Impostazioni
{
    /// <summary>La porta del server MCP per Claude (solo 127.0.0.1).</summary>
    public int PortaMcp { get; set; } = 7781;

    /// <summary>Dove stanno le copie leggere per l'anteprima. Si possono sempre rifare: meglio un disco veloce e con spazio.</summary>
    public string CartellaCopie { get; set; } = Path.Combine(Percorsi.Radice, "copie-leggere");

    /// <summary>Spazio massimo per le copie leggere: oltre, si tolgono le più vecchie.</summary>
    public int LimiteCopieGB { get; set; } = 20;

    /// <summary>Il programma ffmpeg per esportare; vuoto = quello accanto a Essenza Clip, poi quello nel PATH.</summary>
    public string ProgrammaFfmpeg { get; set; } = "";

    /// <summary>Claude Code, per il pannello; vuoto = lo cerca da solo.</summary>
    public string ProgrammaClaude { get; set; } = "";

    /// <summary>Il modello per il pannello (per esempio «sonnet»); vuoto = quello di Claude Code.</summary>
    public string ModelloClaude { get; set; } = "";

    /// <summary>Gli ultimi progetti aperti o salvati, dal più recente.</summary>
    public List<string> Recenti { get; set; } = [];

    public void Ricorda(string progetto)
    {
        if (Recenti.Count > 0 && Recenti[0].Equals(progetto, StringComparison.OrdinalIgnoreCase)) return;
        Recenti.RemoveAll(r => r.Equals(progetto, StringComparison.OrdinalIgnoreCase));
        Recenti.Insert(0, progetto);
        if (Recenti.Count > 8) Recenti.RemoveRange(8, Recenti.Count - 8);
        Salva();
    }

    public static Impostazioni Carica()
    {
        var lette = Json.Leggi<Impostazioni>(Percorsi.Impostazioni);
        if (lette is not null) return lette;
        var nuove = new Impostazioni();
        if (!File.Exists(Percorsi.Impostazioni)) nuove.Salva();
        return nuove;
    }

    public void Salva() => Json.Scrivi(Percorsi.Impostazioni, this);
}
