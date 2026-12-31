using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// Somma tutto l'audio del montaggio, preciso al campione. Come il compositore: uno solo, per anteprima ed esportazione.
/// </summary>
public sealed class Mixer : IDisposable
{
    private sealed record Voce(OndaAudio Onda, long Da, long A, long Inizio, double Volume, long Entrata, long Uscita);

    private readonly List<Voce> _voci = [];
    private readonly Dictionary<string, OndaAudio> _onde = [];
    private float[] _appoggio = [];

    public long Campioni { get; }

    private Mixer(Progetto p, IReadOnlyDictionary<string, string> file)
    {
        var linea = new LineaTempo(p);
        long perFotogramma = OndaAudio.Frequenza / p.Fps;
        Campioni = linea.Durata * perFotogramma;

        for (var i = 0; i < linea.Tratti.Count; i++)
        {
            var t = linea.Tratti[i];
            if (!Suona(p, t.Clip)) continue;
            var uscita = i + 1 < linea.Tratti.Count ? linea.Tratti[i + 1].Dissolvenza : p.AlNero;
            var entrata = i == 0 ? p.DalNero : t.Dissolvenza;
            _voci.Add(new Voce(Onda(t.Clip.Materiale), t.Da * perFotogramma, t.A * perFotogramma, t.Clip.Inizio * perFotogramma,
                t.Clip.Volume, entrata * perFotogramma, uscita * perFotogramma));
        }
        foreach (var a in p.Audio)
        {
            // La musica più lunga del video finisce col video, e la sfumatura si sposta lì.
            var fine = Math.Min(a.Da + a.Durata, linea.Durata);
            if (fine <= a.Da) continue;
            _voci.Add(new Voce(Onda(a.Materiale), a.Da * perFotogramma, fine * perFotogramma, a.Inizio * perFotogramma,
                a.Volume, a.Entrata * perFotogramma, a.Uscita * perFotogramma));
        }

        OndaAudio Onda(string materiale)
        {
            if (!_onde.TryGetValue(materiale, out var o)) _onde[materiale] = o = new OndaAudio(file[materiale]);
            return o;
        }
    }

    private static bool Suona(Progetto p, ClipVideo c) => !c.Muta && c.Volume > 0 && c.Andatura.Normale && p.Materiale(c.Materiale).HaAudio;

    /// <summary>Prepara l'audio dei materiali usati (solo la prima volta) e poi il mixer.</summary>
    public static async Task<Mixer> Crea(Progetto p, CopieLeggere copie, CancellationToken stop = default)
    {
        var servono = p.Video.Where(c => Suona(p, c)).Select(c => c.Materiale).Concat(p.Audio.Select(a => a.Materiale)).Distinct();
        var file = new Dictionary<string, string>();
        foreach (var (id, lavoro) in servono.Select(id => (id, copie.Audio(p.Materiale(id), stop))).ToList())
            file[id] = await lavoro;
        return new Mixer(p, file);
    }

    /// <summary>Riempie «dove» (stereo) a partire dal campione indicato.</summary>
    public void Mescola(long primo, Span<float> dove)
    {
        dove.Clear();
        var quanti = dove.Length / OndaAudio.Canali;
        foreach (var v in _voci)
        {
            var da = Math.Max(primo, v.Da);
            var a = Math.Min(primo + quanti, v.A);
            if (a <= da) continue;
            var n = (int)(a - da) * OndaAudio.Canali;
            if (_appoggio.Length < n) _appoggio = new float[n];
            var pezzo = _appoggio.AsSpan(0, n);
            v.Onda.Leggi(v.Inizio + da - v.Da, pezzo);
            var uscita = dove[((int)(da - primo) * OndaAudio.Canali)..];
            var sfuma = da - v.Da < v.Entrata || v.A - a < v.Uscita;
            for (var i = 0; i < n; i += 2)
            {
                var g = v.Volume;
                if (sfuma) g *= Sfumatura(v, da + i / 2);
                uscita[i] += (float)(pezzo[i] * g);
                uscita[i + 1] += (float)(pezzo[i + 1] * g);
            }
        }
        foreach (ref var x in dove) x = Math.Clamp(x, -1f, 1f);
    }

    /// <summary>Curva a potenza costante: a metà della dissolvenza il volume non cala.</summary>
    private static double Sfumatura(Voce v, long campione)
    {
        var g = 1.0;
        if (v.Entrata > 0 && campione - v.Da < v.Entrata) g *= Math.Sin(Math.PI / 2 * (campione - v.Da) / v.Entrata);
        if (v.Uscita > 0 && v.A - campione < v.Uscita) g *= Math.Sin(Math.PI / 2 * (v.A - campione) / v.Uscita);
        return g;
    }

    public void Dispose()
    {
        foreach (var o in _onde.Values) o.Dispose();
    }
}
