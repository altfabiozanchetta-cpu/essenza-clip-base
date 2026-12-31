using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Le regolazioni della clip in trasparenza, nel pannello a destra.</summary>
internal sealed partial class VistaProprieta
{
    /// <summary>Un segnaposto nuovo: da quale fotogramma e per quanto.</summary>
    public event Action<int, int>? AggiungiTrasparenza;
    public event Action<string>? VediTrasparenza;
    /// <summary>Scegliere il file da mettere in questa.</summary>
    public event Action<string>? ClipTrasparente;

    private void InTrasparenza(Progetto p, int da, int a)
    {
        if (a <= da) return;
        Etichetta("In trasparenza");
        foreach (var t in p.Trasparenze.Where(t => t.Da < a && t.Da + t.Durata > da))
            Pulsante($"{Minuti(p, t.Da)} · {(t.Materiale is { } m ? p.Materiale(m).NomeFile : "segnaposto")}", () => { SalvaCampo(); VediTrasparenza?.Invoke(t.Id); }, "Sceglila, per regolarla");
        Pulsante("Aggiungi in trasparenza", () => { SalvaCampo(); AggiungiTrasparenza?.Invoke(da, a - da); }, "Una clip sfumata che emerge sopra la scena, per esempio chi canta. Prima metti il segnaposto, poi la clip");
    }

    private void UnaTrasparenza(Progetto p, ClipTrasparente t)
    {
        ModificaTrasparenza Con(ClipTrasparente nuova) => new(nuova);
        var m = t.Materiale is { } id ? p.Materiale(id) : null;
        var fine = Trasparenze.Fine(p, t);

        Titolo(m?.NomeFile ?? "Segnaposto in trasparenza", $"da {p.Secondi(t.Da):0.0} a {p.Secondi(t.Da + t.Durata):0.0} secondi");
        if (m is null) Nota("Trascina qui la clip dai materiali, sopra la forma. Nel video il segnaposto non si vede.", Tinte.Ambra);
        else if (fine < t.Da + t.Durata)
        {
            Nota($"La clip finisce {p.Secondi(t.Da + t.Durata - fine):0.0} secondi prima del suo spazio, e sparisce lì.", Tinte.Ambra);
            Pulsante("Accorcia lo spazio alla clip", () => Fatto?.Invoke(Con(t with { Durata = Math.Max(1, fine - t.Da) }), t.Id));
        }
        Nota("Trascina la forma per spostarla. Dagli angoli la ingrandisci, dai lati la allarghi o la alzi.", Tinte.Secondario);
        Pulsante(m is null ? "Scegli la clip…" : "Cambia la clip…", () => ClipTrasparente?.Invoke(t.Id), "Posto e regolazioni restano");

        Etichetta("Forma");
        Scelte(("Ellisse", t.Forma == FormaTrasparente.Ellisse, Con(t with { Forma = FormaTrasparente.Ellisse })), ("Rettangolo", t.Forma == FormaTrasparente.Rettangolo, Con(t with { Forma = FormaTrasparente.Rettangolo })));
        var rapporto = RitoccoTrasparenza.Rapporto(p, t);
        (string, bool, Comando) Proporzioni(string nome, double r) => (nome, Math.Abs(rapporto - r) < 0.01, Con(RitoccoTrasparenza.ConRapporto(p, t, r)));
        Scelte(Proporzioni("In piedi", 0.7), Proporzioni(t.Forma == FormaTrasparente.Ellisse ? "Tonda" : "Quadrata", 1), Proporzioni("Sdraiata", 1.5));
        Cursore("Grandezza", 0.1, 2, t.Altezza, Percento, v => Con(RitoccoTrasparenza.Ingrandisci(t, v / t.Altezza, v / t.Altezza)), 0.01);

        Etichetta("Aspetto");
        Cursore("Quanto si vede", 0.05, 1, t.Opacita, Percento, v => Con(t with { Opacita = v }), 0.01);
        Cursore("Bordo sfumato", 0, 1, t.Bordo, Percento, v => Con(t with { Bordo = v }), 0.01);
        Cursore("Morbidezza", 0, 1, t.Morbidezza, v => v < 0.005 ? "nitida" : Percento(v), v => Con(t with { Morbidezza = v }), 0.01);
        Interruttore("Togli il nero", t.TogliNero, v => Con(t with { TogliNero = v }));
        if (t.TogliNero) Nota("Sparisce il fondo nero e la figura diventa luce. Sopra una scena chiara si vede poco.", Tinte.Secondario);

        if (m is not null)
        {
            var q = t.Inquadratura;
            ModificaTrasparenza Inquadra(Inquadratura nuova) => Con(t with { Inquadratura = nuova });
            Etichetta("Dentro la forma");
            Cursore("Ingrandimento", 1, Math.Max(4, q.Zoom), q.Zoom, v => $"{v:0.00}×", v => Inquadra(q with { Zoom = v }), 0.01);
            Cursore("Da sinistra a destra", 0, 1, q.CentroX, Percento, v => Inquadra(q with { CentroX = v }), 0.01);
            Cursore("Dall'alto in basso", 0, 1, q.CentroY, Percento, v => Inquadra(q with { CentroY = v }), 0.01);
        }

        Etichetta("Quando");
        Cursore("Appare in", 0, 5, p.Secondi(t.Entrata), Secondi, v => Con(t with { Entrata = p.Fotogrammi(v) }));
        Cursore("Sparisce in", 0, 5, p.Secondi(t.Uscita), Secondi, v => Con(t with { Uscita = p.Fotogrammi(v) }));
        if (m is { Tipo: TipoMateriale.Video })
        {
            var ultimo = m.Fotogrammi(p.Fps) - 1;
            Cursore("Comincia dal secondo", 0, p.Secondi(ultimo), p.Secondi(t.Inizio), v => $"{v:0.00} s", v => Con(t with { Inizio = Math.Min(p.Fotogrammi(v), ultimo) }), 1.0 / p.Fps);
        }
        Nota("Sulla linea del tempo la trascini e la tiri dai bordi. Tirando l'inizio, la clip resta a tempo con la musica.", Tinte.Secondario);
        Pulsante("Togli (Canc)", () => Fatto?.Invoke(new TogliTrasparenza(t.Id), null));
    }
}
