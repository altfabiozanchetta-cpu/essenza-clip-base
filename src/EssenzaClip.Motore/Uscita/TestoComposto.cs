using System.Globalization;
using System.Runtime.InteropServices;
using EssenzaClip.Motore.Modello;
using HarfBuzzSharp;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>Un tratto di riga con lo stesso carattere: i segni e dove vanno, partendo dall'inizio della riga.</summary>
public sealed record PezzoTesto(SKFont Font, ushort[] Segni, SKPoint[] Punti, int[] Lettere);

/// <summary>Una riga già andata a capo. Primo e Lunghezza dicono quali lettere del testo intero contiene.</summary>
public sealed record RigaComposta(int Primo, int Lunghezza, float X, float Base, float Larga, IReadOnlyList<PezzoTesto> Pezzi, float[] Punti);

/// <summary>
/// Un testo messo in pagina: righe, a capo e posto di ogni lettera. Si calcola sempre su un quadro col lato corto di 1080 punti e poi si ingrandisce:
/// così va a capo nello stesso punto nell'anteprima piccola e nel video esportato.
/// </summary>
public sealed class TestoComposto
{
    public const float LatoCorto = 1080;

    public required IReadOnlyList<RigaComposta> Righe { get; init; }
    /// <summary>Il riquadro delle righe dentro il quadro.</summary>
    public required SKRect Riquadro { get; init; }
    public required float Grandezza { get; init; }
    public required float AltezzaRiga { get; init; }
    public required string Testo { get; init; }

    public static (float Larghezza, float Altezza) Quadro(int larghezza, int altezza)
    {
        var s = LatoCorto / Math.Min(larghezza, altezza);
        return (larghezza * s, altezza * s);
    }

    private static readonly Lock Blocco = new();
    private static readonly Dictionary<(string, Aspetto, float, float), TestoComposto> Fatti = [];

    /// <summary>Le misure sono quelle del progetto, non della tela: l'anteprima arrotonda e potrebbe andare a capo in un altro punto.</summary>
    public static TestoComposto Componi(string testo, Aspetto a, int larghezza, int altezza)
    {
        lock (Blocco) // i caratteri aperti sono di tutti: anteprima, esportazione e finestra
        {
            var (fl, fa) = Quadro(larghezza, altezza);
            // Quello che non cambia la composizione non deve farla rifare.
            var chiave = (testo, a with { Colore = "", Sostegno = 0, Comparsa = 0, Entrata = 0, Uscita = 0 }, fl, fa);
            if (Fatti.TryGetValue(chiave, out var fatto)) return fatto;
            if (Fatti.Count > 400) Fatti.Clear();
            return Fatti[chiave] = Crea(testo, a, fl, fa);
        }
    }

    private static TestoComposto Crea(string testo, Aspetto a, float fl, float fa)
    {
        var grande = (float)(a.Grandezza * LatoCorto);
        var scelta = new Caratteri.Scelta(a.Carattere, a.Peso, a.Corsivo, grande, (float)a.Spaziatura * grande);
        var massima = (float)a.Larghezza * fl;

        var righe = new List<(int Primo, int Lunghezza)>();
        var inizio = 0;
        foreach (var paragrafo in testo.Split('\n'))
        {
            righe.AddRange(ACapo(paragrafo, scelta, massima).Select(r => (inizio + r.Primo, r.Lunghezza)));
            inizio += paragrafo.Length + 1;
        }

        var composte = righe.Select(r => Caratteri.Componi(testo.Substring(r.Primo, r.Lunghezza), scelta)).ToList();
        float blocco = composte.Max(c => c.Larga), alta = (float)a.Interlinea * grande, tutta = alta * righe.Count;
        var x = (float)a.X * fl - (a.Allinea switch { Allinea.Sinistra => 0, Allinea.Destra => blocco, _ => blocco / 2 });
        var y = (float)a.Y * fa - (a.Ancora switch { Ancora.Alto => 0, Ancora.Basso => tutta, _ => tutta / 2 });
        var (sopra, sotto) = Caratteri.Misure(scelta);

        return new TestoComposto
        {
            Testo = testo, Grandezza = grande, AltezzaRiga = alta, Riquadro = SKRect.Create(x, y, blocco, tutta),
            Righe = [.. composte.Select((c, i) => new RigaComposta(righe[i].Primo, righe[i].Lunghezza,
                x + (a.Allinea switch { Allinea.Sinistra => 0, Allinea.Destra => blocco - c.Larga, _ => (blocco - c.Larga) / 2 }),
                y + i * alta + (alta - sopra - sotto) / 2 + sopra, c.Larga, c.Pezzi, c.Punti))],
        };
    }

    // ───────────── A capo ─────────────

    private readonly record struct Parola(int Primo, int Lunghezza, float Larga, float Spazio);

    private static IEnumerable<(int Primo, int Lunghezza)> ACapo(string s, Caratteri.Scelta scelta, float massima)
    {
        var parole = Parole(s, scelta, massima);
        if (parole.Count == 0) return [(0, 0)];
        var righe = Riempi(parole, massima);
        if (righe.Count > 1)
        {
            // Righe di lunghezza simile: si stringe finché il numero di righe resta lo stesso. Niente parola sola in fondo.
            float basso = parole.Max(p => p.Larga), alto = massima;
            for (var i = 0; i < 12 && alto - basso > 1; i++)
            {
                var mezzo = (basso + alto) / 2;
                var prova = Riempi(parole, mezzo);
                if (prova.Count <= righe.Count) (alto, righe) = (mezzo, prova); else basso = mezzo;
            }
        }
        return righe;
    }

    private static List<(int Primo, int Lunghezza)> Riempi(List<Parola> parole, float massima)
    {
        var righe = new List<(int, int)>();
        int primo = parole[0].Primo, fine = primo;
        float larga = 0, spazio = 0;
        for (var i = 0; i < parole.Count; i++)
        {
            var p = parole[i];
            if (i > 0 && larga + spazio + p.Larga > massima + 0.5f)
            {
                righe.Add((primo, fine - primo));
                (primo, larga, spazio) = (p.Primo, 0, 0);
            }
            larga += spazio + p.Larga;
            spazio = p.Spazio;
            fine = p.Primo + p.Lunghezza;
        }
        righe.Add((primo, fine - primo));
        return righe;
    }

    private static List<Parola> Parole(string s, Caratteri.Scelta scelta, float massima)
    {
        var uscita = new List<Parola>();
        var lettere = StringInfo.ParseCombiningCharacters(s);
        var primo = -1;
        for (var i = 0; i < lettere.Length; i++)
        {
            int qui = lettere[i], dopo = i + 1 < lettere.Length ? lettere[i + 1] : s.Length;
            if (char.IsWhiteSpace(s[qui]) && s[qui] != ' ') { Chiudi(qui); continue; }
            // Cinese e giapponese non hanno spazi: si può andare a capo fra un segno e l'altro, ma non prima di un punto o dopo una parentesi.
            if (primo >= 0 && (Orientale(s, qui) || Orientale(s, lettere[i - 1])) && !"，。、！？；：）」』》】…,.!?;:)".Contains(s[qui]) && !"（「『《【(".Contains(s[lettere[i - 1]])) Chiudi(qui);
            if (primo < 0) primo = qui;
            if (dopo == s.Length) Chiudi(dopo);
        }
        return uscita;

        void Chiudi(int fine)
        {
            if (primo < 0) return;
            var dopo = fine;
            while (dopo < s.Length && char.IsWhiteSpace(s[dopo])) dopo++;
            var larga = Caratteri.Componi(s[primo..fine], scelta).Larga;
            var spazio = dopo > fine ? Caratteri.Componi(s[fine..dopo], scelta).Larga : 0;
            if (larga <= massima) uscita.Add(new Parola(primo, fine - primo, larga, spazio));
            else Spezza(primo, fine, spazio);
            primo = -1;
        }

        // Una parola più larga del testo si spezza: meglio che uscire dal video.
        void Spezza(int da, int fine, float spazio)
        {
            var tagli = StringInfo.ParseCombiningCharacters(s[da..fine]).Skip(1).Select(x => da + x).Append(fine).ToList();
            var inizio = da;
            for (var i = 0; i < tagli.Count; i++)
            {
                if (i + 1 < tagli.Count && Caratteri.Componi(s[inizio..tagli[i + 1]], scelta).Larga <= massima) continue;
                uscita.Add(new Parola(inizio, tagli[i] - inizio, Caratteri.Componi(s[inizio..tagli[i]], scelta).Larga, i + 1 == tagli.Count ? spazio : 0));
                inizio = tagli[i];
            }
        }
    }

    private static bool Orientale(string s, int i)
    {
        int c = char.IsSurrogatePair(s, i) ? char.ConvertToUtf32(s, i) : s[i];
        return c is >= 0x2E80 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0xFF00 and <= 0xFFEF or >= 0x20000 and <= 0x3FFFF;
    }

    // ───────────── Il cursore ─────────────

    /// <summary>Dove sta il cursore prima di questa lettera: x, alto e basso nel quadro da 1080.</summary>
    public (float X, float Alto, float Basso) Cursore(int lettera)
    {
        var i = RigaDi(lettera);
        var r = Righe[i];
        var y = Riquadro.Top + i * AltezzaRiga;
        var dentro = Math.Clamp(lettera - r.Primo, 0, r.Lunghezza);
        // Gli spazi in fondo alla riga non si disegnano, ma mentre si scrive il cursore deve andare avanti.
        var spazi = Math.Max(0, lettera - r.Primo - r.Lunghezza);
        return (r.X + r.Punti[dentro] + spazi * Grandezza * 0.26f, y, y + AltezzaRiga);
    }

    public int RigaDi(int lettera)
    {
        for (var i = Righe.Count - 1; i > 0; i--) if (lettera >= Righe[i].Primo) return i;
        return 0;
    }

    /// <summary>La lettera più vicina a un punto del quadro da 1080.</summary>
    public int Lettera(float x, float y) => LetteraInRiga(x, (int)Math.Floor((y - Riquadro.Top) / AltezzaRiga));

    public int LetteraInRiga(float x, int riga)
    {
        var r = Righe[Math.Clamp(riga, 0, Righe.Count - 1)];
        var meglio = 0;
        for (var i = 1; i <= r.Lunghezza; i++)
            if (Math.Abs(r.X + r.Punti[i] - x) < Math.Abs(r.X + r.Punti[meglio] - x) && !(i < r.Lunghezza && char.IsLowSurrogate(Testo[r.Primo + i]))) meglio = i;
        return r.Primo + meglio;
    }
}

/// <summary>
/// I caratteri di Windows e la forma delle scritte. HarfBuzz mette le lettere alla distanza giusta (A e V vicine) e unisce quelle che si legano;
/// se al carattere scelto manca un segno (cinese, simboli) se ne prende uno che ce l'ha. Si usa solo dentro il blocco di TestoComposto.
/// </summary>
internal static class Caratteri
{
    internal readonly record struct Scelta(string Nome, Peso Peso, bool Corsivo, float Grandezza, float Spazio);
    internal sealed record Riga(float Larga, IReadOnlyList<PezzoTesto> Pezzi, float[] Punti);

    private sealed record Aperto(SKTypeface Tipo, HarfBuzzSharp.Font? Forma, int Unita);

    private static readonly Dictionary<(string, Peso, bool), SKTypeface> Tipi = [];
    private static readonly Dictionary<IntPtr, Aperto> Aperti = [];
    private static readonly Dictionary<(string, Peso, bool, int, bool), SKTypeface> Riserve = [];
    private static readonly Dictionary<(IntPtr, float, bool, bool), SKFont> Misurati = [];

    /// <summary>I nomi dei caratteri installati, in ordine.</summary>
    public static IReadOnlyList<string> Installati { get; } = [.. SKFontManager.Default.FontFamilies.Where(n => !n.StartsWith('@')).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];

    private static SKFontStyle Stile(Peso p, bool corsivo) =>
        new(p switch { Peso.Leggero => 300, Peso.Grassetto => 700, _ => 400 }, (int)SKFontStyleWidth.Normal, corsivo ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);

    private static SKTypeface Tipo(Scelta s)
    {
        if (!Tipi.TryGetValue((s.Nome, s.Peso, s.Corsivo), out var t))
            Tipi[(s.Nome, s.Peso, s.Corsivo)] = t = SKTypeface.FromFamilyName(s.Nome, Stile(s.Peso, s.Corsivo)) ?? SKTypeface.Default;
        return t;
    }

    private static Aperto Apri(SKTypeface t)
    {
        if (Aperti.TryGetValue(t.Handle, out var a)) return a;
        // I caratteri «variabili» tengono più pesi in un file: HarfBuzz misurerebbe quello sbagliato. Per loro bastano le misure di Skia.
        if (t.GetTableSize(0x66766172 /* fvar */) > 0) return Aperti[t.Handle] = new Aperto(t, null, t.UnitsPerEm);
        using var flusso = t.OpenStream(out var indice);
        if (flusso is null) return Aperti[t.Handle] = new Aperto(t, null, t.UnitsPerEm);
        var dati = Marshal.AllocCoTaskMem(flusso.Length);
        flusso.Read(dati, flusso.Length);
        var blob = new Blob(dati, flusso.Length, MemoryMode.ReadOnly, () => Marshal.FreeCoTaskMem(dati));
        var forma = new HarfBuzzSharp.Font(new Face(blob, (uint)indice));
        forma.SetScale(t.UnitsPerEm, t.UnitsPerEm);
        forma.SetFunctionsOpenType();
        return Aperti[t.Handle] = new Aperto(t, forma, t.UnitsPerEm);
    }

    private static SKFont FontDi(SKTypeface t, Scelta s)
    {
        // Il carattere non ha un corsivo o un grassetto suo (succede col cinese): si inclina o si ingrossa un poco.
        var inclina = s.Corsivo && !t.IsItalic;
        var ingrossa = s.Peso == Peso.Grassetto && t.FontWeight < 600;
        if (!Misurati.TryGetValue((t.Handle, s.Grandezza, inclina, ingrossa), out var f))
        {
            if (Misurati.Count > 500) Misurati.Clear(); // ingrandendo col mouse passano tante misure
            Misurati[(t.Handle, s.Grandezza, inclina, ingrossa)] = f = new SKFont(t, s.Grandezza)
            {
                Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias, SkewX = inclina ? -0.2f : 0, Embolden = ingrossa,
            };
        }
        return f;
    }

    public static (float Sopra, float Sotto) Misure(Scelta s)
    {
        var m = FontDi(Tipo(s), s).Metrics;
        return (-m.Ascent, m.Descent);
    }

    public static Riga Componi(string s, Scelta scelta)
    {
        var punti = new float[s.Length + 1];
        Array.Fill(punti, float.NaN);
        var pezzi = new List<PezzoTesto>();
        float x = 0;
        foreach (var (tipo, da, quante) in Tratti(s, scelta))
        {
            var aperto = Apri(tipo);
            var font = FontDi(tipo, scelta);
            var testo = s.Substring(da, quante);
            ushort[] segni;
            SKPoint[] posti;
            int[] lettere;
            if (aperto.Forma is { } forma)
            {
                using var b = new HarfBuzzSharp.Buffer();
                b.AddUtf16(testo);
                b.GuessSegmentProperties();
                // Con lo spazio in più fra le lettere le legature starebbero male.
                if (scelta.Spazio != 0) forma.Shape(b, new Feature(new Tag('l', 'i', 'g', 'a'), 0)); else forma.Shape(b);
                var info = b.GlyphInfos;
                var pos = b.GlyphPositions;
                var k = scelta.Grandezza / aperto.Unita;
                (segni, posti, lettere) = (new ushort[info.Length], new SKPoint[info.Length], new int[info.Length]);
                for (var i = 0; i < info.Length; i++)
                {
                    segni[i] = (ushort)info[i].Codepoint;
                    lettere[i] = da + (int)info[i].Cluster;
                    posti[i] = new SKPoint(x + pos[i].XOffset * k, -pos[i].YOffset * k);
                    if (float.IsNaN(punti[lettere[i]])) punti[lettere[i]] = x;
                    x += pos[i].XAdvance * k;
                    if (i + 1 == info.Length || info[i + 1].Cluster != info[i].Cluster) x += scelta.Spazio;
                }
            }
            else
            {
                var inizi = StringInfo.ParseCombiningCharacters(testo);
                var tutti = new List<(ushort Segno, float X, int Lettera)>();
                for (var i = 0; i < inizi.Length; i++)
                {
                    var lettera = testo[inizi[i]..(i + 1 < inizi.Length ? inizi[i + 1] : testo.Length)];
                    punti[da + inizi[i]] = x;
                    foreach (var g in font.GetGlyphs(lettera)) { tutti.Add((g, x, da + inizi[i])); x += font.GetGlyphWidths([g])[0]; }
                    x += scelta.Spazio;
                }
                (segni, posti, lettere) = ([.. tutti.Select(t => t.Segno)], [.. tutti.Select(t => new SKPoint(t.X, 0))], [.. tutti.Select(t => t.Lettera)]);
            }
            pezzi.Add(new PezzoTesto(font, segni, posti, lettere));
        }
        // Dopo l'ultima lettera non serve spazio: il testo resterebbe fuori centro.
        if (s.Length > 0) x -= scelta.Spazio;
        punti[s.Length] = x;
        if (float.IsNaN(punti[0])) punti[0] = 0;
        // Le lettere unite in un segno solo (fi) dividono il suo posto.
        for (var i = 1; i < s.Length; i++)
        {
            if (!float.IsNaN(punti[i])) continue;
            var fine = i;
            while (float.IsNaN(punti[fine])) fine++;
            float prima = punti[i - 1], passo = (punti[fine] - prima) / (fine - i + 1);
            for (var j = i; j < fine; j++) punti[j] = prima + passo * (j - i + 1);
        }
        return new Riga(Math.Max(0, x), pezzi, punti);
    }

    /// <summary>Divide la riga in tratti, ognuno con un carattere che ha tutti i suoi segni.</summary>
    private static List<(SKTypeface Tipo, int Da, int Quante)> Tratti(string s, Scelta scelta)
    {
        var primo = Tipo(scelta);
        var uscita = new List<(SKTypeface Tipo, int Da, int Quante)>();
        var giapponese = s.Any(c => c is >= '぀' and <= 'ヿ');
        var inizi = StringInfo.ParseCombiningCharacters(s);
        for (var i = 0; i < inizi.Length; i++)
        {
            int da = inizi[i], fine = i + 1 < inizi.Length ? inizi[i + 1] : s.Length;
            var codice = char.IsSurrogatePair(s, da) ? char.ConvertToUtf32(s, da) : char.IsSurrogate(s[da]) ? 0xFFFD : s[da];
            var tipo = primo.ContainsGlyph(codice) ? primo : Riserva(codice);
            // Uno spazio resta col carattere di prima: meno tratti.
            if (uscita.Count > 0 && (uscita[^1].Tipo.Handle == tipo.Handle || s[da] == ' ')) uscita[^1] = uscita[^1] with { Quante = fine - uscita[^1].Da };
            else uscita.Add((tipo, da, fine - da));
        }
        return uscita;

        SKTypeface Riserva(int codice)
        {
            var chiave = (scelta.Nome, scelta.Peso, scelta.Corsivo, codice, giapponese);
            if (!Riserve.TryGetValue(chiave, out var t))
            {
                t = SKFontManager.Default.MatchCharacter(scelta.Nome, Stile(scelta.Peso, scelta.Corsivo), [giapponese ? "ja" : "zh-Hans"], codice) ?? primo;
                // Lo stesso carattere può tornare con un altro oggetto: se ne tiene uno solo.
                t = Riserve.Values.FirstOrDefault(x => x.FamilyName == t.FamilyName && x.FontWeight == t.FontWeight && x.IsItalic == t.IsItalic) ?? t;
                Riserve[chiave] = t;
            }
            return t;
        }
    }
}
