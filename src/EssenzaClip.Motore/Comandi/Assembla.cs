using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>
/// «Assembla tutte le clip, mettici una dissolvenza, togli l'audio e metti questa musica»: tutto in un comando solo.
/// Le clip vanno nell'ordine ricevuto. Con una musica, il video diventa lungo come lei (regola in AdattaTempi).
/// </summary>
public sealed record Assembla(IReadOnlyList<Materiale> Clip) : Comando
{
    public const int UscitaMusicaAccorciata = 3; // secondi

    public Materiale? Musica { get; init; }
    public Materiale? Logo { get; init; }
    /// <summary>In secondi, come i tempi qui sotto: il progetto può avere un altro numero di fotogrammi.</summary>
    public double Dissolvenza { get; init; } = 1;
    /// <summary>Vuoto = si toglie solo se c'è una musica.</summary>
    public bool? TogliAudio { get; init; }
    /// <summary>Vuoto = quello della maggior parte delle clip.</summary>
    public ImpostaFormato? Formato { get; init; }
    public ModoInquadratura Inquadratura { get; init; } = ModoInquadratura.Riempi;
    public SeCorte SeCorte { get; init; } = SeCorte.Fermati;
    /// <summary>Usa solo l'inizio della musica, sfumando la fine.</summary>
    public double? DurataMusica { get; init; }
    public double DalNero { get; init; }
    public double AlNero { get; init; }

    public override string Descrizione => $"Assembla {Clip.Count} clip";

    public override Progetto Applica(Progetto p)
    {
        if (Clip.Count == 0) throw new ErroreMontaggio("Non c'è nessuna clip da assemblare.");
        if (p.Video.Count > 0 || p.Audio.Count > 0) throw new ErroreMontaggio("Si assembla solo in un progetto vuoto.");

        var tutti = Clip.Concat(new[] { Musica, Logo }.OfType<Materiale>()).ToList();
        p = new ImportaMateriali(tutti).Applica(p);
        string Id(Materiale m) => ImportaMateriali.Trova(p, m.Percorso)!.Id;

        p = (Formato ?? FormatoDi(Clip)).Applica(p);
        p = new ImpostaDissolvenza(p.Fotogrammi(Dissolvenza)).Applica(p);
        foreach (var m in Clip) p = new AggiungiClip(Id(m)).Applica(p);
        p = new InquadraClip(new Inquadratura { Modo = Inquadratura }).Applica(p);
        if (TogliAudio ?? Musica is not null) p = new AudioClip(Muta: true).Applica(p);

        if (Musica is not null)
        {
            var intera = p.Materiale(Id(Musica)).Fotogrammi(p.Fps);
            var durata = DurataMusica is { } s ? p.Fotogrammi(s) : intera;
            var accorciata = durata < intera;
            p = new AggiungiAudio(Id(Musica), Durata: durata, Uscita: accorciata ? Math.Min(durata, p.Fotogrammi(UscitaMusicaAccorciata)) : 0).Applica(p);
            p = new AdattaAllaMusica(SeCorte: SeCorte).Applica(p);
        }
        if (Logo is not null) p = new AggiungiGrafica(LogoPer(p, Id(Logo))).Applica(p);
        return new ImpostaNero(p.Fotogrammi(DalNero), p.Fotogrammi(AlNero)).Applica(p);
    }

    /// <summary>Verticale, quadrato o orizzontale: vince la forma più frequente; a pari numero, l'orizzontale.</summary>
    public static ImpostaFormato FormatoDi(IReadOnlyList<Materiale> clip)
    {
        static string Nome(Materiale m) => ((double)m.Larghezza / m.Altezza) switch { < 0.8 => "9:16", < 1.25 => "1:1", _ => "16:9" };
        return ImpostaFormato.DaNome(clip.GroupBy(Nome).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key == "16:9").First().Key);
    }

    /// <summary>Il logo in basso a sinistra. Nei video verticali si misura sulla larghezza, altrimenti sarebbe enorme.</summary>
    public static ClipGrafica LogoPer(Progetto p, string materiale)
    {
        var lato = (double)Math.Min(p.Larghezza, p.Altezza) / p.Altezza;
        return new ClipGrafica { Id = "", Materiale = materiale, Altezza = 0.12 * lato, Margine = 0.03 * lato };
    }
}

/// <summary>Importa il logo e lo mette sopra tutto il video, in un passo solo. Grandezza 1 = quella normale.</summary>
public sealed record MettiLogo(Materiale Logo, Angolo Posizione = Angolo.BassoSinistra, double Grandezza = 1, double Opacita = 1) : Comando
{
    public override string Descrizione => "Metti il logo";

    public override Progetto Applica(Progetto p)
    {
        p = new ImportaMateriali([Logo]).Applica(p);
        var g = Assembla.LogoPer(p, ImportaMateriali.Trova(p, Logo.Percorso)!.Id);
        return new AggiungiGrafica(g with { Posizione = Posizione, Altezza = g.Altezza * Grandezza, Opacita = Opacita }).Applica(p);
    }
}

/// <summary>Un altro logo al posto di quello che c'è: posto, grandezza e tempi restano.</summary>
public sealed record CambiaLogo(string Grafica, Materiale Logo) : Comando
{
    public override string Descrizione => "Cambia il logo";

    public override Progetto Applica(Progetto p)
    {
        var g = p.Grafica.Find(x => x.Id == Grafica) ?? throw new ErroreMontaggio($"La grafica «{Grafica}» non c'è.");
        p = new ImportaMateriali([Logo]).Applica(p);
        return new ModificaGrafica(g with { Materiale = ImportaMateriali.Trova(p, Logo.Percorso)!.Id }).Applica(p);
    }
}
