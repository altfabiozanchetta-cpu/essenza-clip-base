using System.Collections.Immutable;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>Le regole di tutte le modifiche al copione.</summary>
public abstract record ComandoCopione : Comando
{
    public const int LettereMassime = 4000, RipreseMassime = 12;

    protected static Copione Del(Progetto p) => p.Copione ?? throw new ErroreMontaggio("Questo montaggio non ha ancora un copione: prima si propongono le scene.");

    protected static int Indice(Progetto p, string id)
    {
        var i = Del(p).Scene.FindIndex(s => s.Id == id);
        return i >= 0 ? i : throw new ErroreMontaggio($"La scena «{id}» non c'è nel copione.");
    }

    protected static (int Scena, int Ripresa) IndiceRipresa(Progetto p, string id)
    {
        var scene = Del(p).Scene;
        for (var i = 0; i < scene.Count; i++)
            if (scene[i].Riprese.FindIndex(r => r.Id == id) is >= 0 and var k) return (i, k);
        throw new ErroreMontaggio(Scene.Riprese(p).Any(r => r.Id == id) ? $"«{id}» è un'alternativa: qui serve la ripresa principale." : $"La ripresa «{id}» non c'è nel copione.");
    }

    /// <summary>La principale che ha questa alternativa.</summary>
    protected static (Ripresa Principale, Alternativa Alternativa) DellAlternativa(Progetto p, string id)
    {
        foreach (var r in Del(p).Scene.SelectMany(s => s.Riprese))
            if (r.Alternative.Find(a => a.Ripresa.Id == id) is { } a) return (r, a);
        throw new ErroreMontaggio($"L'alternativa «{id}» non c'è nel copione.");
    }

    /// <summary>Cambia una ripresa, principale o alternativa.</summary>
    protected static Progetto Cambia(Progetto p, string id, Func<Ripresa, Ripresa> come)
    {
        if (Del(p).Scene.SelectMany(s => s.Riprese).FirstOrDefault(r => r.Alternative.Any(a => a.Ripresa.Id == id)) is { } principale)
            return Cambia(p, principale.Id, r => r with { Alternative = [.. r.Alternative.Select(a => a.Ripresa.Id == id ? a with { Ripresa = come(a.Ripresa) } : a)] });
        var (i, k) = IndiceRipresa(p, id);
        var s = Del(p).Scene[i];
        return Con(p, Del(p).Scene.SetItem(i, s with { Riprese = s.Riprese.SetItem(k, come(s.Riprese[k])) }));
    }

    /// <summary>La prima ripresa comincia sempre con la scena: un inizio rimasto da prima si toglie.</summary>
    protected static Progetto Con(Progetto p, ImmutableList<Scena> scene) => p with
    {
        Copione = Del(p) with { Scene = [.. scene.Select(s => s.Riprese is [{ Da: not null } prima, ..] ? s with { Riprese = s.Riprese.SetItem(0, prima with { Da = null }) } : s)] },
    };

    protected static bool HaInizi(Scena s) => s.Riprese.Any(r => r.Da is not null);

    /// <summary>Gli inizi di adesso diventano scelti: da qui in poi una ripresa si sposta senza muovere le altre.</summary>
    protected static Scena Fissa(Scena s, int da, int a)
    {
        var inizi = Scene.Inizi(s, da, a);
        return s with { Riprese = [.. s.Riprese.Select((r, k) => r with { Da = inizi[k] })] };
    }

    /// <summary>Una scena non scende sotto un secondo.</summary>
    protected static int Minimo(Progetto p) => p.Fps;

    protected static string Pulito(string s)
    {
        s = s.ReplaceLineEndings("\n").Trim();
        return s.Length <= LettereMassime ? s : throw new ErroreMontaggio($"È troppo lungo: al massimo {LettereMassime} lettere.");
    }

    protected static Ripresa Controlla(Progetto p, Ripresa r)
    {
        var m = r.Materiale is { } id ? p.Materiale(id) : null;
        if (m?.Tipo == TipoMateriale.Audio) throw new ErroreMontaggio($"«{m.NomeFile}» è un audio: in una ripresa va un'immagine o una clip.");
        if (m?.Tipo != TipoMateriale.Video && r.Inizio != 0) throw new ErroreMontaggio("Solo una clip può cominciare da un altro punto: qui c'è un'immagine.");
        if (r.Inizio < 0 || (m is not null && r.Inizio >= m.Fotogrammi(p.Fps))) throw new ErroreMontaggio($"«{m?.NomeFile}» dura {m?.Durata:0.##} secondi: deve cominciare prima della sua fine.");
        if (r.Movimento.Quanto is < 0 or > 1) throw new ErroreMontaggio("Il movimento va da 0 a 1 (0,15 = normale).");
        return r with { Nota = Pulito(r.Nota) };
    }
}

/// <summary>Divide la canzone in scene. Il lavoro già fatto non si butta senza dirlo.</summary>
/// <param name="TestoAStrofe">Il testo con le righe vuote fra le strofe; vuoto = si seguono le pause del canto.</param>
public sealed record ProponiCopione(string? TestoAStrofe = null, bool Rifai = false) : ComandoCopione
{
    public override string Descrizione => "Proponi le scene";

    public override Progetto Applica(Progetto p)
    {
        if (!Rifai && p.Copione is { Scene.Count: > 0 }) throw new ErroreMontaggio("C'è già un copione. Rifacendolo, le scene di adesso si perdono: serve il sì dell'utente.");
        if (Scene.Fine(p) < Minimo(p)) throw new ErroreMontaggio("Prima serve la musica nella linea Audio.");
        var scene = new List<Scena>();
        foreach (var (da, titolo) in Scene.Proponi(p, TestoAStrofe))
        {
            (p, var id) = NuovoId(p, "s");
            scene.Add(new Scena { Id = id, Da = da, Titolo = titolo });
        }
        return p with { Copione = (p.Copione ?? new Copione()) with { Scene = [.. scene] } };
    }
}

/// <summary>Il montaggio torna a non avere un copione.</summary>
public sealed record TogliCopione : ComandoCopione
{
    public override string Descrizione => "Togli il copione";
    public override Progetto Applica(Progetto p) => Del(p) is null ? p : p with { Copione = null };
}

public sealed record ScriviScheda(string Scheda) : ComandoCopione
{
    public override string Descrizione => "Scrivi la scheda del video";
    public override Progetto Applica(Progetto p) => p with { Copione = Del(p) with { Scheda = Pulito(Scheda) } };
}

/// <summary>Cambia solo quello che si indica.</summary>
public sealed record ModificaScena(string Id, string? Titolo = null, string? CosaSiVede = null) : ComandoCopione
{
    public override string Descrizione => "Scrivi una scena";

    public override Progetto Applica(Progetto p)
    {
        var i = Indice(p, Id);
        var s = Del(p).Scene[i];
        var titolo = Titolo is null ? s.Titolo : Pulito(Titolo).Replace('\n', ' ');
        if (titolo.Length > 80) throw new ErroreMontaggio("Il titolo di una scena è al massimo di 80 lettere.");
        return Con(p, Del(p).Scene.SetItem(i, s with { Titolo = titolo, CosaSiVede = CosaSiVede is null ? s.CosaSiVede : Pulito(CosaSiVede) }));
    }
}

/// <summary>Da quel punto comincia una scena nuova. Le riprese che cadevano dopo passano a lei.</summary>
public sealed record DividiScena(int Fotogramma) : ComandoCopione
{
    public override string Descrizione => "Dividi una scena";

    public override Progetto Applica(Progetto p)
    {
        var scene = Del(p).Scene;
        var tratti = Scene.Tratti(p);
        var i = tratti.ToList().FindIndex(t => Fotogramma >= t.Da && Fotogramma < t.A);
        if (i < 0) throw new ErroreMontaggio("In quel punto non c'è nessuna scena.");
        var (s, da, a) = tratti[i];
        if (Fotogramma - da < Minimo(p) || a - Fotogramma < Minimo(p)) throw new ErroreMontaggio("È troppo vicino al bordo: ogni scena deve durare almeno un secondo.");
        var n = s.Riprese.Count;
        var inizi = Scene.Inizi(s, da, a);
        var restano = Enumerable.Range(0, n).Count(k => k == 0 || inizi[k] < Fotogramma);
        (p, var id) = NuovoId(p, "s");
        return Con(p, scene.SetItem(i, s with { Riprese = s.Riprese.GetRange(0, restano) })
            .Insert(i + 1, new Scena { Id = id, Da = Fotogramma, Riprese = s.Riprese.GetRange(restano, n - restano) }));
    }
}

/// <summary>Una scena e quella dopo diventano una sola. Non si perde niente di quello che c'era scritto.</summary>
public sealed record UnisciScena(string Id) : ComandoCopione
{
    public override string Descrizione => "Unisci due scene";

    public override Progetto Applica(Progetto p)
    {
        var scene = Del(p).Scene;
        var i = Indice(p, Id);
        if (i + 1 >= scene.Count) throw new ErroreMontaggio("È l'ultima scena: dopo non c'è niente da unire.");
        var (s, dopo) = (scene[i], scene[i + 1]);
        if (s.Riprese.Count + dopo.Riprese.Count > RipreseMassime) throw new ErroreMontaggio($"Una scena ha al massimo {RipreseMassime} riprese.");
        if (HaInizi(s) || HaInizi(dopo))
        {
            // I tempi scelti con cura restano dove sono.
            var tratti = Scene.Tratti(p);
            (s, dopo) = (Fissa(s, tratti[i].Da, tratti[i].A), Fissa(dopo, tratti[i + 1].Da, tratti[i + 1].A));
        }
        return Con(p, scene.RemoveAt(i + 1).SetItem(i, s with
        {
            Titolo = s.Titolo == "" ? dopo.Titolo : s.Titolo,
            CosaSiVede = Pulito(string.Join("\n", new[] { s.CosaSiVede, dopo.CosaSiVede }.Where(x => x != ""))),
            Riprese = s.Riprese.AddRange(dopo.Riprese),
        }));
    }
}

/// <summary>Sposta il punto in cui una scena comincia. Cambiano solo lei e quella prima.</summary>
public sealed record ConfineScena(string Id, int Da) : ComandoCopione
{
    public override string Descrizione => "Sposta il confine di una scena";

    public override Progetto Applica(Progetto p)
    {
        var scene = Del(p).Scene;
        var i = Indice(p, Id);
        if (i == 0) throw new ErroreMontaggio("La prima scena comincia sempre all'inizio.");
        // Una scena rimasta oltre la fine della musica si può riportare dentro: conta la fine, non dove stava.
        var limite = i + 1 < scene.Count ? Math.Min(scene[i + 1].Da, Scene.Fine(p)) : Scene.Fine(p);
        if (Da - scene[i - 1].Da < Minimo(p) || limite - Da < Minimo(p)) throw new ErroreMontaggio("Così una delle due scene durerebbe meno di un secondo.");
        return Con(p, scene.SetItem(i, scene[i] with { Da = Da }));
    }
}

/// <summary>Due scene si scambiano il posto nella storia. I tempi restano legati alla musica.</summary>
public sealed record ScambiaScene(string Id, string Altra) : ComandoCopione
{
    public override string Descrizione => "Scambia due scene";

    public override Progetto Applica(Progetto p)
    {
        var scene = Del(p).Scene;
        int i = Indice(p, Id), k = Indice(p, Altra);
        if (i == k) throw new ErroreMontaggio("Servono due scene diverse.");
        var tratti = Scene.Tratti(p);
        return Con(p, scene.SetItem(i, Porta(k, i)).SetItem(k, Porta(i, k)));

        // Nel posto nuovo la musica è un'altra: degli inizi scelti restano le proporzioni.
        Scena Porta(int da, int a)
        {
            var (s, vecchio, nuovo) = (scene[da], tratti[da], tratti[a]);
            int Sposta(int f) => nuovo.Da + (int)((long)(f - vecchio.Da) * (nuovo.A - nuovo.Da) / Math.Max(1, vecchio.A - vecchio.Da));
            return s with { Da = scene[a].Da, Riprese = [.. s.Riprese.Select(r => r.Da is { } f ? r with { Da = Sposta(f) } : r)] };
        }
    }
}

/// <summary>Aggiunge una ripresa a una scena. Prima riempie quella che aspettava ancora il key frame.</summary>
public sealed record MettiRipresa(string Scena, string? Materiale = null, string? Nota = null, Movimento? Movimento = null, int? Inizio = null) : ComandoCopione
{
    public override string Descrizione => Materiale is null ? "Aggiungi una ripresa" : "Metti un key frame";

    public override Progetto Applica(Progetto p)
    {
        var i = Indice(p, Scena);
        var s = Del(p).Scene[i];
        if (Materiale is not null && s.Riprese.Find(r => r.Materiale is null) is { } vuota) return new ModificaRipresa(vuota.Id, Materiale, Nota, Movimento, Inizio).Applica(p);
        if (s.Riprese.Count >= RipreseMassime) throw new ErroreMontaggio($"Una scena ha al massimo {RipreseMassime} riprese.");
        (p, var id) = NuovoId(p, "r");
        var nuova = Controlla(p, new Ripresa { Id = id, Materiale = Materiale, Nota = Nota ?? "", Movimento = Movimento ?? new Movimento(), Inizio = Inizio ?? 0 });
        return Con(p, Del(p).Scene.SetItem(i, s with { Riprese = s.Riprese.Add(nuova) }));
    }
}

/// <summary>Immagini e clip lasciate su una scena: si importano e diventano le sue riprese, in un passo solo.</summary>
/// <param name="Ripresa">Se c'è, il primo file prende il posto di quella di questa ripresa.</param>
public sealed record MettiKeyFrame(string Scena, IReadOnlyList<Materiale> File, string? Ripresa = null) : ComandoCopione
{
    public override string Descrizione => File.Count == 1 ? "Metti un key frame" : $"Metti {File.Count} key frame";

    public override Progetto Applica(Progetto p)
    {
        p = new ImportaMateriali(File).Applica(p);
        for (var i = 0; i < File.Count; i++)
        {
            var m = ImportaMateriali.Trova(p, File[i].Percorso)!.Id;
            p = i == 0 && Ripresa is not null ? new ModificaRipresa(Ripresa, m).Applica(p) : new MettiRipresa(Scena, m).Applica(p);
        }
        return p;
    }
}

/// <summary>Cambia solo quello che si indica. Una clip nuova si legge dall'inizio, se non si dice altro.</summary>
public sealed record ModificaRipresa(string Id, string? Materiale = null, string? Nota = null, Movimento? Movimento = null, int? Inizio = null) : ComandoCopione
{
    public override string Descrizione => Materiale is null ? "Modifica una ripresa" : "Metti un key frame";

    public override Progetto Applica(Progetto p) => Cambia(p, Id, r =>
    {
        // Una clip si muove già da sola: la camera pensata per l'immagine di prima si ferma.
        var ferma = Materiale is not null && Movimento is null && p.Materiale(Materiale).Tipo == TipoMateriale.Video && (r.Materiale is null || p.Materiale(r.Materiale).Tipo == TipoMateriale.Immagine);
        return Controlla(p, r with
        {
            Materiale = Materiale ?? r.Materiale,
            Nota = Nota ?? r.Nota,
            Movimento = ferma ? new Movimento() : Movimento ?? r.Movimento,
            Inizio = Inizio ?? (Materiale is null || Materiale == r.Materiale ? r.Inizio : 0),
            Andatura = Materiale is null || Materiale == r.Materiale ? r.Andatura : new Andatura(),
            Still = Materiale is null || Materiale == r.Materiale ? r.Still : null,
        });
    });
}

/// <summary>Toglie una ripresa, con le sue alternative. Se è un'alternativa, solo lei.</summary>
public sealed record TogliRipresa(string Id) : ComandoCopione
{
    public override string Descrizione => "Togli una ripresa";

    public override Progetto Applica(Progetto p)
    {
        if (Del(p).Scene.SelectMany(s => s.Riprese).FirstOrDefault(r => r.Alternative.Any(a => a.Ripresa.Id == Id)) is { } principale)
            return Cambia(p, principale.Id, r => r with { Alternative = r.Alternative.RemoveAll(a => a.Ripresa.Id == Id) });
        var (i, k) = IndiceRipresa(p, Id);
        var s = Del(p).Scene[i];
        return Con(p, Del(p).Scene.SetItem(i, s with { Riprese = s.Riprese.RemoveAt(k) }));
    }
}

// ───────────── Alternative ─────────────

/// <summary>Un'altra versione di una ripresa. Se su quella traccia ce n'è già una, cambia quella.</summary>
/// <param name="Ripresa">La principale.</param>
/// <param name="Traccia">Da 1 a 3; vuoto = la prima libera.</param>
public sealed record MettiAlternativa(string Ripresa, string? Materiale = null, int? Traccia = null, string? Nota = null, Movimento? Movimento = null, int? Inizio = null) : ComandoCopione
{
    public override string Descrizione => "Metti un'alternativa";

    public override Progetto Applica(Progetto p)
    {
        var (i, k) = IndiceRipresa(p, Ripresa);
        var r = Del(p).Scene[i].Riprese[k];
        if (Traccia is < 1 or > Alternativa.Tracce) throw new ErroreMontaggio($"Le tracce alternative vanno da 1 a {Alternativa.Tracce}.");
        if (r.Alternative.Find(a => a.Traccia == Traccia) is { } gia) return new ModificaRipresa(gia.Ripresa.Id, Materiale, Nota, Movimento, Inizio).Applica(p);
        var traccia = Traccia ?? Enumerable.Range(1, Alternativa.Tracce).FirstOrDefault(t => r.Alternative.All(a => a.Traccia != t));
        if (traccia == 0) throw new ErroreMontaggio($"Questa ripresa ha già {Alternativa.Tracce} alternative: prima se ne toglie una.");
        if (Materiale is null && string.IsNullOrWhiteSpace(Nota)) throw new ErroreMontaggio("Un'alternativa ha bisogno di un'immagine, di una clip o di una nota.");
        (p, var id) = NuovoId(p, "r");
        var nuova = new Alternativa { Traccia = traccia, Ripresa = Controlla(p, new Ripresa { Id = id, Materiale = Materiale, Nota = Nota ?? "", Movimento = Movimento ?? new Movimento(), Inizio = Inizio ?? 0 }) };
        return Cambia(p, Ripresa, x => x with { Alternative = [.. x.Alternative.Add(nuova).OrderBy(a => a.Traccia)] });
    }
}

/// <summary>File lasciati come alternative: si importano e vanno sulla traccia indicata, poi su quelle libere. Un passo solo.</summary>
public sealed record ImportaAlternative(string Ripresa, IReadOnlyList<Materiale> File, int? Traccia = null) : ComandoCopione
{
    public override string Descrizione => File.Count == 1 ? "Metti un'alternativa" : $"Metti {File.Count} alternative";

    public override Progetto Applica(Progetto p)
    {
        p = new ImportaMateriali(File).Applica(p);
        for (var i = 0; i < File.Count; i++) p = new MettiAlternativa(Ripresa, ImportaMateriali.Trova(p, File[i].Percorso)!.Id, i == 0 ? Traccia : null).Applica(p);
        return p;
    }
}

/// <summary>La casella: nello storyboard si guarda l'alternativa al posto della principale. Accenderne una spegne le altre della stessa ripresa.</summary>
public sealed record AccendiAlternativa(string Id, bool Accesa = true) : ComandoCopione
{
    public override string Descrizione => Accesa ? "Guarda un'alternativa" : "Guarda la principale";

    public override Progetto Applica(Progetto p)
    {
        var (principale, _) = DellAlternativa(p, Id);
        return Cambia(p, principale.Id, r => r with { Alternative = [.. r.Alternative.Select(a => a with { Accesa = a.Ripresa.Id == Id ? Accesa : a.Accesa && !Accesa })] });
    }
}

/// <summary>
/// L'alternativa diventa la principale, e la principale prende il suo posto. Non si perde niente.
/// Gli id restano ai posti, non ai contenuti. Le caselle si spengono: si guarda la nuova principale.
/// </summary>
public sealed record ScambiaAlternativa(string Id) : ComandoCopione
{
    public override string Descrizione => "Scambia con la principale";

    public override Progetto Applica(Progetto p)
    {
        var (principale, alternativa) = DellAlternativa(p, Id);
        static Ripresa Contenuto(Ripresa posto, Ripresa di) => posto with { Materiale = di.Materiale, Inizio = di.Inizio, Nota = di.Nota, Movimento = di.Movimento, Andatura = di.Andatura, Still = di.Still };
        // Una principale ancora vuota non diventa un'alternativa vuota.
        var vuota = principale.Materiale is null && principale.Nota == "";
        return Cambia(p, principale.Id, r => Contenuto(r, alternativa.Ripresa) with
        {
            Alternative = [.. r.Alternative.Where(a => !vuota || a.Ripresa.Id != Id).Select(a => a with { Accesa = false, Ripresa = a.Ripresa.Id == Id ? Contenuto(a.Ripresa, principale) : a.Ripresa })],
        });
    }
}

/// <summary>Cosa fare con le alternative accese quando si monta: nella linea Video vanno solo le principali.</summary>
public enum ConAccese { Fermati, Scambia, Principali }

// ───────────── Confini fra le riprese ─────────────

/// <summary>Sposta il punto della canzone in cui comincia una ripresa. Cambiano solo lei e quella prima.</summary>
/// <param name="ATempo">
/// Falso: la clip parte dal nuovo punto, quindi si sposta con il confine. Vero: la clip resta a tempo con la musica,
/// e il confine ne scopre di più o di meno.
/// </param>
public sealed record ConfineRipresa(string Id, int Da, bool ATempo = false) : ComandoCopione
{
    public override string Descrizione => "Sposta il confine di una ripresa";

    /// <summary>Una ripresa non scende sotto mezzo secondo.</summary>
    private static int MezzoSecondo(Progetto p) => Math.Max(1, p.Fps / 2);

    /// <summary>Dove comincia adesso, e fin dove si può spostare. Nullo se è la prima della scena, o se non si vede.</summary>
    public static (int Da, int Primo, int Ultimo)? Limiti(Progetto p, string id)
    {
        foreach (var (s, da, a) in Scene.Tratti(p))
        {
            var k = s.Riprese.FindIndex(r => r.Id == id);
            if (k < 0) continue;
            var inizi = Scene.Inizi(s, da, a);
            return k == 0 || a <= da ? null : (inizi[k], inizi[k - 1] + MezzoSecondo(p), inizi[k + 1] - MezzoSecondo(p));
        }
        return null;
    }

    public override Progetto Applica(Progetto p)
    {
        var (i, k) = IndiceRipresa(p, Id);
        if (k == 0) throw new ErroreMontaggio("La prima ripresa comincia con la scena: si sposta il confine della scena.");
        if (Limiti(p, Id) is not { } limiti) throw new ErroreMontaggio("Questa scena è oltre la fine della musica.");
        if (Da < limiti.Primo || Da > limiti.Ultimo) throw new ErroreMontaggio("Così una delle due riprese durerebbe meno di mezzo secondo.");
        var (s, da, a) = Scene.Tratti(p)[i];
        s = Fissa(s, da, a);
        var r = s.Riprese[k] with { Da = Da };
        if (ATempo)
        {
            var vista = r.Accesa()?.Ripresa ?? r;
            if (Slitta(vista, false) is null) throw new ErroreMontaggio("La clip non ha altre immagini da quella parte: non può restare a tempo.");
            r = Slitta(r, true)! with { Alternative = [.. r.Alternative.Select(x => x with { Ripresa = Slitta(x.Ripresa, true)! })] };
        }
        return Con(p, Del(p).Scene.SetItem(i, s with { Riprese = s.Riprese.SetItem(k, r) }));

        // Le versioni che non si guardano vanno fin dove possono.
        Ripresa? Slitta(Ripresa x, bool comunque)
        {
            if (x.Materiale is not { } id || p.Materiale(id) is not { Tipo: TipoMateriale.Video } m) return x;
            var nuovo = x.Inizio + x.Andatura.Verso * (int)Math.Round((Da - limiti.Da) * x.Andatura.Velocita);
            var giusto = Math.Clamp(nuovo, 0, m.Fotogrammi(p.Fps) - 1);
            return comunque || nuovo == giusto ? x with { Inizio = giusto } : null;
        }
    }
}

/// <summary>Le riprese della scena tornano a durare tutte uguali.</summary>
public sealed record RipreseUguali(string Scena) : ComandoCopione
{
    public override string Descrizione => "Riprese in parti uguali";

    public override Progetto Applica(Progetto p)
    {
        var i = Indice(p, Scena);
        var s = Del(p).Scene[i];
        return Con(p, Del(p).Scene.SetItem(i, s with { Riprese = [.. s.Riprese.Select(r => r with { Da = null })] }));
    }
}

/// <summary>I testi servono al copione ma nel video non si vedono.</summary>
public sealed record TestiSoloGuida(bool Guida) : Comando
{
    public override string Descrizione => Guida ? "Testi solo come guida" : "Testi di nuovo nel video";
    public override Progetto Applica(Progetto p) => p with { TestiGuida = Guida };
}

/// <summary>«Metti nel montaggio»: i key frame diventano la linea Video, ognuno al suo tempo.</summary>
/// <param name="Dissolvenza">Quanto durano i passaggi delle riprese che non ne hanno uno loro; vuoto = come tutto il video.</param>
public sealed record MontaStoryboard(int? Dissolvenza = null, bool Sostituisci = false, ConAccese Accese = ConAccese.Fermati) : ComandoCopione
{
    public override string Descrizione => "Metti lo storyboard nel montaggio";

    public override Progetto Applica(Progetto p)
    {
        _ = Del(p);
        if (Dissolvenza < 0) throw new ErroreMontaggio("La dissolvenza non può essere negativa.");
        var accese = Storyboard.Quadri(p).Where(q => q.Ripresa?.Accesa() is not null).Select(q => (q.Nome, q.Ripresa!.Accesa()!.Ripresa.Id)).ToList();
        if (accese.Count > 0 && Accese == ConAccese.Fermati)
            throw new ErroreMontaggio($"Si guarda un'alternativa in {string.Join(", ", accese.Select(x => $"{x.Nome} ({x.Id})"))}, ma nel montaggio vanno le principali. Chiedi all'utente: prima lo scambio, o si usano le principali?");
        if (Accese == ConAccese.Scambia) foreach (var (_, id) in accese) p = new ScambiaAlternativa(id).Applica(p);
        if (Storyboard.Mancanti(p) is { Count: > 0 } vuote)
            throw new ErroreMontaggio($"Manca il key frame in {(vuote.Count == 1 ? "questa scena" : "queste scene")}: {string.Join(", ", vuote.Select(x => $"{x.Numero} ({x.Scena.Id}{(x.Scena.Titolo == "" ? "" : ", " + x.Scena.Titolo)})"))}.");
        if (p.Video.Count > 0 && !Sostituisci) throw new ErroreMontaggio("Nella linea Video ci sono già delle clip: per sostituirle serve il sì dell'utente.");
        var clip = Storyboard.Clip(p, Dissolvenza);
        if (clip.Count == 0) throw new ErroreMontaggio("Il copione non ha scene da montare.");
        var nuove = new List<ClipVideo>();
        foreach (var c in clip)
        {
            (p, var id) = NuovoId(p, "v");
            nuove.Add(Controlla(p, c with { Id = id }));
        }
        return p with { Video = [.. nuove] };
    }
}
