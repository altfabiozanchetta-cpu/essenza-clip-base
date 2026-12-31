using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Velocità, al contrario e accelerazione: uguali per le clip del video e per le riprese del copione.</summary>
internal sealed partial class VistaProprieta
{
    private void Passo(string id, Andatura a, string titolo)
    {
        Etichetta(titolo);
        Scelte(("Lenta", a.Velocita == 0.5, new ImpostaAndatura(id, 0.5)), ("Normale", a.Velocita == 1, new ImpostaAndatura(id, 1)), ("Veloce", a.Velocita == 2, new ImpostaAndatura(id, 2)));
        Cursore("Quanto va veloce", 0.1, 4, a.Velocita, v => $"{v:0.##}×", v => new ImpostaAndatura(id, Math.Round(v, 2)), 0.05);
        Interruttore("Al contrario", a.AlContrario, v => new ImpostaAndatura(id, AlContrario: v));
        Etichetta("Cambio di passo");
        const double solita = Andatura.AccelerazioneSolita;
        Scelte(("Costante", a.Accelerazione == 0, new ImpostaAndatura(id, Accelerazione: 0)));
        Scelte(("Piano, poi veloce", a.Accelerazione > 0, new ImpostaAndatura(id, Accelerazione: solita)), ("Veloce, poi piano", a.Accelerazione < 0, new ImpostaAndatura(id, Accelerazione: -solita)));
        if (a.Accelerazione != 0) Cursore("Quanto cambia", 0.1, Andatura.AccelerazioneMassima, Math.Abs(a.Accelerazione), v => $"da {a.Velocita * (1 - v):0.##}× a {a.Velocita * (1 + v):0.##}×", v => new ImpostaAndatura(id, Accelerazione: Math.Sign(a.Accelerazione) * Math.Round(v, 2)), 0.05);
    }
}

/// <summary>Super still: una parte resta sospesa, il resto si muove con la velocità scelta qui sopra.</summary>
internal sealed partial class VistaProprieta
{
    public event Action<string>? DisegnaSagoma;
    /// <summary>Resta fermo il fotogramma dove sta la riga d'ambra.</summary>
    public event Action<string>? FermaQui;

    /// <summary>La clip o la ripresa che il pannello mostra adesso, se ha un super still.</summary>
    public string? ConStill { get; private set; }

    private void Sospeso(string id, SuperStill? s, Materiale m)
    {
        var fps = _progetto.Fps;
        Etichetta("Super still");
        if (s is null)
        {
            Pulsante("Super still…", () => DisegnaSagoma?.Invoke(id), "Ferma l'immagine dove sta la riga d'ambra, poi disegna la sagoma della figura");
            Nota("Una parte resta sospesa, il resto si muove. La camera deve essere ferma. Disegna la sagoma un poco larga: se la figura ondeggia, dietro non deve spuntare.", Tinte.Secondario);
            return;
        }
        ConStill = id;
        Etichetta("Chi resta fermo");
        Scelte(("Soggetto", !s.SfondoFermo, new ImpostaSuperStill(id, s with { SfondoFermo = false })), ("Sfondo", s.SfondoFermo, new ImpostaSuperStill(id, s with { SfondoFermo = true })));
        var ultimo = m.Fotogrammi(fps) - 1;
        Cursore("Istante fermo", 0, (double)ultimo / fps, (double)s.Istante / fps, v => $"{v:0.00} s", v => new ImpostaSuperStill(id, s with { Istante = Math.Clamp((int)Math.Round(v * fps), 0, ultimo) }), 1.0 / fps);
        Pulsante("Ferma dove sta la riga d'ambra", () => FermaQui?.Invoke(id));
        Cursore("Bordo sfumato", 0, SuperStill.BordoMassimo, s.Bordo, v => $"{v * 100:0.0}%", v => new ImpostaSuperStill(id, s with { Bordo = Math.Round(v, 3) }), 0.002);
        Nota("Trascina i punti della sagoma. Tira la linea per aggiungerne uno, doppio clic su un punto per toglierlo.", Tinte.Secondario);
        Pulsante("Ridisegna la sagoma…", () => DisegnaSagoma?.Invoke(id));
        Pulsante("Togli il super still", () => Fatto?.Invoke(new ImpostaSuperStill(id, null), null));
    }
}
