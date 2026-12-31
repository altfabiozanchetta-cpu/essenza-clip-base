using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Motore.Comandi;

/// <summary>
/// Dal movimento del mouse al comando giusto. Qui si resta sempre dentro i limiti: tirando troppo ci si ferma, senza errori.
/// Gli spostamenti sono in fotogrammi della linea del tempo.
/// </summary>
public static class Ritocco
{
    public const double SecondiMinimi = 0.5;

    private static int Minimo(Progetto p, int durata) => Math.Min(durata, p.Fotogrammi(SecondiMinimi));

    /// <summary>Tira il bordo sinistro di una clip: a destra la accorcia, a sinistra riprende l'inizio del file. Se la clip va al contrario, la fine.</summary>
    public static TagliaClip Sinistra(Progetto p, string id, int sposta)
    {
        var c = p.Video[p.IndiceClip(id)];
        var m = p.Materiale(c.Materiale);
        var immagine = m.Tipo == TipoMateriale.Immagine;
        var (a, ultimo) = (c.Andatura, m.Fotogrammi(p.Fps) - 1);
        var indietro = immagine ? p.Fotogrammi(3600) : (int)((c.AlContrario ? ultimo - c.Inizio : c.Inizio) / c.Velocita);
        sposta = Math.Clamp(sposta, -indietro, c.Durata - Minimo(p, c.Durata));
        var nuova = c with { Durata = c.Durata - sposta, Inizio = immagine ? c.Inizio : Math.Clamp(c.Inizio + a.Verso * (int)Math.Round(sposta * c.Velocita), 0, ultimo) };
        if (immagine || c.FermaInFondo) return new TagliaClip(id, nuova.Inizio, nuova.Durata);
        // Con una velocità diversa da 1 l'arrotondamento può passare la fine del file di un fotogramma.
        var troppo = Math.Max(0, nuova.Consumo - a.Disponibili(nuova.Inizio, ultimo + 1));
        return new TagliaClip(id, Math.Clamp(nuova.Inizio - a.Verso * troppo, 0, ultimo), nuova.Durata);
    }

    /// <summary>Tira il bordo destro di una clip.</summary>
    public static TagliaClip Destra(Progetto p, string id, int sposta)
    {
        var c = p.Video[p.IndiceClip(id)];
        var m = p.Materiale(c.Materiale);
        var massimo = m.Tipo == TipoMateriale.Immagine || c.FermaInFondo ? p.Fotogrammi(3600) : c.Andatura.Mossi(c.Inizio, m.Fotogrammi(p.Fps));
        return new TagliaClip(id, c.Inizio, Math.Clamp(c.Durata + sposta, Minimo(p, c.Durata), Math.Max(c.Durata, massimo)));
    }

    public static ModificaAudio AudioSinistra(Progetto p, string id, int sposta)
    {
        var a = Audio(p, id);
        sposta = Math.Clamp(sposta, -Math.Min(a.Inizio, a.Da), a.Durata - Minimo(p, a.Durata));
        return new ModificaAudio(id, Da: a.Da + sposta, Inizio: a.Inizio + sposta, Durata: a.Durata - sposta);
    }

    public static ModificaAudio AudioDestra(Progetto p, string id, int sposta)
    {
        var a = Audio(p, id);
        var massimo = p.Materiale(a.Materiale).Fotogrammi(p.Fps) - a.Inizio;
        return new ModificaAudio(id, Durata: Math.Clamp(a.Durata + sposta, Minimo(p, a.Durata), Math.Max(a.Durata, massimo)));
    }

    public static ModificaAudio AudioSposta(Progetto p, string id, int sposta) => new(id, Da: Math.Max(0, Audio(p, id).Da + sposta));

    private static ClipAudio Audio(Progetto p, string id) =>
        p.Audio.Find(a => a.Id == id) ?? throw new ErroreMontaggio($"L'audio «{id}» non c'è nella traccia audio.");

    /// <summary>In che posizione finisce una clip lasciata in questo punto: dopo tutte quelle di cui si è passata la metà.</summary>
    public static int Posto(LineaTempo linea, double fotogramma, string? trascinata = null) =>
        linea.Tratti.Count(t => t.Clip.Id != trascinata && (t.Da + t.A) / 2.0 < fotogramma);

    /// <summary>La clip segue il mouse trascinata dentro il quadro. Spostamenti in frazioni della larghezza e dell'altezza del video.</summary>
    public static InquadraClip Inquadra(Progetto p, string id, double dx, double dy)
    {
        var c = p.Video[p.IndiceClip(id)];
        var r = Compositore.Posa(p, c, p.Larghezza, p.Altezza);
        return new InquadraClip(c.Inquadratura with
        {
            CentroX = Centro(p.Larghezza, r.Larghezza, r.X + dx * p.Larghezza, c.Inquadratura.CentroX),
            CentroY = Centro(p.Altezza, r.Altezza, r.Y + dy * p.Altezza, c.Inquadratura.CentroY),
        }, id);

        // Se il materiale sta tutto nel quadro non c'è niente da spostare.
        static double Centro(double quadro, double materiale, double posto, double adesso) =>
            materiale <= quadro + 0.5 ? adesso : Math.Clamp((quadro / 2 - posto) / materiale, quadro / 2 / materiale, 1 - quadro / 2 / materiale);
    }
}

/// <summary>
/// Mette dei materiali nel montaggio, ognuno nella sua traccia: video e immagini in fila, gli audio nella traccia audio.
/// La prima clip di un montaggio vuoto dà anche la forma al video.
/// </summary>
/// <param name="Posizione">Dove vanno le clip; vuoto = in fondo.</param>
/// <param name="Da">Dove comincia l'audio; vuoto = all'inizio, o dopo l'audio che c'è già.</param>
public sealed record MettiNelMontaggio(IReadOnlyList<string> Materiali, int? Posizione = null, int? Da = null) : Comando
{
    public override string Descrizione => Materiali.Count == 1 ? "Metti nel montaggio" : $"Metti {Materiali.Count} file nel montaggio";

    public override Progetto Applica(Progetto p)
    {
        var tutti = Materiali.Select(p.Materiale).ToList();
        var immagini = tutti.Where(m => m.Tipo != TipoMateriale.Audio).ToList();
        if (p.Video.Count == 0 && immagini.Count > 0 && p is { Larghezza: 1920, Altezza: 1080 }) p = Assembla.FormatoDi(immagini).Applica(p);

        var posto = Math.Clamp(Posizione ?? p.Video.Count, 0, p.Video.Count);
        foreach (var m in immagini) p = new AggiungiClip(m.Id, posto++).Applica(p);
        var da = Da ?? p.Audio.Select(a => a.Da + a.Durata).DefaultIfEmpty(0).Max();
        foreach (var m in tutti.Where(m => m.Tipo == TipoMateriale.Audio))
        {
            p = new AggiungiAudio(m.Id, da).Applica(p);
            da += p.Audio[^1].Durata;
        }
        return p;
    }
}

/// <summary>File lasciati direttamente sulla linea del tempo: si importano e si mettono, in un passo solo.</summary>
public sealed record ImportaEMetti(IReadOnlyList<Materiale> File, int? Posizione = null, int? Da = null) : Comando
{
    public override string Descrizione => File.Count == 1 ? $"Metti «{File[0].NomeFile}» nel montaggio" : $"Metti {File.Count} file nel montaggio";

    public override Progetto Applica(Progetto p)
    {
        p = new ImportaMateriali(File).Applica(p);
        return new MettiNelMontaggio([.. File.Select(m => ImportaMateriali.Trova(p, m.Percorso)!.Id)], Posizione, Da).Applica(p);
    }
}
