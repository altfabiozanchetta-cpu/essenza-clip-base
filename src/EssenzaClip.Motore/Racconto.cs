using System.Text;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Motore;

/// <summary>Il montaggio raccontato a parole, per Claude. I tempi sono in secondi.</summary>
public static class Racconto
{
    private static string S(Progetto p, long fotogrammi) => $"{p.Secondi(fotogrammi):0.##}";

    public static string Breve(Progetto p) =>
        $"{p.Video.Count} clip, {(p.Testi.Count switch { 0 => "", 1 => "1 testo, ", var n => $"{n} testi, " })}{Foglio.Ora(p.Secondi(new LineaTempo(p).Durata))}, {p.Larghezza}×{p.Altezza}";

    /// <summary>Quello che non va nelle scritte, nelle riprese e in trasparenza, con l'id.</summary>
    public static IEnumerable<string> Avvisi(Progetto p) => 
        (p.TestiGuida ? [] : p.Testi.SelectMany(t => ControlloTesti.Avvisi(p, t).Select(a => $"{t.Id}: {a}"))).Concat(ClipFerme(p)).Concat(Storyboard.Avvisi(p)).Concat(Trasparenze.Avvisi(p));

    /// <summary>Le clip del video che finiscono prima del loro spazio. Quello che resta coperto dal passaggio dopo non si nota.</summary>
    private static IEnumerable<string> ClipFerme(Progetto p)
    {
        var tratti = new LineaTempo(p).Tratti;
        for (var i = 0; i < tratti.Count; i++)
        {
            var c = tratti[i].Clip;
            if (!c.FermaInFondo) continue;
            var ferma = (i + 1 < tratti.Count ? tratti[i + 1].Da : tratti[i].A) - tratti[i].Da - c.Andatura.Mossi(c.Inizio, p.Materiale(c.Materiale).Fotogrammi(p.Fps));
            if (ferma > 0) yield return $"{c.Id}: la clip finisce prima e resta ferma negli ultimi {p.Secondi(ferma):0.#} secondi";
        }
    }

    public static string Aspetto(Progetto p, Aspetto a) =>
        $"{a.Carattere}{(a.Peso == Peso.Normale ? "" : " " + a.Peso.ToString().ToLowerInvariant())}{(a.Corsivo ? " corsivo" : "")}, grandezza {a.Grandezza:0.###}, {a.Colore}, " +
        $"allineato {a.Allinea.ToString().ToLowerInvariant()}, x {a.X:0.##}, y {a.Y:0.##} ({a.Ancora.ToString().ToLowerInvariant()}), largo {a.Larghezza:0.##}, " +
        $"{(a.Sostegno == Sostegno.Niente ? "senza sostegno" : a.Sostegno.ToString().ToLowerInvariant())}, " +
        $"comparsa {a.Comparsa switch { Comparsa.RigaPerRiga => "riga per riga", Comparsa.Macchina => "macchina da scrivere", var c => c.ToString().ToLowerInvariant() }} {S(p, a.Entrata)}/{S(p, a.Uscita)} s";

    public static string Materiale(Materiale m) => $"{m.Id}  {m.NomeFile} — " + m.Tipo switch
    {
        TipoMateriale.Video => $"video, {m.Durata:0.##} s, {m.Larghezza}×{m.Altezza}, {(m.HaAudio ? "con audio" : "senza audio")}",
        TipoMateriale.Immagine => $"immagine, {m.Larghezza}×{m.Altezza}",
        _ => $"audio, {m.Durata:0.##} s",
    };

    public static string Stato(Montaggio montaggio)
    {
        var p = montaggio.Progetto;
        var linea = new LineaTempo(p);
        var sb = new StringBuilder();
        sb.AppendLine($"«{p.Nome}» — {Breve(p)}, {p.Fps} fotogrammi al secondo");
        sb.AppendLine(montaggio.HaUnFile ? $"File: {montaggio.Percorso}" : $"Senza nome: salvato da solo in {montaggio.Percorso}. Con progetto_salva si sceglie un file.");
        if (p.DalNero > 0 || p.AlNero > 0) sb.AppendLine($"Dal nero: {S(p, p.DalNero)} s; al nero: {S(p, p.AlNero)} s");

        if (p.Copione is { } copione)
            sb.AppendLine().AppendLine($"COPIONE: {copione.Scene.Count} scene, key frame mancanti {Storyboard.Mancanti(p).Count} (per leggerlo: copione_leggi)");
        if (p.TestiGuida) sb.AppendLine().AppendLine("I testi fanno solo da guida: nel video non si vedono (testi_guida)");

        sb.AppendLine().AppendLine("VIDEO (posizione, id, da–a sulla linea del tempo)");
        if (linea.Tratti.Count == 0) sb.AppendLine("  nessuna clip");
        for (var i = 0; i < linea.Tratti.Count; i++)
        {
            var t = linea.Tratti[i];
            var c = t.Clip;
            var m = p.Materiale(c.Materiale);
            sb.Append($"  {i}  {c.Id}  {S(p, t.Da)}–{S(p, t.A)}  {m.NomeFile} ({m.Id})");
            if (m.Tipo == TipoMateriale.Video) sb.Append($", dal secondo {S(p, c.Inizio)} del file");
            if (c.FermaInFondo) sb.Append(", se finisce prima resta ferma");
            if (t.Dissolvenza > 0) sb.Append($", {c.Transizione} {S(p, t.Dissolvenza)} s");
            if (!c.Andatura.Normale) sb.Append($", {c.Andatura}");
            if (c.Still is { } still) sb.Append($", {Sospeso(p, still)}");
            if (c.Inquadratura != new Inquadratura())
                sb.Append($", {c.Inquadratura.Modo.ToString().ToLowerInvariant()} zoom {c.Inquadratura.Zoom:0.##} centro {c.Inquadratura.CentroX:0.##};{c.Inquadratura.CentroY:0.##}");
            if (c.Movimento.Tipo != TipoMovimento.Fermo) sb.Append($", camera {NomeMovimento(c.Movimento.Tipo)} {c.Movimento.Quanto:0.##}");
            if (m.HaAudio) sb.Append(c.Muta ? ", audio tolto" : c.Volume != 1 ? $", volume {c.Volume:0.##}" : ", audio acceso");
            sb.AppendLine();
        }

        sb.AppendLine().AppendLine("AUDIO");
        if (p.Audio.Count == 0) sb.AppendLine("  nessuno");
        foreach (var a in p.Audio)
        {
            sb.Append($"  {a.Id}  {S(p, a.Da)}–{S(p, a.Da + a.Durata)}  {p.Materiale(a.Materiale).NomeFile} ({a.Materiale}), dal secondo {S(p, a.Inizio)} del file, volume {a.Volume:0.##}");
            if (a.Entrata > 0) sb.Append($", entra in {S(p, a.Entrata)} s");
            if (a.Uscita > 0) sb.Append($", sfuma in {S(p, a.Uscita)} s");
            sb.AppendLine();
            if (linea.DurataVideo > 0 && a.Da + a.Durata > linea.DurataVideo)
                sb.AppendLine($"      attenzione: finisce {S(p, a.Da + a.Durata - linea.DurataVideo)} s dopo il video e viene tagliato (tempi_adatta lo sistema)");
        }

        sb.AppendLine().AppendLine("GRAFICA");
        if (p.Grafica.Count == 0) sb.AppendLine("  nessuna");
        foreach (var g in p.Grafica)
            sb.AppendLine($"  {g.Id}  {p.Materiale(g.Materiale).NomeFile} ({g.Materiale}), {NomeAngolo(g.Posizione)}, altezza {g.Altezza:0.###}, " +
                          $"da {S(p, g.Da)} {(g.Durata is { } d ? $"a {S(p, g.Da + d)} s" : "alla fine")}");

        if (p.Trasparenze.Count > 0) sb.AppendLine().AppendLine("IN TRASPARENZA (sopra le scene, sotto logo e scritte)");
        foreach (var t in p.Trasparenze)
            sb.AppendLine($"  {t.Id}  {S(p, t.Da)}–{S(p, t.Da + t.Durata)}  {(t.Materiale is { } id ? $"{p.Materiale(id).NomeFile} ({id}), dal secondo {S(p, t.Inizio)} del file" : "solo il segnaposto")}, " +
                          $"{(t.Forma == FormaTrasparente.Ellisse ? "ellisse" : "rettangolo")} {t.Larghezza:0.##}×{t.Altezza:0.##}, centro {t.X:0.##} {t.Y:0.##}, opacità {t.Opacita:0.##}, bordo {t.Bordo:0.##}, morbidezza {t.Morbidezza:0.##}, appare in {S(p, t.Entrata)} s e sparisce in {S(p, t.Uscita)}{(t.Inquadratura == new Inquadratura() ? "" : $", ingrandita {t.Inquadratura.Zoom:0.##} sul punto {t.Inquadratura.CentroX:0.##} {t.Inquadratura.CentroY:0.##}")}{(t.TogliNero ? ", senza il nero" : "")}");

        sb.AppendLine().AppendLine("TESTI (id, da–a, stile, scritta)");
        if (p.Testi.Count == 0) sb.AppendLine("  nessuno");
        var stili = StiliTesto.Disponibili(p);
        foreach (var t in p.Testi.OrderBy(t => t.Da))
        {
            sb.Append($"  {t.Id}  {S(p, t.Da)}–{S(p, t.A)}  {t.Stile}  «{t.Testo.Replace("\n", " / ")}»");
            // Il testo con un aspetto suo si racconta per intero; per gli altri basta lo stile.
            if (stili.FirstOrDefault(s => StiliTesto.Uguali(s.Nome, t.Stile))?.Aspetto != t.Aspetto) sb.Append($" — ritoccato: {Aspetto(p, t.Aspetto)}");
            sb.AppendLine();
        }
        foreach (var a in Avvisi(p)) sb.AppendLine("      attenzione: " + a);

        sb.AppendLine().AppendLine("MATERIALI");
        if (p.Materiali.Count == 0) sb.AppendLine("  nessuno");
        var mancanti = FileProgetto.Mancanti(p).Select(m => m.Id).ToHashSet();
        foreach (var m in p.Materiali) sb.AppendLine("  " + Materiale(m) + (mancanti.Contains(m.Id) ? $"  — MANCA: {m.Percorso} (materiale_ricollega)" : ""));

        sb.AppendLine();
        sb.Append($"Si può annullare: {montaggio.CosaAnnulla ?? "niente"}. Si può ripetere: {montaggio.CosaRipeti ?? "niente"}.");
        return sb.ToString();
    }

    /// <summary>Il copione da leggere: ogni scena con i suoi versi e i suoi key frame.</summary>
    public static string Copione(Progetto p)
    {
        if (p.Copione is not { } c) return "Questo montaggio non ha ancora un copione. Si comincia con copione_proponi.";
        var sb = new StringBuilder();
        sb.AppendLine($"COPIONE di «{p.Nome}», {c.Scene.Count} scene, {S(p, Scene.Fine(p))} s. L'utente usa i numeri che vede (7, 5a): dopo aver diviso o unito cambiano, rileggi.");
        sb.AppendLine("Scheda del video: " + (c.Scheda == "" ? "vuota (personaggi, stile, luci, colori: copione_scheda)" : "\n" + c.Scheda));
        sb.AppendLine("Passaggi, dove non è scritto altro: " + (p.DissolvenzaNuove == 0 ? "stacco" : $"{p.TransizioneNuove} {S(p, p.DissolvenzaNuove)} s"));
        var tratti = Scene.Tratti(p);
        for (var i = 0; i < tratti.Count; i++)
        {
            var (s, da, a) = tratti[i];
            sb.AppendLine().Append($"{i + 1}  {s.Id}  {(a > da ? $"{S(p, da)}–{S(p, a)} ({S(p, a - da)} s)" : $"{S(p, s.Da)}: OLTRE LA FINE della musica, non si vede")}");
            sb.AppendLine(s.Titolo == "" ? "" : "  " + s.Titolo);
            var versi = Scene.Versi(p, da, a);
            sb.AppendLine("   versi: " + (versi.Count == 0 ? "nessuno" : string.Join(" / ", versi.Select(t => t.InBreve))));
            sb.AppendLine("   si vede: " + (s.CosaSiVede == "" ? "DA SCRIVERE" : s.CosaSiVede));
            if (s.Riprese.Count == 0) sb.AppendLine("   MANCA il key frame");
            var inizi = Scene.Inizi(s, da, a);
            foreach (var (k, r) in s.Riprese.Index())
            {
                sb.AppendLine($"   {Storyboard.Nome(i, k, s.Riprese.Count)}  {Riga(r, s.Riprese.Count > 1 && a > da ? $"{S(p, inizi[k])}–{S(p, inizi[k + 1])}  " : "")}");
                foreach (var x in r.Alternative) sb.AppendLine($"      alternativa {x.Traccia}  {Riga(x.Ripresa)}{(x.Accesa ? "  ACCESA: nello storyboard si vede questa" : "")}");
            }
        }
        foreach (var x in Storyboard.Avvisi(p)) sb.AppendLine().Append("Attenzione: " + x);
        return sb.ToString().TrimEnd();

        string Riga(Ripresa r, string tempi = "") => $"{r.Id}  {tempi}{(r.Materiale is { } m ? Ripresa(p, r, m) : "MANCA il key frame")}{(r.Nota == "" ? "" : ", " + r.Nota)}" +
                                  (r.Movimento.Tipo == TipoMovimento.Fermo ? "" : $", camera {NomeMovimento(r.Movimento.Tipo)} {r.Movimento.Quanto:0.##}") +
                                  (r.Dissolvenza is not { } d ? "" : d == 0 ? ", entra con stacco" : $", entra con {r.Transizione ?? p.TransizioneNuove} {S(p, d)} s");
    }

    private static string Ripresa(Progetto p, Ripresa r, string materiale)
    {
        var m = p.Materiale(materiale);
        return $"{m.NomeFile} ({materiale}{(m.Tipo == TipoMateriale.Video ? $", clip di {m.Durata:0.##} s{(r.Inizio > 0 ? $" letta dal secondo {S(p, r.Inizio)}" : "")}{(r.Andatura.Normale ? "" : $", {r.Andatura}")}{(r.Still is { } still ? $", {Sospeso(p, still)}" : "")}" : "")})";
    }

    private static string Sospeso(Progetto p, SuperStill s) => $"super still: fermo {(s.Sagoma.Count == 0 ? "tutto" : s.SfondoFermo ? "lo sfondo" : "il soggetto")} al secondo {S(p, s.Istante)} del file";

    private static string NomeMovimento(TipoMovimento t) => t switch
    {
        TipoMovimento.Avvicina => "si avvicina", TipoMovimento.Allontana => "si allontana", TipoMovimento.VersoDestra => "verso destra", TipoMovimento.VersoSinistra => "verso sinistra",
        TipoMovimento.VersoAlto => "verso l'alto", TipoMovimento.VersoBasso => "verso il basso", TipoMovimento.Libero => "libera", _ => "ferma",
    };

    public static string NomeAngolo(Angolo a) => a switch
    {
        Angolo.BassoSinistra => "basso sinistra", Angolo.BassoDestra => "basso destra",
        Angolo.AltoSinistra => "alto sinistra", Angolo.AltoDestra => "alto destra", _ => "centro",
    };

    public static string Esportazione(Esportazione? e) => e switch
    {
        null => "Nessuna esportazione in questa sessione.",
        { Stato: StatoEsportazione.InCorso } => $"In corso: {e.Frazione * 100:0}%, da {e.Tempo.TotalSeconds:0} secondi" +
            (e.Frazione > 0.03 ? $", ne mancano circa {e.Tempo.TotalSeconds * (1 - e.Frazione) / e.Frazione:0}." : "."),
        { Stato: StatoEsportazione.Finita } => $"FINITA in {e.Tempo.TotalSeconds:0} secondi: {e.File} ({e.DurataVideo:0.#} s di video, {new FileInfo(e.File) switch { { Exists: true } f => $"{f.Length / 1e6:0.#} MB", _ => "il file non c'è più" }})",
        { Stato: StatoEsportazione.Annullata } => "Annullata: non è rimasto nessun file.",
        _ => "FALLITA: " + e.Errore,
    };
}
