using System.Collections.Immutable;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>
/// Una cosa che si può fare a un montaggio. Finestra e Claude usano gli stessi comandi.
/// Applica non cambia il progetto ricevuto: ne restituisce uno nuovo, oppure dà un ErroreMontaggio e non succede nulla.
/// </summary>
public abstract record Comando
{
    /// <summary>Per il registro e per «Annulla …».</summary>
    public abstract string Descrizione { get; }
    public abstract Progetto Applica(Progetto p);

    protected static (Progetto, string) NuovoId(Progetto p, string lettera) =>
        (p with { Contatore = p.Contatore + 1 }, $"{lettera}{p.Contatore + 1}");

    protected static Progetto Cambia(Progetto p, string id, Func<ClipVideo, ClipVideo> come)
    {
        var i = p.IndiceClip(id);
        return p with { Video = p.Video.SetItem(i, Controlla(p, come(p.Video[i]))) };
    }

    /// <summary>Una clip deve stare dentro il suo materiale.</summary>
    protected static ClipVideo Controlla(Progetto p, ClipVideo c)
    {
        var m = p.Materiale(c.Materiale);
        if (m.Tipo == TipoMateriale.Audio) throw new ErroreMontaggio($"«{m.NomeFile}» è un audio: va nella traccia audio.");
        if (c.Durata < 1) throw new ErroreMontaggio("Una clip deve durare almeno un fotogramma.");
        if (c.Inizio < 0) throw new ErroreMontaggio("Una clip non può cominciare prima dell'inizio del file.");
        c.Andatura.Controllata();
        c.Still?.Controllato(m, p.Fps);
        if (c.Volume is < 0 or > 4) throw new ErroreMontaggio("Il volume va da 0 a 4 (1 = normale).");
        if (c.Inizio >= m.Fotogrammi(p.Fps) || (!c.FermaInFondo && !c.Andatura.Basta(c.Inizio, c.Durata, m.Fotogrammi(p.Fps))))
            throw new ErroreMontaggio($"«{m.NomeFile}» dura {m.Durata:0.##} secondi: il pezzo scelto va oltre la fine.");
        return c;
    }

    protected static ClipAudio Controlla(Progetto p, ClipAudio a)
    {
        var m = p.Materiale(a.Materiale);
        if (!m.HaAudio) throw new ErroreMontaggio($"«{m.NomeFile}» non ha audio.");
        if (a.Da < 0 || a.Inizio < 0 || a.Durata < 1) throw new ErroreMontaggio("Tempi dell'audio non validi.");
        if (a.Volume is < 0 or > 4) throw new ErroreMontaggio("Il volume va da 0 a 4 (1 = normale).");
        if (a.Entrata < 0 || a.Uscita < 0) throw new ErroreMontaggio("Le sfumature non possono essere negative.");
        if (a.Inizio + (long)a.Durata > m.Fotogrammi(p.Fps))
            throw new ErroreMontaggio($"«{m.NomeFile}» dura {m.Durata:0.##} secondi: il pezzo scelto va oltre la fine.");
        return a;
    }

    protected static ClipGrafica Controlla(Progetto p, ClipGrafica g)
    {
        var m = p.Materiale(g.Materiale);
        if (m.Tipo != TipoMateriale.Immagine) throw new ErroreMontaggio($"«{m.NomeFile}» non è un'immagine.");
        if (g.Altezza is <= 0 or > 1) throw new ErroreMontaggio("L'altezza della grafica va da 0 a 1 (1 = tutto il video).");
        if (g.Margine is < 0 or > 0.5) throw new ErroreMontaggio("Il margine va da 0 a 0,5.");
        if (g.Opacita is < 0 or > 1) throw new ErroreMontaggio("L'opacità va da 0 a 1.");
        if (g.Da < 0 || g.Durata < 1 || g.Entrata < 0 || g.Uscita < 0) throw new ErroreMontaggio("Tempi della grafica non validi.");
        return g;
    }

    protected static int IndiceAudio(Progetto p, string id)
    {
        var i = p.Audio.FindIndex(a => a.Id == id);
        return i >= 0 ? i : throw new ErroreMontaggio($"L'audio «{id}» non c'è nella traccia audio.");
    }

    protected static int IndiceGrafica(Progetto p, string id)
    {
        var i = p.Grafica.FindIndex(g => g.Id == id);
        return i >= 0 ? i : throw new ErroreMontaggio($"La grafica «{id}» non c'è.");
    }
}

/// <summary>Tanti comandi come uno solo: un «Annulla» li toglie tutti insieme. Se uno sbaglia, non ne resta nessuno.</summary>
public sealed record Gruppo(string Nome, IReadOnlyList<Comando> Comandi) : Comando
{
    public override string Descrizione => Nome;
    public override Progetto Applica(Progetto p) => Comandi.Aggregate(p, (q, c) => c.Applica(q));
}

// ───────────── Materiali ─────────────

public sealed record ImportaMateriali(IReadOnlyList<Materiale> Nuovi) : Comando
{
    public override string Descrizione => Nuovi.Count == 1 ? $"Importa «{Nuovi[0].NomeFile}»" : $"Importa {Nuovi.Count} file";

    /// <summary>L'Id dei materiali ricevuti non conta: lo dà il progetto. Un file già importato non si ripete.</summary>
    public override Progetto Applica(Progetto p)
    {
        foreach (var m in Nuovi)
        {
            if (Trova(p, m.Percorso) is not null) continue;
            (p, var id) = NuovoId(p, "m");
            p = p with { Materiali = p.Materiali.Add(m with { Id = id }) };
        }
        return p;
    }

    public static Materiale? Trova(Progetto p, string percorso) =>
        p.Materiali.Find(m => m.Percorso.Equals(percorso, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Il file è stato spostato: si indica dov'è adesso.</summary>
public sealed record RicollegaMateriale(string Id, Materiale Nuovo) : Comando
{
    public override string Descrizione => $"Ricollega «{Nuovo.NomeFile}»";

    public override Progetto Applica(Progetto p)
    {
        var vecchio = p.Materiale(Id);
        if (vecchio.Tipo != Nuovo.Tipo) throw new ErroreMontaggio("Il file nuovo non è dello stesso tipo di quello vecchio.");
        p = p with { Materiali = p.Materiali.Replace(vecchio, Nuovo with { Id = Id }) };
        foreach (var c in p.Video.Where(c => c.Materiale == Id)) Controlla(p, c);
        foreach (var a in p.Audio.Where(a => a.Materiale == Id)) Controlla(p, a);
        foreach (var t in p.Trasparenze.Where(t => t.Materiale == Id)) Trasparenze.Controlla(p, t);
        return p;
    }
}

public sealed record TogliMateriale(string Id) : Comando
{
    public override string Descrizione => "Togli un materiale";

    public override Progetto Applica(Progetto p)
    {
        var m = p.Materiale(Id);
        if (p.Video.Any(c => c.Materiale == Id) || p.Audio.Any(c => c.Materiale == Id) || p.Grafica.Any(c => c.Materiale == Id) || p.Trasparenze.Any(c => c.Materiale == Id))
            throw new ErroreMontaggio($"«{m.NomeFile}» è usato nel montaggio: prima va tolto da lì.");
        if (Scene.Riprese(p).Any(r => r.Materiale == Id))
            throw new ErroreMontaggio($"«{m.NomeFile}» è nel copione: prima va tolto da lì.");
        return p with { Materiali = p.Materiali.Remove(m) };
    }
}

// ───────────── Traccia video ─────────────

/// <summary>Posizione vuota = in fondo. Durata vuota = tutto il video, oppure 5 secondi per le immagini.</summary>
public sealed record AggiungiClip(string Materiale, int? Posizione = null, int Inizio = 0, int? Durata = null) : Comando
{
    public const double SecondiImmagine = 5;
    public override string Descrizione => "Aggiungi una clip";

    public override Progetto Applica(Progetto p)
    {
        var m = p.Materiale(Materiale);
        var durata = Durata ?? (m.Tipo == TipoMateriale.Immagine ? p.Fotogrammi(SecondiImmagine) : m.Fotogrammi(p.Fps) - Inizio);
        var posto = Posizione ?? p.Video.Count;
        if (posto < 0 || posto > p.Video.Count) throw new ErroreMontaggio($"La posizione va da 0 a {p.Video.Count}.");
        (p, var id) = NuovoId(p, "v");
        var clip = Controlla(p, new ClipVideo { Id = id, Materiale = Materiale, Inizio = Inizio, Durata = durata, Transizione = p.TransizioneNuove, Dissolvenza = p.DissolvenzaNuove });
        return p with { Video = p.Video.Insert(posto, clip) };
    }
}

public sealed record SpostaClip(string Id, int Posizione) : Comando
{
    public override string Descrizione => "Sposta una clip";

    public override Progetto Applica(Progetto p)
    {
        var i = p.IndiceClip(Id);
        if (Posizione < 0 || Posizione >= p.Video.Count) throw new ErroreMontaggio($"La posizione va da 0 a {p.Video.Count - 1}.");
        return p with { Video = p.Video.RemoveAt(i).Insert(Posizione, p.Video[i]) };
    }
}

/// <summary>Cambia il pezzo di file usato: da dove comincia e quanto dura.</summary>
public sealed record TagliaClip(string Id, int Inizio, int Durata) : Comando
{
    public override string Descrizione => "Taglia una clip";
    public override Progetto Applica(Progetto p) => Cambia(p, Id, c => c with { Inizio = Inizio, Durata = Durata });
}

/// <summary>Divide la clip in due nel fotogramma indicato della linea del tempo.</summary>
public sealed record DividiClip(string Id, int Fotogramma) : Comando
{
    public override string Descrizione => "Dividi una clip";

    public override Progetto Applica(Progetto p)
    {
        var linea = new LineaTempo(p);
        var t = linea.Tratto(Id);
        var i = p.IndiceClip(Id);
        var prima = Fotogramma - t.Da;
        if (prima <= 0 || Fotogramma >= t.A) throw new ErroreMontaggio("Il punto scelto non è dentro la clip.");
        var dissolvenzaDopo = i + 1 < linea.Tratti.Count ? linea.Tratti[i + 1].Dissolvenza : 0;
        if (prima < t.Dissolvenza || t.A - Fotogramma < dissolvenzaDopo)
            throw new ErroreMontaggio("Non si può dividere dentro una dissolvenza.");

        (p, var id) = NuovoId(p, "v");
        var c = p.Video[i];
        var file = p.Materiale(c.Materiale).Fotogrammi(p.Fps);
        var (inizio, dopo) = c.Andatura.Dividi(c.Inizio, c.Durata, file, prima);
        // Tagliando dove è già ferma, il secondo pezzo è tutto l'ultimo fotogramma.
        var mezzoFile = c.Andatura.Riparti(c.Inizio, c.Durata, file, prima);
        var sinistra = c with { Durata = prima, Velocita = inizio.Velocita, Accelerazione = inizio.Accelerazione };
        var destra = c with
        {
            Id = id,
            Inizio = mezzoFile, Velocita = dopo.Velocita, Accelerazione = dopo.Accelerazione,
            Durata = c.Durata - prima,
            Dissolvenza = 0,
        };
        if (c.Movimento.Tipo != TipoMovimento.Fermo)
        {
            // La camera continua la stessa strada: metà in un pezzo e metà nell'altro.
            var (da, a) = c.Movimento.Estremi(c.Inquadratura);
            var mezzo = c.Movimento.Punto(c.Inquadratura, prima / Math.Max(1.0, c.Durata - 1));
            sinistra = sinistra with { Inquadratura = da, Movimento = c.Movimento with { Tipo = TipoMovimento.Libero, Arrivo = mezzo } };
            destra = destra with { Inquadratura = mezzo, Movimento = c.Movimento with { Tipo = TipoMovimento.Libero, Arrivo = a } };
        }
        // Con una velocità diversa da 1 l'arrotondamento può passare la fine del file di un fotogramma.
        var eccesso = Math.Abs(destra.Inizio - c.Inizio) + destra.Consumo - c.Consumo;
        if (!c.FermaInFondo && eccesso > 0) destra = destra with { Inizio = destra.Inizio - c.Andatura.Verso * eccesso };
        return p with { Video = p.Video.SetItem(i, sinistra).Insert(i + 1, Controlla(p, destra)) };
    }
}

public sealed record TogliClip(string Id) : Comando
{
    public override string Descrizione => "Togli una clip";
    public override Progetto Applica(Progetto p) => p with { Video = p.Video.RemoveAt(p.IndiceClip(Id)) };
}

/// <summary>Quanto dura il passaggio dalla clip prima, senza badare alla musica: serve a chi poi adatta i tempi. Gli altri usano ImpostaTransizione. Senza Id: tutte, e anche le clip che si aggiungeranno. 0 = stacco netto.</summary>
public sealed record ImpostaDissolvenza(int Durata, string? Id = null) : Comando
{
    public override string Descrizione => Id is null ? "Dissolvenza fra tutte le clip" : "Dissolvenza di una clip";

    public override Progetto Applica(Progetto p)
    {
        if (Durata < 0) throw new ErroreMontaggio("La dissolvenza non può essere negativa.");
        return Id is null
            ? p with { DissolvenzaNuove = Durata, Video = p.Video.Select(c => c with { Dissolvenza = Durata }).ToImmutableList() }
            : Cambia(p, Id, c => c with { Dissolvenza = Durata });
    }
}

public sealed record ImpostaNero(int DalNero, int AlNero) : Comando
{
    public override string Descrizione => "Inizio e fine dal nero";
    public override Progetto Applica(Progetto p) => DalNero < 0 || AlNero < 0
        ? throw new ErroreMontaggio("La dissolvenza non può essere negativa.")
        : p with { DalNero = DalNero, AlNero = AlNero };
}

/// <summary>Senza Id vale per tutte le clip.</summary>
public sealed record InquadraClip(Inquadratura Inquadratura, string? Id = null) : Comando
{
    public override string Descrizione => "Cambia l'inquadratura";

    public override Progetto Applica(Progetto p)
    {
        var q = Inquadratura;
        if (q.Zoom is < 0.1 or > 20) throw new ErroreMontaggio("Lo zoom va da 0,1 a 20 (1 = normale).");
        if (q.CentroX is < 0 or > 1 || q.CentroY is < 0 or > 1) throw new ErroreMontaggio("Il centro va da 0 a 1.");
        return Id is null
            ? p with { Video = p.Video.Select(c => c with { Inquadratura = q }).ToImmutableList() }
            : Cambia(p, Id, c => c with { Inquadratura = q });
    }
}

/// <summary>Volume e muto dell'audio dentro i video. Senza Id vale per tutte le clip.</summary>
public sealed record AudioClip(double? Volume = null, bool? Muta = null, string? Id = null) : Comando
{
    public override string Descrizione => Muta == true ? "Togli l'audio delle clip" : "Cambia l'audio delle clip";

    public override Progetto Applica(Progetto p)
    {
        ClipVideo Nuova(ClipVideo c)
        {
            if (Muta == false && !c.Andatura.Normale) throw new ErroreMontaggio("Una clip rallentata, accelerata o al contrario resta senza audio.");
            return c with { Volume = Volume ?? c.Volume, Muta = Muta ?? c.Muta };
        }
        return Id is null
            ? p with { Video = p.Video.Select(c => Controlla(p, Nuova(c))).ToImmutableList() }
            : Cambia(p, Id, Nuova);
    }
}

// ───────────── Traccia audio ─────────────

public sealed record AggiungiAudio(string Materiale, int Da = 0, int Inizio = 0, int? Durata = null, double Volume = 1, int Entrata = 0, int Uscita = 0) : Comando
{
    public override string Descrizione => "Aggiungi un audio";

    public override Progetto Applica(Progetto p)
    {
        var durata = Durata ?? p.Materiale(Materiale).Fotogrammi(p.Fps) - Inizio;
        (p, var id) = NuovoId(p, "a");
        return p with
        {
            Audio = p.Audio.Add(Controlla(p, new ClipAudio
            {
                Id = id, Materiale = Materiale, Da = Da, Inizio = Inizio, Durata = durata, Volume = Volume, Entrata = Entrata, Uscita = Uscita,
            })),
        };
    }
}

/// <summary>Cambia solo quello che si indica.</summary>
public sealed record ModificaAudio(string Id, int? Da = null, int? Inizio = null, int? Durata = null, double? Volume = null, int? Entrata = null, int? Uscita = null) : Comando
{
    public override string Descrizione => "Modifica un audio";

    public override Progetto Applica(Progetto p)
    {
        var i = IndiceAudio(p, Id);
        var a = p.Audio[i];
        return p with
        {
            Audio = p.Audio.SetItem(i, Controlla(p, a with
            {
                Da = Da ?? a.Da, Inizio = Inizio ?? a.Inizio, Durata = Durata ?? a.Durata,
                Volume = Volume ?? a.Volume, Entrata = Entrata ?? a.Entrata, Uscita = Uscita ?? a.Uscita,
            })),
        };
    }
}

public sealed record TogliAudio(string Id) : Comando
{
    public override string Descrizione => "Togli un audio";
    public override Progetto Applica(Progetto p) => p with { Audio = p.Audio.RemoveAt(IndiceAudio(p, Id)) };
}

/// <summary>«Adattando i tempi»: il video diventa lungo come la musica (regola in AdattaTempi).</summary>
public sealed record AdattaAllaMusica(string? IdAudio = null, SeCorte SeCorte = SeCorte.Fermati, int UscitaSfumata = 90) : Comando
{
    public override string Descrizione => "Adatta i tempi alla musica";

    public override Progetto Applica(Progetto p)
    {
        if (p.Audio.Count == 0) throw new ErroreMontaggio("Non c'è nessuna musica nella traccia audio.");
        if (IdAudio is null && p.Audio.Count > 1) throw new ErroreMontaggio("Ci sono più audio: indica quale seguire.");
        var i = IdAudio is null ? 0 : IndiceAudio(p, IdAudio);
        var a = p.Audio[i];
        var fine = a.Da + a.Durata;

        if (SeCorte == SeCorte.SfumaMusica && new LineaTempo(p).DurataVideo is var video && video < fine
            && p.Video.All(c => p.Materiale(c.Materiale).Tipo != TipoMateriale.Immagine))
        {
            if (video <= a.Da) throw new ErroreMontaggio("La musica comincia dopo la fine del video.");
            return p with { Audio = p.Audio.SetItem(i, a with { Durata = video - a.Da, Uscita = Math.Min(UscitaSfumata, video - a.Da) }) };
        }

        var clip = AdattaTempi.Adatta(p, fine, SeCorte);
        var nuove = clip.Select(c => int.Parse(c.Id[1..])).Max();
        return p with { Video = [.. clip.Select(c => Controlla(p, c))], Contatore = Math.Max(p.Contatore, nuove) };
    }
}

// ───────────── Grafica e formato ─────────────

/// <summary>Logo o immagine sopra il video. L'Id di «Grafica» non conta: lo dà il progetto.</summary>
public sealed record AggiungiGrafica(ClipGrafica Grafica) : Comando
{
    public override string Descrizione => "Aggiungi una grafica";

    public override Progetto Applica(Progetto p)
    {
        (p, var id) = NuovoId(p, "g");
        return p with { Grafica = p.Grafica.Add(Controlla(p, Grafica with { Id = id })) };
    }
}

public sealed record ModificaGrafica(ClipGrafica Grafica) : Comando
{
    public override string Descrizione => "Modifica una grafica";
    public override Progetto Applica(Progetto p) =>
        p with { Grafica = p.Grafica.SetItem(IndiceGrafica(p, Grafica.Id), Controlla(p, Grafica)) };
}

public sealed record TogliGrafica(string Id) : Comando
{
    public override string Descrizione => "Togli una grafica";
    public override Progetto Applica(Progetto p) => p with { Grafica = p.Grafica.RemoveAt(IndiceGrafica(p, Id)) };
}

public sealed record ImpostaFormato(int Larghezza, int Altezza) : Comando
{
    public override string Descrizione => $"Formato {Larghezza}×{Altezza}";

    public override Progetto Applica(Progetto p)
    {
        if (Larghezza is < 64 or > 3840 || Altezza is < 64 or > 3840) throw new ErroreMontaggio("Larghezza e altezza vanno da 64 a 3840.");
        if (Larghezza % 2 != 0 || Altezza % 2 != 0) throw new ErroreMontaggio("Larghezza e altezza devono essere numeri pari.");
        // Le grafiche si misurano sull'altezza: senza questo, passando al verticale il logo diventerebbe enorme.
        static double Lato(int l, int a) => (double)Math.Min(l, a) / a;
        var cambia = Lato(Larghezza, Altezza) / Lato(p.Larghezza, p.Altezza);
        // Un cerchio resta un cerchio; se non ci sta più, si rimpicciolisce.
        var allarga = (double)p.Larghezza / p.Altezza * Altezza / Larghezza;
        ClipTrasparente Adatta(ClipTrasparente t)
        {
            var stringi = Math.Min(1, Math.Max(1, t.Larghezza) / (t.Larghezza * allarga));
            return t with { Larghezza = Math.Max(0.03, t.Larghezza * allarga * stringi), Altezza = Math.Max(0.03, t.Altezza * stringi) };
        }
        return p with
        {
            Larghezza = Larghezza, Altezza = Altezza, Trasparenze = [.. p.Trasparenze.Select(Adatta)],
            Grafica = p.Grafica.Select(g => g with { Altezza = Math.Min(1, g.Altezza * cambia), Margine = Math.Min(0.5, g.Margine * cambia) }).ToImmutableList(),
        };
    }

    public static ImpostaFormato DaNome(string nome) => nome.Trim() switch
    {
        "16:9" => new(1920, 1080),
        "9:16" => new(1080, 1920),
        "1:1" => new(1080, 1080),
        _ => throw new ErroreMontaggio("I formati sono 16:9, 9:16 e 1:1."),
    };
}

public sealed record Rinomina(string Nome) : Comando
{
    public override string Descrizione => $"Rinomina in «{Nome}»";
    public override Progetto Applica(Progetto p) => string.IsNullOrWhiteSpace(Nome)
        ? throw new ErroreMontaggio("Il nome è vuoto.") : p with { Nome = Nome.Trim() };
}
