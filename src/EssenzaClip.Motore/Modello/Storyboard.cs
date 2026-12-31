using System.Collections.Immutable;

namespace EssenzaClip.Motore.Modello;

/// <summary>
/// Il copione da guardare: un montaggio calcolato, con i key frame al posto del video. Non si salva mai.
/// Lo disegna lo stesso compositore del video vero.
/// </summary>
public static class Storyboard
{
    private const string Fondo = "cartello";
    private const int LettereMassime = 260;

    private static string FileFondo => Path.Combine(AppContext.BaseDirectory, "risorse", "cartello.png");

    /// <summary>Una ripresa al suo posto. Ripresa nulla = la scena non ne ha ancora.</summary>
    public sealed record Quadro(Scena Scena, int Numero, string Nome, Ripresa? Ripresa, int Da, int Durata)
    {
        /// <summary>È il posto di questa ripresa, che sia la principale o una sua alternativa.</summary>
        public bool Ha(string id) => Ripresa is { } r && (r.Id == id || r.Alternative.Any(a => a.Ripresa.Id == id));
    }

    /// <summary>Le riprese in fila, con il loro tempo. Una scena senza riprese vale come una da fare.</summary>
    public static IReadOnlyList<Quadro> Quadri(Progetto p)
    {
        var uscita = new List<Quadro>();
        var tratti = Scene.Tratti(p);
        for (var i = 0; i < tratti.Count; i++)
        {
            var (s, da, a) = tratti[i];
            if (a <= da) continue;
            var n = Math.Max(1, s.Riprese.Count);
            var inizi = Scene.Inizi(s, da, a);
            for (var k = 0; k < n; k++)
            {
                int inizio = inizi[k], fine = inizi[k + 1];
                if (fine > inizio) uscita.Add(new Quadro(s, i + 1, Nome(i, k, n), k < s.Riprese.Count ? s.Riprese[k] : null, inizio, fine - inizio));
            }
        }
        return uscita;
    }

    /// <summary>Come l'utente e Claude chiamano una ripresa: «7», oppure «5a» e «5b» se la scena ne ha più di una.</summary>
    public static string Nome(int scena, int ripresa, int quante) => $"{scena + 1}{(quante > 1 ? ((char)('a' + ripresa)).ToString() : "")}";

    /// <summary>Il nome della ripresa che si vede in quel fotogramma.</summary>
    public static string NomeA(Progetto p, int fotogramma) => Quadri(p).LastOrDefault(q => q.Da <= fotogramma) is { } q ? NomeVisto(q) : "";

    /// <summary>Con l'alternativa, se è lei che si guarda.</summary>
    private static string NomeVisto(Quadro q) => q.Nome + (q.Ripresa?.Accesa() is { } a ? $", alternativa {a.Traccia}" : "");

    /// <summary>Le scene, fra quelle che si vedono, a cui manca almeno un key frame.</summary>
    public static IReadOnlyList<(int Numero, Scena Scena)> Mancanti(Progetto p) =>
        Quadri(p).Where(q => q.Ripresa?.Materiale is null).Select(q => (q.Numero, q.Scena)).Distinct().ToList();

    /// <summary>Per quanti fotogrammi la clip è già finita e resta ferma sull'ultimo. Zero = riempie il suo spazio.</summary>
    public static int Ferma(Progetto p, Quadro q) => Ferma(p, q.Ripresa, q.Durata);

    public static int Ferma(Progetto p, Ripresa? ripresa, int durata) =>
        ripresa is { Materiale: { } id } r ? p.Materiale(id) is { Tipo: TipoMateriale.Video } m ? Math.Max(0, durata - r.Andatura.Mossi(r.Inizio, m.Fotogrammi(p.Fps))) : 0 : 0;

    /// <summary>Le clip più corte del loro spazio, dette a parole.</summary>
    public static IEnumerable<string> Avvisi(Progetto p) => Quadri(p).Where(q => q.Ripresa is not null)
        .SelectMany(q => q.Ripresa!.Alternative.Select(a => (Nome: $"{q.Nome}, alternativa {a.Traccia}", a.Ripresa, q.Durata)).Prepend((q.Nome, q.Ripresa, q.Durata)))
        .Select(x => (x.Nome, x.Ripresa.Id, Ferma: Ferma(p, x.Ripresa, x.Durata))).Where(x => x.Ferma > 0)
        .Select(x => $"ripresa {x.Nome} ({x.Id}): la clip finisce prima e resta ferma negli ultimi {p.Secondi(x.Ferma):0.#} secondi");

    /// <summary>Lo storyboard: ogni ripresa comincia sul punto giusto, con i passaggi scelti, e un cartello dove manca l'immagine. Le alternative accese prendono il posto delle principali.</summary>
    /// <param name="etichette">In alto a sinistra il numero della ripresa e il suo tempo, per poterne parlare.</param>
    public static Progetto Calcola(Progetto p, bool etichette = true)
    {
        var quadri = Quadri(p);
        if (quadri.Count == 0) throw new ErroreMontaggio(p.Copione is null ? "Questo montaggio non ha ancora un copione." : "Il copione non ha scene da mostrare: serve la musica.");
        var video = new List<ClipVideo>();
        var cartelli = new List<ClipTesto>();
        foreach (var (i, principale) in quadri.Index())
        {
            var q = principale with { Ripresa = principale.Ripresa?.Accesa() is { } accesa
                ? accesa.Ripresa with { Transizione = principale.Ripresa.Transizione } : principale.Ripresa };
            video.Add(Clip(p, $"storyboard{video.Count}", q, q.Durata + Entra(p, quadri, i + 1), Entra(p, quadri, i)));
            if (q.Ripresa?.Materiale is null) cartelli.AddRange(Cartello(q, cartelli.Count));
            if (etichette) cartelli.Add(Etichetta(p, principale));
        }
        return p with
        {
            Video = [.. video], DalNero = 0, AlNero = 0, TestiGuida = false, Segnaposti = true,
            Testi = (p.TestiGuida ? [] : p.Testi).AddRange(cartelli),
            Materiali = video.All(c => c.Materiale != Fondo) ? p.Materiali : p.Materiali.Add(new Materiale { Id = Fondo, Tipo = TipoMateriale.Immagine, Percorso = FileFondo, Larghezza = 64, Altezza = 64 }),
        };
    }

    /// <summary>
    /// Immagini e clip delle riprese come clip vere. Ognuna si allunga della dissolvenza che la segue:
    /// così ogni scena comincia sul suo punto della musica, e la durata totale non cambia.
    /// </summary>
    internal static IReadOnlyList<ClipVideo> Clip(Progetto p, int? dissolvenza = null)
    {
        var q = Quadri(p);
        return q.Select((x, i) => Clip(p, "", x, x.Durata + Entra(p, q, i + 1, dissolvenza), Entra(p, q, i, dissolvenza))).ToList();
    }

    /// <summary>Quanto dura davvero il passaggio all'inizio di un quadro. Mai tanto da toccare quello dopo.</summary>
    /// <param name="solita">Per chi non ne ha uno suo; vuoto = quella di tutto il video.</param>
    public static int Entra(Progetto p, IReadOnlyList<Quadro> q, int i, int? solita = null) =>
        i <= 0 || i >= q.Count ? 0 : Math.Min(q[i].Ripresa?.Dissolvenza ?? solita ?? p.DissolvenzaNuove, Math.Min(q[i - 1].Durata, q[i].Durata / 2));

    private static ClipVideo Clip(Progetto p, string id, Quadro q, int durata, int dissolvenza)
    {
        if (q.Ripresa is not { Materiale: { } materiale } r) return new() { Id = id, Materiale = Fondo, Durata = durata, Dissolvenza = dissolvenza, Transizione = q.Ripresa?.Transizione ?? p.TransizioneNuove };
        var m = p.Materiale(materiale);
        var video = m.Tipo == TipoMateriale.Video;
        return new()
        {
            Id = id, Materiale = materiale, Durata = durata, Dissolvenza = dissolvenza, Transizione = r.Transizione ?? p.TransizioneNuove, Movimento = r.Movimento,
            // Si sente solo la canzone: l'audio delle clip generate non serve.
            Inizio = video ? r.Inizio : 0, Muta = video, FermaInFondo = video && !r.Andatura.Basta(r.Inizio, durata, m.Fotogrammi(p.Fps)),
            Velocita = r.Andatura.Velocita, AlContrario = r.Andatura.AlContrario, Accelerazione = r.Andatura.Accelerazione, Still = r.Still,
        };
    }

    private static ClipTesto Etichetta(Progetto p, Quadro q)
    {
        string Ora(int f) => $"{(int)p.Secondi(f) / 60}:{(int)p.Secondi(f) % 60:00}";
        return new ClipTesto
        {
            Id = "etichetta" + q.Nome, Testo = $"{NomeVisto(q)}   {Ora(q.Da)}–{Ora(q.Da + q.Durata)}", Da = q.Da, Durata = q.Durata, Stile = Fondo,
            Aspetto = new Aspetto
            {
                Carattere = "Segoe UI", Peso = Peso.Grassetto, Grandezza = 0.05, Colore = "#E0A83A", Allinea = Allinea.Sinistra, Ancora = Ancora.Alto, X = 0.03, Y = 0.035,
                Sostegno = Sostegno.Fascia, Comparsa = Comparsa.Niente, Entrata = 0, Uscita = 0,
            },
        };
    }

    private static IEnumerable<ClipTesto> Cartello(Quadro q, int numero)
    {
        var s = q.Scena;
        var descrizione = string.Join("\n", new[] { s.CosaSiVede, q.Ripresa?.Nota ?? "" }.Where(x => x != ""));
        if (descrizione.Length > LettereMassime) descrizione = descrizione[..LettereMassime].TrimEnd() + "…";
        var base_ = new Aspetto { Carattere = "Segoe UI", Sostegno = Sostegno.Niente, Comparsa = Comparsa.Niente, Entrata = 0, Uscita = 0 };
        yield return new ClipTesto
        {
            Id = $"cartello{numero}", Testo = $"{q.Numero}{(s.Titolo == "" ? "" : " · " + s.Titolo)}", Da = q.Da, Durata = q.Durata, Stile = Fondo,
            Aspetto = base_ with { Grandezza = 0.065, Colore = "#E0A83A", Y = 0.2, Ancora = Ancora.Alto },
        };
        yield return new ClipTesto
        {
            Id = $"cartello{numero + 1}", Testo = descrizione == "" ? "Cosa si vede? Da scrivere" : descrizione, Da = q.Da, Durata = q.Durata, Stile = Fondo,
            Aspetto = base_ with { Grandezza = 0.045, Colore = descrizione == "" ? "#9A948A" : "#F0EBE0", Y = 0.34, Ancora = Ancora.Alto, Larghezza = 0.74, Interlinea = 1.4 },
        };
    }
}
