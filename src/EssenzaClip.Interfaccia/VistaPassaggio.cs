using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Come si passa da una clip all'altra: uguale per tutto il video, per una clip e per una ripresa.</summary>
internal sealed partial class VistaProprieta
{
    /// <summary>Far girare un passaggio con la musica. Vuoto = quello più vicino alla riga d'ambra.</summary>
    public event Action<string?>? Gira;

    private static readonly (string, TipoTransizione?)[] Passaggi =
        [("Stacco", null), .. Enum.GetValues<TipoTransizione>().Select(t => (t == TipoTransizione.Nero ? "Dal nero o bianco" : Transizione.Nome(t), (TipoTransizione?)t))];

    private static readonly (string, string)[] NeriEBianchi =
        [("#000000", "nero puro"), ("#1A110A", "nero caldo"), ("#0A1222", "nero notte"), ("#08190F", "nero verde"), ("#202022", "grafite"),
         ("#FFFFFF", "bianco puro"), ("#FFF3DC", "avorio"), ("#E4EFFF", "ghiaccio"), ("#DDFBEA", "bianco verde"), ("#E9E0D0", "carta")];
    private static readonly (string, string)[] Lampi =
        [("#FFFFFF", "bianco puro"), ("#FFF3DC", "avorio"), ("#E4EFFF", "ghiaccio"), ("#4DE6A0", "verde monitor"), ("#FFB040", "ambra"),
         ("#FF4030", "rosso"), ("#FF7FA8", "rosa"), ("#A870FF", "viola"), ("#50A8FF", "azzurro"), ("#40E0E0", "acqua")];
    private static readonly (string, string)[] Luci =
        [("#FF8C3C", "ambra"), ("#FFC848", "oro"), ("#FF4030", "rosso"), ("#FF6E9C", "rosa"), ("#A060FF", "viola"),
         ("#3C90FF", "azzurro"), ("#30D8D8", "acqua"), ("#4DE6A0", "verde monitor"), ("#FFE2B8", "candela"), ("#FFFFFF", "bianco puro")];

    /// <param name="id">La clip o la ripresa che entra; vuoto = tutto il video.</param>
    private void Passaggio(Progetto p, string titolo, string? id, Transizione t, int durata)
    {
        Etichetta(titolo);
        Griglia(2, Passaggi, durata == 0 ? null : t.Tipo, tipo => tipo is null ? new ImpostaTransizione(id, Durata: 0) : new ImpostaTransizione(id, tipo));
        if (durata > 0)
        {
            if (Transizione.HaVerso(t.Tipo))
                Griglia(4, [("←", Verso.Sinistra), ("→", Verso.Destra), ("↑", Verso.Alto), ("↓", Verso.Basso)], t.Verso, v => new ImpostaTransizione(id, Verso: v));
            Cursore("Quanto dura", 0.1, 3, p.Secondi(durata), v => $"{v:0.0} s", v => new ImpostaTransizione(id, Durata: p.Fotogrammi(v)));
            if (Transizione.HaForza(t.Tipo))
                Cursore(t.Tipo switch
                {
                    TipoTransizione.Sfocatura => "Quanto sfoca", TipoTransizione.Tendina => "Quanto è morbido il bordo", TipoTransizione.Scivola => "Quanta scia", _ => "Quanta luce",
                }, 0, 2, t.Forza, Percento, v => new ImpostaTransizione(id, Forza: v), 0.05);
            if (t.ColoreVero() is { } colore)
                Colore(colore, c => new ImpostaTransizione(id, Colore: c), "Colore", t.Tipo switch { TipoTransizione.Nero => NeriEBianchi, TipoTransizione.Lampo => Lampi, _ => Luci });
        }
        if (id is not null || p.Video.Count > 1 || Storyboard.Quadri(p).Count > 1) Pulsante("Guarda il passaggio", () => Gira?.Invoke(id), "Gira da solo, con la musica. Spazio per fermare");
    }

    private void PassaggioDellaRipresa(Progetto p, Ripresa r)
    {
        var quadri = Storyboard.Quadri(p);
        var i = quadri.ToList().FindIndex(q => q.Ripresa?.Id == r.Id);
        if (i < 1) return;
        var (t, durata) = (r.Transizione ?? p.TransizioneNuove, r.Dissolvenza ?? p.DissolvenzaNuove);
        Passaggio(p, $"Passaggio dalla {quadri[i - 1].Nome} alla {quadri[i].Nome}", r.Id, t, durata);
        if (Storyboard.Entra(p, quadri, i) is var vera && vera < durata) Nota($"La ripresa è corta: il passaggio dura {p.Secondi(vera):0.0} secondi.", Tinte.Secondario);
        if (r.Dissolvenza is null) Nota("Come tutto il video.", Tinte.Secondario);
        else Pulsante("Come tutto il video", () => Fatto?.Invoke(new ImpostaTransizione(r.Id, ComeTutto: true), null));
        Pulsante("Usa per tutte", () => Fatto?.Invoke(new ImpostaTransizione(null, t.Tipo, durata, t.Verso, AncheLeRiprese: true, Colore: t.ColoreVero(), Forza: t.Forza), null), "Questo passaggio fra tutte le riprese, e fra le clip della linea Video");
    }
}
