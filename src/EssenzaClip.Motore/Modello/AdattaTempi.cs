namespace EssenzaClip.Motore.Modello;

/// <summary>Cosa fare quando le clip sono più corte della musica. Claude lo chiede all'utente prima di scegliere.</summary>
public enum SeCorte { Fermati, Rallenta, Ripeti, SfumaMusica }

/// <summary>Le clip non bastano a coprire la musica: il messaggio dice quanto manca e cosa si può fare.</summary>
public sealed class ErroreClipCorte(string messaggio, int mancano) : Exception(messaggio)
{
    public int Mancano { get; } = mancano;
}

/// <summary>
/// La regola «il video segue la musica» (docs/PIANO.md): la canzone resta intera e le clip si adattano.
/// Prima si adattano le immagini, poi si accorciano i video tutti nella stessa proporzione, tenendo la parte centrale.
/// </summary>
public static class AdattaTempi
{
    public const double SecondiMinimi = 2;
    public const double RallentamentoMassimo = 0.85;

    /// <summary>Le clip nuove, lunghe insieme esattamente «obiettivo» fotogrammi.</summary>
    public static IReadOnlyList<ClipVideo> Adatta(Progetto p, int obiettivo, SeCorte seCorte = SeCorte.Fermati)
    {
        if (p.Video.Count == 0) throw new ErroreMontaggio("Non ci sono clip video da adattare.");
        if (obiettivo <= 0) throw new ErroreMontaggio("La musica è vuota.");

        IReadOnlyList<ClipVideo> clip = p.Video;
        if (seCorte == SeCorte.Ripeti) clip = Ripeti(p, clip, obiettivo);

        // Le dissolvenze si accorciano se una clip diventa corta, e questo cambia il conto: si ripete finché torna.
        for (var giro = 0; giro < 20; giro++)
        {
            var tratti = LineaTempo.Calcola(clip);
            if (tratti[^1].A == obiettivo) return clip;
            clip = UnGiro(p, clip, obiettivo + tratti.Sum(t => t.Dissolvenza), seCorte);
        }
        throw new ErroreMontaggio("Non riesco a far tornare i tempi con queste dissolvenze: prova ad accorciarle.");
    }

    private static List<ClipVideo> UnGiro(Progetto p, IReadOnlyList<ClipVideo> clip, int serve, SeCorte seCorte)
    {
        var n = clip.Count;
        var immagine = clip.Select(c => p.Materiale(c.Materiale).Tipo == TipoMateriale.Immagine).ToArray();
        var minimi = new int[n];
        for (var i = 0; i < n; i++)
        {
            var dissolvenza = Math.Max(i == 0 ? 0 : clip[i].Dissolvenza, i + 1 < n ? clip[i + 1].Dissolvenza : 0);
            var minimo = Math.Max(p.Fotogrammi(SecondiMinimi), 2 * dissolvenza);
            // Una clip già più corta del minimo resta com'è; le immagini invece si possono sempre allungare.
            minimi[i] = immagine[i] ? minimo : Math.Min(minimo, clip[i].Durata);
        }

        var durate = clip.Select(c => c.Durata).ToArray();
        var indiciImmagini = Enumerable.Range(0, n).Where(i => immagine[i]).ToArray();
        var indiciVideo = Enumerable.Range(0, n).Where(i => !immagine[i]).ToArray();
        var video = indiciVideo.Sum(i => durate[i]);

        if (minimi.Sum() > serve)
            throw new ErroreMontaggio(
                $"Le clip sono troppe per questa musica: con {n} clip servono almeno {p.Secondi(minimi.Sum()):0.#} secondi, " +
                $"dissolvenze comprese, e ce ne sono {p.Secondi(serve):0.#}. Togli qualche clip o accorcia le dissolvenze.");

        if (indiciImmagini.Length > 0)
        {
            var perImmagini = Math.Max(serve - video, indiciImmagini.Sum(i => minimi[i]));
            Ripartisci(durate, minimi, indiciImmagini, perImmagini);
            Ripartisci(durate, minimi, indiciVideo, serve - perImmagini);
            return Applica(clip, durate);
        }

        if (video >= serve)
        {
            Ripartisci(durate, minimi, indiciVideo, serve);
            return Applica(clip, durate);
        }

        if (seCorte == SeCorte.Rallenta) return Rallenta(p, clip, serve);
        throw Corte(p, clip, serve);
    }

    private static ErroreClipCorte Corte(Progetto p, IReadOnlyList<ClipVideo> clip, int serve)
    {
        var somma = clip.Sum(c => c.Durata);
        var proposte = new List<string>();
        if ((double)somma / serve >= RallentamentoMassimo && clip.All(c => c.Muta || !p.Materiale(c.Materiale).HaAudio))
            proposte.Add($"rallentare le clip del {(1 - (double)somma / serve) * 100:0.#}%");
        proposte.Add("ripetere le clip");
        proposte.Add("aggiungere immagini o altre clip");
        proposte.Add("sfumare la musica quando finisce il video");
        return new ErroreClipCorte(
            $"Le clip sono più corte della musica: mancano {p.Secondi(serve - somma):0.#} secondi. Si può: {string.Join("; ", proposte)}.",
            serve - somma);
    }

    /// <summary>Divide «totale» in proporzione alle durate, senza scendere sotto i minimi. Il resto va a chi ha perso di più.</summary>
    private static void Ripartisci(int[] durate, int[] minimi, int[] indici, int totale)
    {
        if (indici.Length == 0) return;
        var liberi = indici.ToList();
        var resta = totale;
        while (true)
        {
            var somma = liberi.Sum(i => (long)durate[i]);
            var sotto = liberi.Where(i => (double)durate[i] * resta / somma < minimi[i]).ToList();
            if (sotto.Count == 0 || sotto.Count == liberi.Count)
            {
                var esatte = liberi.ToDictionary(i => i, i => Math.Max(minimi[i], (double)durate[i] * resta / somma));
                foreach (var i in liberi) durate[i] = (int)Math.Floor(esatte[i]);
                var avanzo = resta - liberi.Sum(i => durate[i]);
                foreach (var i in liberi.OrderByDescending(i => esatte[i] - Math.Floor(esatte[i])).ThenBy(i => i))
                {
                    if (avanzo <= 0) break;
                    durate[i]++;
                    avanzo--;
                }
                return;
            }
            foreach (var i in sotto)
            {
                durate[i] = minimi[i];
                resta -= minimi[i];
                liberi.Remove(i);
            }
        }
    }

    /// <summary>Accorcia tenendo la parte centrale di quello che l'utente aveva scelto.</summary>
    private static List<ClipVideo> Applica(IReadOnlyList<ClipVideo> clip, int[] durate) =>
        clip.Select((c, i) => durate[i] >= c.Durata || c.FermaInFondo // in fondo è ferma: si toglie prima quello
            ? c with { Durata = durate[i] }
            : c with { Durata = durate[i], Inizio = c.Inizio + c.Andatura.Verso * (int)((c.Durata - durate[i]) * c.Velocita / 2) }).ToList();

    private static List<ClipVideo> Rallenta(Progetto p, IReadOnlyList<ClipVideo> clip, int serve)
    {
        var fattore = (double)clip.Sum(c => c.Durata) / serve;
        if (clip.Min(c => c.Velocita) * fattore < RallentamentoMassimo - 0.001)
            throw new ErroreMontaggio($"Bisognerebbe rallentare del {(1 - fattore) * 100:0.#}%: oltre il 15% si vede troppo. Meglio ripetere le clip o aggiungerne.");
        if (clip.Any(c => !c.Muta && p.Materiale(c.Materiale).HaAudio))
            throw new ErroreMontaggio("Per rallentare le clip bisogna prima togliere il loro audio.");

        var durate = clip.Select(c => c.Durata).ToArray();
        var uguali = new int[clip.Count];
        Ripartisci(durate, uguali, Enumerable.Range(0, clip.Count).ToArray(), serve);
        // La velocità si calcola dalla durata vecchia: il materiale consumato resta quello.
        return clip.Select((c, i) => c with { Durata = durate[i], Velocita = c.Velocita * c.Durata / durate[i] }).ToList();
    }

    private static List<ClipVideo> Ripeti(Progetto p, IReadOnlyList<ClipVideo> clip, int obiettivo)
    {
        var tutte = clip.ToList();
        var numero = p.Contatore;
        while (LineaTempo.Calcola(tutte)[^1].A < obiettivo)
        {
            if (tutte.Count > 2000) throw new ErroreMontaggio("Le clip sono troppo corte per coprire questa musica ripetendole.");
            tutte.Add(clip[tutte.Count % clip.Count] with
            {
                Id = $"v{++numero}",
                Dissolvenza = clip[tutte.Count % clip.Count].Dissolvenza,
            });
        }
        return tutte;
    }
}
