using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EssenzaClip.Motore.Modello;

/// <summary>La storia del video: una scheda che vale per tutto e le scene, in ordine di tempo.</summary>
public sealed record Copione
{
    /// <summary>Personaggi, stile, luci, colori: quello che resta uguale in ogni scena.</summary>
    public string Scheda { get; init; } = "";
    public ImmutableList<Scena> Scene { get; init; } = [];
}

/// <summary>
/// Un pezzo della storia. Si scrive solo dove comincia: finisce dove comincia la prossima, o con la musica.
/// Così non possono esistere buchi né scene sovrapposte.
/// </summary>
public sealed record Scena
{
    public required string Id { get; init; }
    public int Da { get; init; }
    public string Titolo { get; init; } = "";
    public string CosaSiVede { get; init; } = "";
    /// <summary>Si dividono il tempo della scena in parti uguali, tranne dove è scritto un inizio.</summary>
    public ImmutableList<Ripresa> Riprese { get; init; } = [];
}

public sealed record Ripresa
{
    public required string Id { get; init; }
    /// <summary>
    /// Il fotogramma della canzone in cui comincia, se è stato scelto. È legato alla musica: se il bordo della scena si sposta, resta lì.
    /// La prima ripresa comincia sempre con la scena.
    /// </summary>
    public int? Da { get; init; }
    /// <summary>L'immagine o la clip; vuoto = ancora da fare.</summary>
    public string? Materiale { get; init; }
    /// <summary>Da che fotogramma si comincia a leggere la clip. Per le immagini è sempre zero.</summary>
    public int Inizio { get; init; }
    /// <summary>Velocità, verso e accelerazione. Solo per le clip.</summary>
    public Andatura Andatura { get; init; } = new();
    public SuperStill? Still { get; init; }
    public string Nota { get; init; } = "";
    public Movimento Movimento { get; init; } = new();
    /// <summary>Come si arriva a questa ripresa da quella prima, e in quanti fotogrammi. Vuoti = come tutto il video. Valgono per il posto, anche se si guarda un'alternativa.</summary>
    public Transizione? Transizione { get; init; }
    public int? Dissolvenza { get; init; }
    /// <summary>Altre versioni da confrontare, in ordine di traccia. Hanno lo stesso tempo di questa.</summary>
    public ImmutableList<Alternativa> Alternative { get; init; } = [];

    /// <summary>Quella che si guarda nello storyboard al posto di questa.</summary>
    public Alternativa? Accesa() => Alternative.Find(a => a.Accesa);
}

/// <summary>Un'altra versione di una ripresa. È una ripresa anche lei, con il suo id: si cambia con gli stessi comandi.</summary>
public sealed record Alternativa
{
    public const int Tracce = 3;
    /// <summary>Su quale traccia sta: da 1 a 3.</summary>
    public required int Traccia { get; init; }
    /// <summary>Nello storyboard si vede al posto della principale. Al massimo una per ripresa.</summary>
    public bool Accesa { get; init; }
    public required Ripresa Ripresa { get; init; }
}

/// <summary>I conti sulle scene: dove finiscono, quali versi ci cadono, come si trovano da sole.</summary>
public static partial class Scene
{
    private const double Pausa = 2, ScenaMinima = 5, SenzaVoce = 8, IntroMinima = 3;

    /// <summary>Dove finisce il copione: con la musica; senza musica, con quello che c'è.</summary>
    public static int Fine(Progetto p) => p.Audio.Count > 0 ? p.Audio.Max(a => a.Da + a.Durata) : new LineaTempo(p).Durata;

    /// <summary>Ogni scena con il suo posto. Quelle oltre la fine della musica hanno durata zero.</summary>
    public static IReadOnlyList<(Scena Scena, int Da, int A)> Tratti(Progetto p)
    {
        if (p.Copione is not { } c) return [];
        var fine = Fine(p);
        return c.Scene.Select((s, i) => (s, Math.Min(s.Da, fine), Math.Min(i + 1 < c.Scene.Count ? c.Scene[i + 1].Da : fine, fine))).ToList();
    }

    /// <summary>
    /// Dove comincia ogni ripresa di una scena, e in fondo dove finisce l'ultima. Fra due inizi scelti il tempo si divide in parti uguali.
    /// Un inizio che non sta più dentro la scena, o fuori ordine, non conta.
    /// </summary>
    public static int[] Inizi(Scena s, int da, int a)
    {
        var n = Math.Max(1, s.Riprese.Count);
        var inizi = new int[n + 1];
        (inizi[0], inizi[n]) = (da, a);
        var ultimo = 0;
        for (var k = 1; k <= n; k++)
        {
            if (k < n)
            {
                if (s.Riprese[k].Da is not { } scelto || scelto - inizi[ultimo] < k - ultimo || a - scelto < n - k) continue;
                inizi[k] = scelto;
            }
            for (var j = ultimo + 1; j < k; j++) inizi[j] = inizi[ultimo] + (int)((long)(inizi[k] - inizi[ultimo]) * (j - ultimo) / (k - ultimo));
            ultimo = k;
        }
        return inizi;
    }

    /// <summary>Tutte le riprese del copione, anche le alternative.</summary>
    public static IEnumerable<Ripresa> Riprese(Progetto p) =>
        p.Copione?.Scene.SelectMany(s => s.Riprese).SelectMany(r => r.Alternative.Select(a => a.Ripresa).Prepend(r)) ?? [];

    /// <summary>La ripresa principale con questo id, o quella che ha questa alternativa.</summary>
    public static Ripresa? Principale(Progetto p, string id) =>
        p.Copione?.Scene.SelectMany(s => s.Riprese).FirstOrDefault(r => r.Id == id || r.Alternative.Any(a => a.Ripresa.Id == id));

    /// <summary>I versi che cominciano in questo pezzo, senza le traduzioni.</summary>
    public static IReadOnlyList<ClipTesto> Versi(Progetto p, int da, int a) => Cantati(p).Where(t => t.Da >= da && t.Da < a).ToList();

    private static IEnumerable<ClipTesto> Cantati(Progetto p) => p.Testi.Where(t => !StiliTesto.Uguali(t.Stile, StiliTesto.Traduzione)).OrderBy(t => t.Da);

    // ───────────── La prima proposta ─────────────

    /// <summary>
    /// Dove tagliare. Con un testo diviso in strofe si seguono quelle; altrimenti le pause del canto.
    /// I pezzi lunghi senza voce diventano scene.
    /// </summary>
    public static IReadOnlyList<(int Da, string Titolo)> Proponi(Progetto p, string? testoAStrofe = null)
    {
        var fine = Fine(p);
        var versi = Cantati(p).Where(t => t.Da < fine).ToList();
        if (versi.Count == 0) return [(0, "")];

        var finiti = FineDelCanto(p, versi);
        var inizi = string.IsNullOrWhiteSpace(testoAStrofe) ? DallePause(p, versi, finiti) : DalleStrofe(versi, testoAStrofe);
        if (inizi[0].Verso != 0) inizi.Insert(0, (0, ""));

        var scene = new List<(int Da, string Titolo)>();
        if (versi[0].Da >= p.Fotogrammi(IntroMinima)) scene.Add((0, "Introduzione"));
        foreach (var (verso, titolo) in inizi)
        {
            // Prima di questa strofa la musica suona da sola: è una scena anche quella.
            if (verso > 0 && versi[verso].Da - finiti[verso - 1] >= p.Fotogrammi(SenzaVoce)) scene.Add((finiti[verso - 1], "Strumentale"));
            var da = scene.Count == 0 ? 0 : versi[verso].Da;
            if (scene.Count == 0 || da > scene[^1].Da) scene.Add((da, titolo));
        }
        if (fine - finiti[^1] >= p.Fotogrammi(SenzaVoce)) scene.Add((finiti[^1], "Finale"));
        return scene;
    }

    /// <summary>
    /// In un .lrc ogni verso dura fino al prossimo, e la pausa non si vede. Si stima dal passo della canzone:
    /// quanto tempo prende di solito una lettera.
    /// </summary>
    private static int[] FineDelCanto(Progetto p, List<ClipTesto> versi)
    {
        static double Peso(ClipTesto t) => 6.0 + t.InBreve.Length;
        var passi = versi.Zip(versi.Skip(1), (a, b) => (b.Da - a.Da) / Peso(a)).Order().ToList();
        var passo = passi.Count == 0 ? p.Fps / 10.0 : passi[passi.Count / 2];
        return versi.Select(t => Math.Min(t.A, t.Da + Math.Max(1, (int)Math.Round(Peso(t) * passo)))).ToArray();
    }

    private static List<(int Verso, string Titolo)> DallePause(Progetto p, List<ClipTesto> versi, int[] finiti)
    {
        var inizi = new List<(int, string)> { (0, "") };
        var ultimo = 0;
        for (var i = 1; i < versi.Count; i++)
        {
            if (versi[i].Da - finiti[i - 1] < p.Fotogrammi(Pausa) || versi[i].Da - versi[ultimo].Da < p.Fotogrammi(ScenaMinima)) continue;
            inizi.Add((i, ""));
            ultimo = i;
        }
        return inizi;
    }

    /// <summary>Ogni strofa del testo si cerca fra i versi messi sul video, andando sempre avanti.</summary>
    private static List<(int Verso, string Titolo)> DalleStrofe(List<ClipTesto> versi, string testo)
    {
        var chiavi = versi.Select(v => Chiave(v.Testo)).ToList();
        var inizi = new List<(int, string)>();
        var qui = 0;
        foreach (var (titolo, righe) in Strofe(testo))
        {
            for (var r = 0; r < righe.Count; r++)
            {
                var i = chiavi.IndexOf(Chiave(righe[r]), Math.Min(qui, chiavi.Count));
                if (i < 0) continue;
                var primo = Math.Max(qui, i - r); // se il primo verso è scritto diverso, si riconosce dal secondo
                inizi.Add((primo, titolo));
                qui = Math.Max(i + 1, Math.Min(chiavi.Count, primo + righe.Count));
                break;
            }
        }
        return inizi.Count > 0 ? inizi : throw new ErroreMontaggio("Nessuna strofa di questo testo somiglia ai versi della linea Testi.");
    }

    [GeneratedRegex(@"^\s*\[([^\]]*)\]\s*$")] private static partial Regex Indicazione();

    internal static IReadOnlyList<(string Titolo, IReadOnlyList<string> Righe)> Strofe(string testo)
    {
        var uscita = new List<(string, IReadOnlyList<string>)>();
        var righe = new List<string>();
        var titolo = "";
        void Chiudi()
        {
            if (righe.Count == 0) return;
            uscita.Add((titolo, righe));
            (righe, titolo) = ([], "");
        }
        foreach (var r in testo.ReplaceLineEndings("\n").Split('\n').Select(r => r.Trim()))
        {
            if (Indicazione().Match(r) is { Success: true } m) { Chiudi(); titolo = Italiano(m.Groups[1].Value); }
            else if (r == "") Chiudi();
            else righe.Add(r);
        }
        Chiudi();
        return uscita;
    }

    private static string Italiano(string s)
    {
        foreach (var (inglese, nostro) in new[] { ("pre-chorus", "Pre-ritornello"), ("chorus", "Ritornello"), ("verse", "Strofa"), ("bridge", "Ponte"), ("outro", "Finale"), ("intro", "Introduzione") })
            if (s.Trim().StartsWith(inglese, StringComparison.OrdinalIgnoreCase)) return nostro + s.Trim()[inglese.Length..];
        return s.Trim();
    }

    /// <summary>Solo lettere e numeri: virgole, accenti e maiuscole non contano.</summary>
    private static string Chiave(string s) => string.Concat(s.Normalize(NormalizationForm.FormD)
        .Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)).Select(char.ToLowerInvariant));
}
