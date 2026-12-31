using System.Collections.Immutable;
using System.Text.RegularExpressions;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Motore.Comandi;

/// <summary>Le regole comuni ai comandi sui testi.</summary>
public static partial class RegoleTesto
{
    public const int LettereMassime = 2000;

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex Colore();

    public static ClipTesto Trova(Progetto p, string id) =>
        p.Testi.Find(t => t.Id == id) ?? throw new ErroreMontaggio($"Il testo «{id}» non c'è.");

    public static ClipTesto Controlla(ClipTesto t)
    {
        var testo = new string([.. t.Testo.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' ').Where(c => c == '\n' || !char.IsControl(c))]).TrimEnd();
        if (string.IsNullOrWhiteSpace(testo)) throw new ErroreMontaggio("Il testo è vuoto.");
        if (testo.Length > LettereMassime) throw new ErroreMontaggio($"Una scritta può avere al massimo {LettereMassime} lettere: per un testo lungo usa tante righe.");
        if (t.Da < 0 || t.Durata < 1) throw new ErroreMontaggio("Tempi del testo non validi.");
        return t with { Testo = testo, Aspetto = Controlla(t.Aspetto) };
    }

    public static Aspetto Controlla(Aspetto a)
    {
        if (string.IsNullOrWhiteSpace(a.Carattere)) throw new ErroreMontaggio("Manca il nome del carattere.");
        if (a.Grandezza is not (>= 0.01 and <= 1)) throw new ErroreMontaggio("La grandezza del testo va da 0,01 a 1 (0,07 = normale).");
        if (!Colore().IsMatch(a.Colore)) throw new ErroreMontaggio("Il colore si scrive come #RRGGBB, per esempio #F0EBE0.");
        if (a.X is not (>= -0.5 and <= 1.5) || a.Y is not (>= -0.5 and <= 1.5)) throw new ErroreMontaggio("Il posto del testo va da 0 a 1 (0,5 = in mezzo).");
        if (a.Larghezza is not (>= 0.05 and <= 1.5)) throw new ErroreMontaggio("La larghezza del testo va da 0,05 a 1,5 (1 = tutto il video).");
        if (a.Interlinea is not (>= 0.7 and <= 4)) throw new ErroreMontaggio("L'interlinea va da 0,7 a 4 (1,25 = normale).");
        if (a.Spaziatura is not (>= -0.1 and <= 1)) throw new ErroreMontaggio("Lo spazio fra le lettere va da -0,1 a 1 (0 = normale).");
        if (a.Entrata < 0 || a.Uscita < 0) throw new ErroreMontaggio("Le dissolvenze del testo non possono essere negative.");
        return a;
    }

    /// <summary>Quanto resta un testo se nessuno lo dice: il tempo di leggerlo con calma, mai meno di 3 secondi.</summary>
    public static int DurataGiusta(Progetto p, string testo) => p.Fotogrammi(Math.Max(3, 1.5 + testo.Length / 14.0));

    /// <summary>Lo stile viaggia con il progetto: su un altro PC il testo resta uguale.</summary>
    internal static Progetto ConStile(Progetto p, StileTesto s) =>
        p.Stili.Any(x => StiliTesto.Uguali(x.Nome, s.Nome)) ? p : p with { Stili = p.Stili.Add(s) };
}

/// <summary>Mette una scritta. Aspetto vuoto = quello dello stile.</summary>
public sealed record AggiungiTesto(string Testo, int Da = 0, int? Durata = null, string Stile = "Titolo", Aspetto? Aspetto = null) : Comando
{
    public override string Descrizione => "Aggiungi un testo";

    public override Progetto Applica(Progetto p)
    {
        var s = StiliTesto.Trova(p, Stile);
        (p, var id) = NuovoId(RegoleTesto.ConStile(p, s), "t");
        return p with
        {
            Testi = p.Testi.Add(RegoleTesto.Controlla(new ClipTesto
            {
                Id = id, Testo = Testo, Da = Da, Durata = Durata ?? RegoleTesto.DurataGiusta(p, Testo), Stile = s.Nome, Aspetto = Aspetto ?? s.Aspetto,
            })),
        };
    }
}

/// <summary>Cambia solo quello che si indica. Un nuovo stile porta tutto il suo aspetto; un Aspetto insieme allo stile vince.</summary>
public sealed record ModificaTesto(string Id, string? Testo = null, int? Da = null, int? Durata = null, string? Stile = null, Aspetto? Aspetto = null) : Comando
{
    public override string Descrizione => Testo is not null ? "Riscrivi un testo" : Da is not null || Durata is not null ? "Cambia i tempi di un testo" : "Modifica un testo";

    public override Progetto Applica(Progetto p)
    {
        var t = RegoleTesto.Trova(p, Id);
        var nuovo = t with { Testo = Testo ?? t.Testo, Da = Da ?? t.Da, Durata = Durata ?? t.Durata, Aspetto = Aspetto ?? t.Aspetto };
        if (Stile is not null)
        {
            var s = StiliTesto.Trova(p, Stile);
            p = RegoleTesto.ConStile(p, s);
            nuovo = nuovo with { Stile = s.Nome, Aspetto = Aspetto ?? s.Aspetto };
        }
        return p with { Testi = p.Testi.Replace(t, RegoleTesto.Controlla(nuovo)) };
    }
}

public sealed record TogliTesti(IReadOnlyList<string> Id) : Comando
{
    public override string Descrizione => Id.Count == 1 ? "Togli un testo" : $"Togli {Id.Count} testi";

    public override Progetto Applica(Progetto p)
    {
        foreach (var id in Id) RegoleTesto.Trova(p, id);
        return p with { Testi = p.Testi.RemoveAll(t => Id.Contains(t.Id)) };
    }
}

/// <summary>
/// Tante scritte in un colpo, una per riga. Se le righe hanno già i tempi si usano quelli, contati a partire da «Da»;
/// altrimenti si divide il tempo fra «Da» e «Fino», e le righe lunghe restano di più.
/// </summary>
/// <param name="Fino">Vuoto = fino alla fine del video; senza video, circa il tempo di leggerle.</param>
public sealed record MettiTesti(IReadOnlyList<RigaTesto> Righe, int Da = 0, int? Fino = null, string Stile = "Canzone") : Comando
{
    public override string Descrizione => Righe.Count == 1 ? "Metti una riga" : $"Metti {Righe.Count} righe";

    /// <summary>I tempi di un .lrc si contano dall'inizio della canzone: qui si vede dove comincia davvero nel montaggio.</summary>
    public static int InizioCanzone(Progetto p) => p.Audio.MinBy(a => a.Da) is { } a ? a.Da - a.Inizio : 0;

    public override Progetto Applica(Progetto p)
    {
        if (Righe.Count == 0) throw new ErroreMontaggio("Non c'è nessuna riga da mettere.");
        var s = StiliTesto.Trova(p, Stile);
        p = RegoleTesto.ConStile(p, s);
        var nuovi = new List<ClipTesto>();
        void Metti(string testo, int da, int durata)
        {
            (p, var id) = NuovoId(p, "t");
            nuovi.Add(RegoleTesto.Controlla(new ClipTesto { Id = id, Testo = testo, Da = da, Durata = durata, Stile = s.Nome, Aspetto = s.Aspetto }));
        }

        if (Righe.All(r => r is { Da: not null, A: not null }))
        {
            foreach (var r in Righe)
            {
                int da = Da + p.Fotogrammi(r.Da!.Value), a = Da + p.Fotogrammi(r.A!.Value);
                if (a <= 0) continue; // cantata prima del pezzo di canzone che si usa
                Metti(r.Testo, Math.Max(0, da), Math.Max(1, a - Math.Max(0, da)));
            }
            if (nuovi.Count == 0) throw new ErroreMontaggio("Tutte le righe cadono prima dell'inizio del video.");
        }
        else
        {
            var fine = Fino ?? (new LineaTempo(p).DurataVideo is > 0 and var d ? d : Da + Righe.Sum(r => RegoleTesto.DurataGiusta(p, r.Testo)));
            if (fine - Da < Righe.Count) throw new ErroreMontaggio("Non c'è abbastanza tempo per queste righe: scegli un punto di partenza prima.");
            var tempi = RigheTesto.Distribuisci([.. Righe.Select(r => r.Testo)], Da, fine - Da);
            for (var i = 0; i < Righe.Count; i++) Metti(Righe[i].Testo, tempi[i].Da, tempi[i].Durata);
        }
        return p with { Testi = p.Testi.AddRange(nuovi) };
    }
}

/// <summary>La seconda lingua: ogni riga compare insieme a quella originale, nello stesso ordine.</summary>
/// <param name="Originali">I testi da tradurre; vuoto = tutti quelli che non sono già traduzioni.</param>
public sealed record MettiTraduzione(IReadOnlyList<string> Righe, IReadOnlyList<string>? Originali = null, string Stile = StiliTesto.Traduzione) : Comando
{
    public override string Descrizione => "Metti la traduzione";

    public static IReadOnlyList<ClipTesto> DaTradurre(Progetto p, string stile = StiliTesto.Traduzione)
    {
        var tutti = p.Testi.Where(t => !StiliTesto.Uguali(t.Stile, stile)).ToList();
        // I titoli di solito non si traducono: se ci sono testi di canzone o sottotitoli si guardano solo quelli.
        var righe = tutti.Where(t => StiliTesto.Uguali(t.Stile, "Canzone") || StiliTesto.Uguali(t.Stile, "Sottotitoli")).ToList();
        return [.. (righe.Count > 0 ? righe : tutti).OrderBy(t => t.Da)];
    }

    public override Progetto Applica(Progetto p)
    {
        var originali = Originali is null ? DaTradurre(p, Stile) : [.. Originali.Select(id => RegoleTesto.Trova(p, id)).OrderBy(t => t.Da)];
        if (originali.Count == 0) throw new ErroreMontaggio("Prima servono i testi nella lingua originale.");
        if (originali.Count != Righe.Count)
            throw new ErroreMontaggio($"La traduzione ha {Righe.Count} righe, i testi nel video sono {originali.Count}: devono essere lo stesso numero.");
        for (var i = 0; i < Righe.Count; i++) p = new AggiungiTesto(Righe[i], originali[i].Da, originali[i].Durata, Stile).Applica(p);
        return p;
    }
}

/// <summary>I tempi di tanti testi insieme (per esempio segnati ascoltando la musica): un solo Annulla.</summary>
public sealed record TempiTesti(IReadOnlyList<(string Id, int Da, int Durata)> Tempi) : Comando
{
    public override string Descrizione => "Metti i testi a tempo";
    public override Progetto Applica(Progetto p) => Tempi.Aggregate(p, (q, t) => new ModificaTesto(t.Id, Da: t.Da, Durata: t.Durata).Applica(q));

    /// <summary>Sposta avanti o indietro tanti testi, senza passare l'inizio del video. La distanza fra loro resta uguale.</summary>
    public static TempiTesti Sposta(Progetto p, IReadOnlyList<string> id, int quanto)
    {
        var testi = id.Select(x => RegoleTesto.Trova(p, x)).ToList();
        if (testi.Count > 0) quanto = Math.Max(quanto, -testi.Min(t => t.Da));
        return new TempiTesti([.. testi.Select(t => (t.Id, t.Da + quanto, t.Durata))]);
    }

    /// <summary>Le righe da mettere a tempo: questa e quelle dopo, dello stesso stile.</summary>
    public static IReadOnlyList<ClipTesto> DaSegnare(Progetto p, string id)
    {
        var primo = RegoleTesto.Trova(p, id);
        return [.. p.Testi.Where(t => StiliTesto.Uguali(t.Stile, primo.Stile) && t.Da >= primo.Da).OrderBy(t => t.Da)];
    }

    /// <summary>
    /// Le righe segnate ascoltando: ognuna comincia dov'è stata segnata e dura fino alla prossima, al massimo 8 secondi.
    /// La traduzione che stava insieme a una riga la segue.
    /// </summary>
    public static TempiTesti Segnati(Progetto p, IReadOnlyList<string> id, IReadOnlyList<int> inizi)
    {
        var tempi = new List<(string, int, int)>();
        for (var i = 0; i < inizi.Count && i < id.Count; i++)
        {
            if (p.Testi.Find(x => x.Id == id[i]) is not { } t) continue; // tolta nel frattempo
            int dopo;
            if (i + 1 < inizi.Count) dopo = inizi[i + 1];
            else
            {
                // L'ultima segnata non deve coprire la riga seguente, che non è stata toccata.
                dopo = inizi[i] + RegoleTesto.DurataGiusta(p, t.Testo);
                if (i + 1 < id.Count && p.Testi.Find(x => x.Id == id[i + 1]) is { } seguente && seguente.Da > inizi[i]) dopo = Math.Min(dopo, seguente.Da);
            }
            var durata = Math.Clamp(dopo - inizi[i], 1, p.Fotogrammi(8));
            tempi.Add((t.Id, inizi[i], durata));
            foreach (var insieme in p.Testi.Where(x => !id.Contains(x.Id) && x.Da == t.Da && x.Durata == t.Durata && StiliTesto.Uguali(x.Stile, StiliTesto.Traduzione)))
                tempi.Add((insieme.Id, inizi[i], durata));
        }
        return new TempiTesti(tempi);
    }
}

/// <summary>Crea o cambia uno stile. Tutti i testi che lo usano cambiano; i loro ritocchi a mano restano.</summary>
public sealed record ImpostaStile(string Nome, Aspetto Aspetto) : Comando
{
    public override string Descrizione => $"Cambia lo stile «{Nome}»";

    public override Progetto Applica(Progetto p)
    {
        var nome = Nome.Trim();
        if (nome.Length is 0 or > 40) throw new ErroreMontaggio("Il nome dello stile va da 1 a 40 lettere.");
        var nuovo = new StileTesto(nome, RegoleTesto.Controlla(Aspetto));
        var vecchio = StiliTesto.Disponibili(p).FirstOrDefault(s => StiliTesto.Uguali(s.Nome, nome));
        if (vecchio is not null) nuovo = nuovo with { Nome = vecchio.Nome };
        var i = p.Stili.FindIndex(s => StiliTesto.Uguali(s.Nome, nome));
        return p with
        {
            Stili = i >= 0 ? p.Stili.SetItem(i, nuovo) : p.Stili.Add(nuovo),
            Testi = vecchio is null ? p.Testi : p.Testi.Select(t =>
                StiliTesto.Uguali(t.Stile, nome) ? t with { Aspetto = t.Aspetto.Segui(vecchio.Aspetto, nuovo.Aspetto) } : t).ToImmutableList(),
        };
    }
}

/// <summary>Movimento lento di camera. Senza Id vale per tutte le clip; Alterna = una si avvicina, la successiva si allontana.</summary>
public sealed record MuoviClip(Movimento Movimento, string? Id = null, bool Alterna = false) : Comando
{
    public override string Descrizione => Movimento.Tipo == TipoMovimento.Fermo ? "Ferma la camera" : "Movimento di camera";

    public override Progetto Applica(Progetto p)
    {
        var m = Movimento;
        if (m.Quanto is not (>= 0.01 and <= 1)) throw new ErroreMontaggio("Il movimento va da 0,01 a 1 (0,15 = normale).");
        if (m.Tipo == TipoMovimento.Libero)
        {
            if (m.Arrivo is not { } a) throw new ErroreMontaggio("Per un movimento libero serve l'inquadratura di arrivo.");
            if (a.Zoom is not (>= 0.1 and <= 20) || a.CentroX is not (>= 0 and <= 1) || a.CentroY is not (>= 0 and <= 1))
                throw new ErroreMontaggio("L'arrivo ha zoom da 0,1 a 20 e centro da 0 a 1.");
        }
        else m = m with { Arrivo = null };
        if (Id is not null) return Cambia(p, Id, c => c with { Movimento = m });
        return p with
        {
            Video = p.Video.Select((c, i) => c with
            {
                Movimento = Alterna && m.Tipo != TipoMovimento.Fermo ? m with { Tipo = i % 2 == 0 ? TipoMovimento.Avvicina : TipoMovimento.Allontana, Arrivo = null } : m,
            }).ToImmutableList(),
        };
    }
}

/// <summary>Dal mouse sull'immagine e sulla linea del tempo al comando giusto, per testi e grafica. Non dà mai errori: si ferma ai limiti.</summary>
public static class RitoccoTesto
{
    /// <summary>I margini consigliati: più vicino al bordo il testo sta stretto, e sul telefono può essere coperto.</summary>
    public const double Margine = 0.05;

    private static int Minimo(Progetto p) => Math.Max(1, p.Fotogrammi(0.2));

    public static ModificaTesto Sinistra(Progetto p, string id, int sposta)
    {
        var t = RegoleTesto.Trova(p, id);
        sposta = Math.Clamp(sposta, -t.Da, Math.Max(0, t.Durata - Minimo(p)));
        return new ModificaTesto(id, Da: t.Da + sposta, Durata: t.Durata - sposta);
    }

    public static ModificaTesto Destra(Progetto p, string id, int sposta)
    {
        var t = RegoleTesto.Trova(p, id);
        return new ModificaTesto(id, Durata: Math.Max(Math.Min(t.Durata, Minimo(p)), t.Durata + sposta));
    }

    private static ClipGrafica Grafica(Progetto p, string id) => p.Grafica.Find(g => g.Id == id) ?? throw new ErroreMontaggio($"La grafica «{id}» non c'è.");

    /// <summary>Una grafica «fino alla fine» spostata resta fino alla fine.</summary>
    public static ModificaGrafica GraficaSposta(Progetto p, string id, int sposta) =>
        Grafica(p, id) is var g ? new ModificaGrafica(g with { Da = Math.Clamp(g.Da + sposta, 0, Math.Max(0, new LineaTempo(p).Durata - Minimo(p))) }) : null!;

    public static ModificaGrafica GraficaSinistra(Progetto p, string id, int sposta)
    {
        var g = Grafica(p, id);
        var durata = g.Durata ?? Math.Max(Minimo(p), new LineaTempo(p).Durata - g.Da);
        sposta = Math.Clamp(sposta, -g.Da, Math.Max(0, durata - Minimo(p)));
        return new ModificaGrafica(g with { Da = g.Da + sposta, Durata = g.Durata is null ? null : durata - sposta });
    }

    /// <summary>Tirata fino alla fine del video, la grafica torna a seguirla.</summary>
    public static ModificaGrafica GraficaDestra(Progetto p, string id, int sposta)
    {
        var g = Grafica(p, id);
        var fine = new LineaTempo(p).Durata;
        var durata = Math.Max(Minimo(p), (g.Durata ?? fine - g.Da) + sposta);
        return new ModificaGrafica(g with { Durata = g.Da + durata >= fine ? null : durata });
    }

    /// <summary>
    /// Il testo segue il mouse (spostamenti in frazioni del quadro) e si attacca al centro e ai margini quando ci passa vicino.
    /// Restituisce anche le guide da far vedere.
    /// </summary>
    public static (Aspetto Aspetto, double? GuidaX, double? GuidaY) Muovi(Progetto p, ClipTesto t, double dx, double dy, double vicino = 0.012)
    {
        var (l, a) = TestoComposto.Quadro(p.Larghezza, p.Altezza);
        var r = TestoComposto.Componi(t.Testo, t.Aspetto, p.Larghezza, p.Altezza).Riquadro;
        // Il margine è uguale in orizzontale e in verticale, in punti.
        double corto = Math.Min(l, a) * Margine;
        var (sx, gx) = Attacca(r.Left / l + dx, r.Right / l + dx, corto / l, vicino * Math.Min(l, a) / l);
        var (sy, gy) = Attacca(r.Top / a + dy, r.Bottom / a + dy, corto / a, vicino * Math.Min(l, a) / a);
        return (t.Aspetto with { X = Math.Clamp(t.Aspetto.X + dx + sx, 0, 1), Y = Math.Clamp(t.Aspetto.Y + dy + sy, 0, 1) }, gx, gy);

        static (double Sposta, double? Guida) Attacca(double da, double fino, double margine, double vicino)
        {
            (double Sposta, double? Guida) meglio = (0, null);
            var distanza = vicino;
            foreach (var (qui, guida) in new[] { ((da + fino) / 2, 0.5), (da, margine), (fino, 1 - margine) })
                if (Math.Abs(guida - qui) < distanza) { distanza = Math.Abs(guida - qui); meglio = (guida - qui, guida); }
            return meglio;
        }
    }

    public static Aspetto Ingrandisci(Aspetto a, double quanto) => a with { Grandezza = Math.Clamp(Math.Round(a.Grandezza * quanto, 4), 0.015, 0.6) };

    /// <summary>Tira un lato del riquadro: cambia dove si va a capo. «Dove» è il punto del mouse, in frazione della larghezza del video.</summary>
    public static Aspetto Allarga(Aspetto a, double dove) => a with
    {
        Larghezza = Math.Clamp(a.Allinea switch { Allinea.Centro => 2 * Math.Abs(dove - a.X), Allinea.Sinistra => dove - a.X, _ => a.X - dove }, 0.08, 1),
    };

    /// <summary>Il riquadro in frazioni del quadro.</summary>
    public static SKRect Riquadro(Progetto p, ClipTesto t)
    {
        var (l, a) = TestoComposto.Quadro(p.Larghezza, p.Altezza);
        var r = TestoComposto.Componi(t.Testo, t.Aspetto, p.Larghezza, p.Altezza).Riquadro;
        return new SKRect(r.Left / l, r.Top / a, r.Right / l, r.Bottom / a);
    }

    /// <summary>Cambia l'allineamento senza spostare il testo sullo schermo.</summary>
    public static Aspetto Allineato(Progetto p, ClipTesto t, Allinea come)
    {
        var r = Riquadro(p, t);
        return t.Aspetto with { Allinea = come, X = Math.Clamp(come switch { Allinea.Sinistra => r.Left, Allinea.Destra => r.Right, _ => r.MidX }, 0, 1) };
    }
}
