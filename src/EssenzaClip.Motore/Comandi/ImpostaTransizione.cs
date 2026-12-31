using System.Collections.Immutable;
using System.Text.RegularExpressions;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Motore.Comandi;

/// <summary>
/// Come si passa da una clip all'altra, nel montaggio o nello storyboard.
/// Se c'è la musica le clip restano dove sono: si allunga solo quella che esce, così versi e labiale non si spostano.
/// </summary>
/// <param name="Id">La clip o la ripresa che entra; vuoto = tutto il video, anche quello che si aggiungerà.</param>
/// <param name="Tipo">Vuoto = resta quello che c'è.</param>
/// <param name="Durata">Fotogrammi; 0 = stacco netto. Vuoto = resta com'è; se si cambia tipo, quella solita del tipo.</param>
/// <param name="AncheLeRiprese">Solo per tutto il video: anche le riprese con un passaggio scelto a parte.</param>
/// <param name="ComeTutto">Solo per una ripresa: torna a seguire tutto il video.</param>
/// <param name="Colore">#RRGGBB, per dal nero, lampo e luce. Vuoto = resta il suo; se si cambia tipo, quello solito.</param>
/// <param name="Forza">Da 0 a 2, 1 = normale. Vuoto = come il colore.</param>
public sealed partial record ImpostaTransizione(string? Id = null, TipoTransizione? Tipo = null, int? Durata = null, Verso? Verso = null, bool AncheLeRiprese = false, bool ComeTutto = false,
    string? Colore = null, double? Forza = null) : Comando
{
    public override string Descrizione => Id is null ? "Passaggio fra tutte le clip" : "Passaggio fra due clip";

    public override Progetto Applica(Progetto p)
    {
        if (Durata < 0) throw new ErroreMontaggio("Un passaggio non può durare meno di zero.");
        if (Forza is < 0 or > 2) throw new ErroreMontaggio("La forza di un passaggio va da 0 a 2 (1 = normale).");
        if (Colore is not null && !Esadecimale().IsMatch(Colore)) throw new ErroreMontaggio("Il colore si scrive come #RRGGBB, per esempio #4DE6A0.");
        if (Id is null) return Tutte(p);
        if (Scene.Principale(p, Id) is { } ripresa) return UnaRipresa(p, ripresa);
        var i = p.IndiceClip(Id);
        if (i == 0) throw new ErroreMontaggio("È la prima clip: prima non c'è niente da cui passare.");
        var (t, d) = Nuova(p, p.Video[i].Transizione, p.Video[i].Dissolvenza);
        return Metti(p, k => k == i ? (t, d) : null);
    }

    private (Transizione, int) Nuova(Progetto p, Transizione t, int durata)
    {
        var tipo = Tipo ?? t.Tipo;
        // Colore e forza parlano del loro effetto: su un altro tipo vorrebbero dire un'altra cosa.
        var base_ = tipo == t.Tipo ? t : new Transizione { Tipo = tipo, Verso = t.Verso };
        var solito = Transizione.ColoreSolito(tipo);
        var colore = Colore?.ToUpperInvariant() ?? base_.Colore;
        return (base_ with { Verso = Verso ?? base_.Verso, Colore = solito is null || colore == solito ? null : colore, Forza = Transizione.HaForza(tipo) ? Forza ?? base_.Forza : 1 }, Durata ?? (Tipo is not null && (tipo != t.Tipo || durata == 0) ? p.Fotogrammi(Transizione.Solita(tipo)) : durata));
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex Esadecimale();

    private Progetto Tutte(Progetto p)
    {
        var (t, d) = Nuova(p, p.TransizioneNuove, p.DissolvenzaNuove);
        p = Metti(p with { TransizioneNuove = t, DissolvenzaNuove = d }, _ => (t, d));
        return AncheLeRiprese ? ConRiprese(p, _ => true, r => r with { Transizione = null, Dissolvenza = null }) : p;
    }

    private Progetto UnaRipresa(Progetto p, Ripresa r)
    {
        if (Storyboard.Quadri(p).FirstOrDefault()?.Ripresa?.Id == r.Id) throw new ErroreMontaggio("È la prima ripresa: prima non c'è niente da cui passare.");
        var (t, d) = Nuova(p, r.Transizione ?? p.TransizioneNuove, r.Dissolvenza ?? p.DissolvenzaNuove);
        return ConRiprese(p, x => x.Id == r.Id, x => ComeTutto ? x with { Transizione = null, Dissolvenza = null } : x with { Transizione = t, Dissolvenza = d });
    }

    private static Progetto ConRiprese(Progetto p, Func<Ripresa, bool> quali, Func<Ripresa, Ripresa> come) => p.Copione is not { } c ? p : p with
    {
        Copione = c with { Scene = [.. c.Scene.Select(s => s with { Riprese = [.. s.Riprese.Select(r => quali(r) ? come(r) : r)] })] },
    };

    /// <param name="nuovo">Il passaggio all'inizio di quella clip; nullo = resta il suo.</param>
    private static Progetto Metti(Progetto p, Func<int, (Transizione T, int Durata)?> nuovo)
    {
        var n = p.Video.Count;
        // Senza musica non c'è niente con cui stare a tempo: le clip si sovrappongono e basta.
        if (p.Audio.Count == 0)
            return p with { Video = [.. p.Video.Select((c, i) => nuovo(i) is { } x ? c with { Transizione = x.T, Dissolvenza = x.Durata } : c)] };

        var tratti = LineaTempo.Calcola(p.Video);
        var video = new ClipVideo[n];
        var dopo = 0; // quanto entra la clip seguente sopra questa
        for (var i = n - 1; i >= 0; i--)
        {
            var c = p.Video[i];
            var x = nuovo(i);
            // Da qui all'inizio della prossima: è quello che non deve cambiare.
            var passo = (i + 1 < n ? tratti[i + 1].Da : tratti[i].A) - tratti[i].Da;
            var durata = passo + dopo;
            var entra = i == 0 ? 0 : Math.Min(x?.Durata ?? tratti[i].Dissolvenza, Math.Min(tratti[i].Da - tratti[i - 1].Da, durata / 2));
            c = c with { Transizione = x?.T ?? c.Transizione, Dissolvenza = i == 0 ? x?.Durata ?? c.Dissolvenza : entra };
            if (durata != c.Durata)
            {
                c = c with { Durata = durata };
                // Se il file non basta, durante il passaggio tiene l'ultimo fotogramma.
                var m = p.Materiale(c.Materiale);
                c = c with { FermaInFondo = m.Tipo == TipoMateriale.Video && !c.Andatura.Basta(c.Inizio, c.Durata, m.Fotogrammi(p.Fps)) };
            }
            video[i] = Controlla(p, c);
            dopo = entra;
        }
        return p with { Video = [.. video] };
    }
}
