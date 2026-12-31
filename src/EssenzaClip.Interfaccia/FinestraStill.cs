using Avalonia;
using Avalonia.Input;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>Super still: disegnare la sagoma sull'anteprima e ritoccarla.</summary>
public sealed partial class FinestraPrincipale
{
    private readonly VistaStill _still;
    internal VistaStill Still => _still;
    /// <summary>Si sta disegnando: per quale clip o ripresa, quale fotogramma resta fermo, e com'era prima.</summary>
    private (string Id, SuperStill Base)? _sagoma;

    private void CollegaStill()
    {
        _proprieta.DisegnaSagoma += DisegnaSagoma;
        _proprieta.FermaQui += id =>
        {
            if (StillDi(id) is { } s && TrattoDi(id) is { } t) Esegui(new ImpostaSuperStill(id, s with { Istante = NelFile(t, DentroIl(t)) }));
        };
        _still.Chiusa += punti =>
        {
            if (_sagoma is not { } d) return;
            var dove = Riproduttore?.Posizione;
            Esegui(new ImpostaSuperStill(d.Id, d.Base with { Sagoma = [.. punti] }), dove);
        };
        _still.Cambiata += (punti, finito) =>
        {
            if (_proprieta.ConStill is not { } id || StillDi(id) is not { } s) return;
            var c = new ImpostaSuperStill(id, s with { Sagoma = [.. punti] });
            if (finito) Esegui(c, _inProva ? Riproduttore?.Posizione : null); else ProvaComando(c, id);
        };
        _still.Persa += () => { FineProva(); MostraStill(); };
    }

    private SuperStill? StillDi(string id) => _progetto.Video.Find(c => c.Id == id) is { } v ? v.Still : Scene.Riprese(_progetto).FirstOrDefault(r => r.Id == id)?.Still;

    /// <summary>Dove sta, in quello che si guarda adesso. Vuoto se non si vede.</summary>
    private Tratto? TrattoDi(string id)
    {
        if (!_storyboard) return new LineaTempo(_progetto).Tratti.FirstOrDefault(t => t.Clip.Id == id);
        var quadri = Storyboard.Quadri(_progetto);
        var i = quadri.ToList().FindIndex(q => q.Ha(id));
        if (i < 0 || quadri[i].Ripresa is not { } r || (r.Accesa()?.Ripresa ?? r).Id != id) return null;
        var tratti = new LineaTempo(_visto).Tratti;
        return i < tratti.Count ? tratti[i] : null;
    }

    /// <summary>La testina, se è dentro la clip e fuori dal passaggio; altrimenti il primo punto buono.</summary>
    private int DentroIl(Tratto t) => _tempo.Testina is var f && f >= t.Da + t.Dissolvenza && f < t.A ? f : Math.Min(t.Da + t.Dissolvenza, t.A - 1);

    private int NelFile(Tratto t, int f)
    {
        var file = _progetto.Materiale(t.Clip.Materiale).Fotogrammi(_progetto.Fps);
        return Math.Clamp((int)t.Clip.Andatura.NelFile(t.Clip.Inizio, t.Clip.Durata, file, f - t.Da), 0, file - 1);
    }

    private Rect Parte(Tratto t, int f)
    {
        var (x, y, l, a) = Compositore.Dove(_visto, t, _progetto.Larghezza, _progetto.Altezza, f);
        return new Rect(x / _progetto.Larghezza, y / _progetto.Altezza, l / _progetto.Larghezza, a / _progetto.Altezza);
    }

    internal void DisegnaSagoma(string id)
    {
        FineScrittura();
        FermaMusica();
        LasciaSagoma();
        // Una ripresa si vede solo nello storyboard.
        if (_storyboard == _progetto.Video.Any(c => c.Id == id)) MostraStoryboard(!_storyboard);
        if (TrattoDi(id) is not { } t) { Dici("Questa clip adesso non si vede. Se è un'alternativa, accendila con la sua casella."); return; }
        var f = DentroIl(t);
        var prima = StillDi(id);
        var fermo = (prima ?? new SuperStill { Istante = NelFile(t, f) }) with { Sagoma = [] };
        try { Prova(new ImpostaSuperStill(id, fermo).Applica(_progetto), f); }
        catch (ErroreMontaggio e) { Dici(e.Message); return; }
        _sagoma = (id, fermo);
        _still.Comincia(Parte(t, f));
        _tempo.Focus();
    }

    /// <summary>Smette di disegnare: torna tutto com'era.</summary>
    private void LasciaSagoma()
    {
        if (_sagoma is null) return;
        _sagoma = null;
        _still.Lascia();
        FineProva();
    }

    private void MostraStill()
    {
        // Mentre si muove un cursore il contorno si toglie: si guarda il bordo.
        if (Riproduttore is not { } r || _sagoma is not null || _still.Trascina) return;
        var id = _proprieta.IsVisible && !r.InMoto && !_inProva ? _proprieta.ConStill : null;
        var f = r.Posizione;
        if (id is null || StillDi(id) is not { } s || TrattoDi(id) is not { } t || f < t.Da || f >= t.A) _still.Mostra(null, null);
        else _still.Mostra(s, Parte(t, f));
    }

    private bool TastiSagoma(KeyEventArgs e)
    {
        if (_sagoma is null) return false;
        switch (e.Key)
        {
            case Key.Escape: LasciaSagoma(); return true;
            case Key.Enter: _still.Chiudi(); return true;
            case Key.Delete or Key.Back: _still.TogliUltimo(); return true;
            case Key.Z when e.KeyModifiers == KeyModifiers.Control: _still.TogliUltimo(); return true;
            default: return false;
        }
    }
}
