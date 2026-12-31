using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EssenzaClip.Motore.Modello;

/// <summary>Una riga da mettere sul video. I tempi, in secondi, ci sono solo se erano scritti nel testo.</summary>
public sealed record RigaTesto(string Testo, double? Da = null, double? A = null);

/// <summary>
/// Dal testo incollato alle righe da mettere in fila. Capisce da solo i testi con i tempi (.lrc delle canzoni, .srt dei sottotitoli)
/// e salta le indicazioni di Suno fra parentesi quadre, come [Verse] o [Chorus].
/// </summary>
public static partial class RigheTesto
{
    public const int Massimo = 2000;
    private const double UltimaRiga = 4, RigaPiuLunga = 8;

    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]")] private static partial Regex TempoLrc();
    [GeneratedRegex(@"^\s*(?:(\d+):)?(\d{1,2}):(\d{1,2})[,.](\d{1,3})\s*-->\s*(?:(\d+):)?(\d{1,2}):(\d{1,2})[,.](\d{1,3})")] private static partial Regex TempoSrt();
    [GeneratedRegex(@"</?[a-zA-Z][^>]*>|\{\\[^}]*\}")] private static partial Regex Segni();
    [GeneratedRegex(@"^\s*\[[^\]]*\]\s*$")] private static partial Regex Indicazione();

    /// <param name="aStrofe">Una scritta per ogni strofa (fino alla riga vuota), invece che per ogni riga.</param>
    public static IReadOnlyList<RigaTesto> Leggi(string testo, bool aStrofe = false)
    {
        var righe = testo.Replace("\r\n", "\n").Replace('\r', '\n').Trim('﻿').Split('\n');
        var lette = righe.Any(r => TempoSrt().IsMatch(r)) ? Srt(righe) : righe.Any(r => TempoLrc().IsMatch(r)) ? Lrc(righe) : Semplici(righe, aStrofe);
        if (lette.Count > Massimo) throw new ErroreMontaggio($"Sono {lette.Count} righe: al massimo {Massimo} alla volta.");
        return lette;
    }

    /// <summary>Legge un file .txt, .lrc o .srt.</summary>
    public static string LeggiFile(string percorso)
    {
        if (!File.Exists(percorso)) throw new ErroreMontaggio($"Il file «{percorso}» non c'è.");
        if (!EUnTesto(percorso)) throw new ErroreMontaggio("I testi si leggono da file .txt, .lrc o .srt.");
        if (new FileInfo(percorso).Length > 2_000_000) throw new ErroreMontaggio("Questo file è troppo grande per essere un testo.");
        var dati = File.ReadAllBytes(percorso);
        try { return new UTF8Encoding(false, true).GetString(dati); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(dati); } // i vecchi file di sottotitoli
    }

    public static bool EUnTesto(string percorso) => Path.GetExtension(percorso).ToLowerInvariant() is ".txt" or ".lrc" or ".srt";

    private static List<RigaTesto> Semplici(string[] righe, bool aStrofe)
    {
        var uscita = new List<RigaTesto>();
        var strofa = new List<string>();
        foreach (var r in righe.Select(r => r.Trim()).Append(""))
        {
            if (r == "" || Indicazione().IsMatch(r))
            {
                if (strofa.Count > 0) uscita.Add(new RigaTesto(string.Join('\n', strofa)));
                strofa.Clear();
            }
            else if (aStrofe) strofa.Add(r);
            else uscita.Add(new RigaTesto(r));
        }
        return uscita;
    }

    private static List<RigaTesto> Lrc(string[] righe)
    {
        var punti = new List<(double Da, string Testo)>();
        foreach (var r in righe)
        {
            var tempi = TempoLrc().Matches(r);
            if (tempi.Count == 0) continue; // titolo, autore, righe senza tempo
            var testo = TempoLrc().Replace(r, "").Trim();
            if (Indicazione().IsMatch(testo)) testo = "";
            foreach (Match t in tempi) punti.Add((N(t, 1) * 60 + N(t, 2) + Frazione(t, 3), testo)); // più tempi = la riga si ripete
        }
        punti = [.. punti.OrderBy(x => x.Da)];
        var uscita = new List<RigaTesto>();
        for (var i = 0; i < punti.Count; i++)
        {
            if (punti[i].Testo == "") continue; // una riga vuota serve solo a far sparire quella prima
            var dopo = punti.Skip(i + 1).Where(x => x.Da > punti[i].Da).Select(x => (double?)x.Da).FirstOrDefault();
            var fine = dopo is { } d ? Math.Min(d, punti[i].Da + RigaPiuLunga) : punti[i].Da + UltimaRiga;
            uscita.Add(new RigaTesto(punti[i].Testo, punti[i].Da, fine));
        }
        return uscita;
    }

    private static List<RigaTesto> Srt(string[] righe)
    {
        var uscita = new List<RigaTesto>();
        for (var i = 0; i < righe.Length; i++)
        {
            if (TempoSrt().Match(righe[i]) is not { Success: true } t) continue;
            var testo = new List<string>();
            while (i + 1 < righe.Length && righe[i + 1].Trim() != "") testo.Add(Segni().Replace(righe[++i], "").Trim());
            double da = N(t, 1) * 3600 + N(t, 2) * 60 + N(t, 3) + Frazione(t, 4), a = N(t, 5) * 3600 + N(t, 6) * 60 + N(t, 7) + Frazione(t, 8);
            if (testo.Any(x => x != "") && a > da) uscita.Add(new RigaTesto(string.Join('\n', testo), da, a));
        }
        return uscita;
    }

    private static int N(Match m, int g) => m.Groups[g].Success ? int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
    private static double Frazione(Match m, int g) => m.Groups[g].Success ? double.Parse("0." + m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;

    /// <summary>Divide un tempo fra le righe: quelle lunghe restano di più. Restituisce da e durata, in fotogrammi.</summary>
    public static IReadOnlyList<(int Da, int Durata)> Distribuisci(IReadOnlyList<string> righe, int da, int durata)
    {
        // Anche una parola sola ha bisogno di un po' di tempo: si conta come dodici lettere in più.
        var pesi = righe.Select(r => 12.0 + r.Length).ToList();
        var tutto = pesi.Sum();
        var uscita = new List<(int, int)>();
        double fatto = 0;
        for (var i = 0; i < righe.Count; i++)
        {
            var qui = da + (int)Math.Round(durata * fatto / tutto);
            fatto += pesi[i];
            uscita.Add((qui, Math.Max(1, da + (int)Math.Round(durata * fatto / tutto) - qui)));
        }
        return uscita;
    }
}
