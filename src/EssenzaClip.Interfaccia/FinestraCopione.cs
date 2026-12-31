using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Il copione: proporre le scene, guardare lo storyboard, metterlo nel montaggio.</summary>
public sealed partial class FinestraPrincipale
{
    private readonly ToggleButton _bottoneStoryboard = new() { Content = "Storyboard", Focusable = false, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    /// <summary>Sempre in vista quando è acceso: non si deve scambiare per il video vero.</summary>
    private readonly Border _targa = new()
    {
        Background = Tinte.Ambra, CornerRadius = new CornerRadius(3), Padding = new Thickness(10, 3), Margin = new Thickness(18, 10), IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        Child = new TextBlock { Text = "STORYBOARD", Foreground = Tinte.Fondo, FontWeight = FontWeight.SemiBold },
    };
    private bool _storyboard;
    /// <summary>Quello che si guarda nell'anteprima: il montaggio, oppure lo storyboard calcolato da lui.</summary>
    private Progetto _visto = new();

    internal bool StoryboardAcceso => _storyboard;
    internal Progetto Visto => _visto;
    internal ToggleButton BottoneStoryboard => _bottoneStoryboard;

    private static bool HaScene(Progetto p) => p.Copione is { Scene.Count: > 0 };

    private void CollegaCopione()
    {
        ToolTip.SetTip(_bottoneStoryboard, "Guarda immagini e clip del copione a tempo di musica, al posto del video");
        _bottoneStoryboard.Click += (_, _) => MostraStoryboard(!_storyboard);
        _proprieta.ProponiScene += async () => await ProponiScene();
        _proprieta.Monta += async () => await MontaCopione();
        _proprieta.TogliCopione += async () => await TogliTuttoIlCopione();
        _proprieta.KeyFrame += async (scena, ripresa) => await ScegliKeyFrame(scena, ripresa);
        _proprieta.AltraVersione += async ripresa => await ScegliAlternative(ripresa);
        _proprieta.Accendi += AccendiAlternativa;
        _tempo.Accendi += AccendiAlternativa;
        _tempo.AlternativaScelta += id => { if (_pannello.IsVisible) MostraPannello(false); _proprieta.ScegliRipresa(id); };
        _proprieta.Gira += GuardaPassaggio;
        _proprieta.Vai += f => { LasciaSagoma(); _giro = null; Riproduttore?.Vai(f); AggiornaTempi(); };
    }

    private Progetto DaVedere(Progetto p)
    {
        if (!_storyboard) return p;
        try { return Storyboard.Calcola(p); }
        catch (ErroreMontaggio) { return p; } // senza musica non c'è ancora niente da mostrare
    }

    /// <summary>Appena nasce il copione, o se la linea Video è vuota, c'è da guardare solo lo storyboard. Montato il video, si guarda il video.</summary>
    private void DecidiStoryboard(Progetto prima, Progetto p, bool nuovo)
    {
        if (!HaScene(p)) _storyboard = false;
        else if (p.Video.Count == 0 && (nuovo || !HaScene(prima) || prima.Video.Count > 0)) _storyboard = true;
        else if (nuovo || (p.Video.Count > 0 && prima.Video.Count == 0)) _storyboard = false;
        SegnaStoryboard(p);
    }

    private void SegnaStoryboard(Progetto p)
    {
        _bottoneStoryboard.IsVisible = HaScene(p);
        AllargaDestra();
        _bottoneStoryboard.IsChecked = _targa.IsVisible = _tempo.ConStoryboard = _storyboard;
        _testi.IsVisible = !_storyboard; // sullo storyboard le scritte si leggono e basta
        _visto = DaVedere(p);
    }

    /// <summary>Per scrivere il copione serve più spazio che per spostare un cursore.</summary>
    private void AllargaDestra() => _colonnaDestra.Width = new GridLength(_pannello.IsVisible ? 360 : HaScene(_progetto) ? 340 : 270);

    internal void MostraStoryboard(bool si)
    {
        FineScrittura();
        var acceso = si && HaScene(_progetto);
        if (acceso != _storyboard && Riproduttore is { } r)
        {
            _storyboard = acceso;
            SegnaStoryboard(_progetto);
            r.Aggiorna(_visto);
            r.Vai(_tempo.Testina);
            MostraScelta();
            AggiornaTempi();
        }
        _bottoneStoryboard.IsChecked = _storyboard;
    }

    /// <summary>Il pezzo che gira da solo intorno a un passaggio.</summary>
    private (int Da, int A)? _giro;
    internal bool InGiro => _giro is not null;

    /// <summary>Un passaggio si giudica vedendolo più volte con la musica: un secondo prima, un secondo dopo, e da capo.</summary>
    /// <param name="id">La clip o la ripresa che entra; vuoto = il passaggio più vicino alla testina.</param>
    internal void GuardaPassaggio(string? id)
    {
        FineScrittura();
        if (id is not null) MostraStoryboard(_progetto.Video.All(c => c.Id != id));
        var tratti = new LineaTempo(_visto).Tratti;
        var i = id is null ? (tratti.Count < 2 ? -1 : Enumerable.Range(1, tratti.Count - 1).MinBy(k => Math.Abs(tratti[k].Da - _tempo.Testina)))
            : _storyboard ? Storyboard.Quadri(_progetto).ToList().FindIndex(q => q.Ha(id)) : _progetto.IndiceClip(id);
        if (i < 1) return;
        var t = tratti[i];
        _giro = (Math.Max(0, t.Da - _progetto.Fps), Math.Min(tratti[^1].A, t.Da + t.Dissolvenza + _progetto.Fps));
        Rigira();
    }

    private async void Rigira()
    {
        if (_giro is not { } g || Riproduttore is not { } r) return;
        r.Vai(g.Da);
        try { await r.Riproduci(Muto, g.A); }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { _giro = null; Dici(e.Message); }
        if (_giro is null) r.Pausa(); // fermato mentre si preparava il suono
        AggiornaTempi();
    }

    private void FermaMusica()
    {
        _giro = null;
        Riproduttore?.Pausa();
    }

    /// <summary>La casella di un'alternativa. Per confrontare a tempo di musica, se suonava continua a suonare.</summary>
    internal void AccendiAlternativa(string id, bool accesa)
    {
        if (Riproduttore is not { } r) return;
        var suonava = r.InMoto;
        Esegui(new AccendiAlternativa(id, accesa));
        // Accesa ma non in vista non servirebbe: si passa allo storyboard, sulla sua ripresa.
        if (accesa) MostraStoryboard(true);
        if (Storyboard.Quadri(_progetto).FirstOrDefault(q => q.Ha(id)) is { } q && !suonava && (_tempo.Testina < q.Da || _tempo.Testina >= q.Da + q.Durata)) { r.Vai(q.Da); AggiornaTempi(); }
        if (suonava && !r.InMoto) _ = PlayPausa();
    }

    private Scena? ScenaScelta => _progetto.Copione?.Scene.Find(s => s.Id == _tempo.Scelto);

    private void ScriviScena(string id)
    {
        _tempo.Scegli(id);
        if (_pannello.IsVisible) MostraPannello(false);
        _proprieta.ScriviScena();
    }

    private void ScambiaScelta(Scena s, int passo)
    {
        var scene = _progetto.Copione!.Scene;
        var i = scene.IndexOf(s) + passo;
        if (i >= 0 && i < scene.Count) Esegui(new ScambiaScene(s.Id, scene[i].Id));
    }

    private async Task ProponiScene()
    {
        FineScrittura();
        if (_progetto.Audio.Count == 0) { Dici("Prima metti la musica nella linea Audio."); return; }
        var rifai = HaScene(_progetto);
        if (rifai && await Dialoghi.Domanda(this, "Rifare le scene?", "Le scene di adesso, con quello che c'è scritto e i key frame, vengono sostituite. La scheda resta. Si può tornare indietro con Annulla.", "Rifai le scene") != 0) return;
        // Senza testi non c'è niente da seguire: si parte da una scena sola.
        var strofe = _progetto.Testi.Count == 0 ? "" : await Dialoghi.Strofe(this);
        if (strofe is not null) Proponi(strofe, rifai);
    }

    internal void Proponi(string strofe, bool rifai)
    {
        var prima = _progetto.Copione;
        Esegui(new ProponiCopione(strofe, rifai));
        if (ReferenceEquals(prima, _progetto.Copione)) return; // non riuscito: il perché è già scritto
        var n = _progetto.Copione!.Scene.Count;
        Dici(_progetto.Testi.Count == 0 ? "Una scena sola, da dividere tu. Con i testi a tempo le trovo io." : $"{(n == 1 ? "1 scena" : $"{n} scene")}: è una proposta, spostale e dividile come vuoi.");
    }

    private async Task MontaCopione()
    {
        FineScrittura();
        var accese = Storyboard.Quadri(_progetto).Where(q => q.Ripresa?.Accesa() is not null).Select(q => q.Nome).ToList();
        var come = accese.Count == 0 ? 0 : await Dialoghi.Domanda(this, "Stai guardando delle alternative", $"Le hai accese in: {string.Join(", ", accese)}. Nel montaggio va solo la traccia principale. Vuoi che diventino loro le principali?",
            "Sì, scambiale e monta", "No, monta le principali");
        if (come < 0) return;
        var conAccese = come == 0 ? ConAccese.Scambia : ConAccese.Principali;
        if (_progetto.Video.Count > 0 && Storyboard.Mancanti(DaMontare(conAccese)).Count == 0 &&
            await Dialoghi.Domanda(this, "La linea Video è già piena", "I key frame prendono il posto delle clip che ci sono adesso. Si può tornare indietro con Annulla.", "Sostituisci le clip") != 0) return;
        Monta(conAccese);
    }

    /// <summary>Uno scambio può riempire una principale vuota: quello che manca si guarda com'è dopo.</summary>
    private Progetto DaMontare(ConAccese accese) => accese != ConAccese.Scambia ? _progetto
        : Scene.Riprese(_progetto).Select(r => r.Accesa()).OfType<Alternativa>().ToList().Aggregate(_progetto, (p, a) => new ScambiaAlternativa(a.Ripresa.Id).Applica(p));

    internal void Monta(ConAccese accese = ConAccese.Scambia)
    {
        // Il numero basta: gli id servono a Claude, non all'utente.
        if (Storyboard.Mancanti(DaMontare(accese)) is { Count: > 0 } vuote) { Dici($"Manca ancora il key frame {(vuote.Count == 1 ? "nella scena" : "nelle scene")} {string.Join(", ", vuote.Select(v => v.Numero))}."); return; }
        var prima = _progetto.Video;
        Esegui(new MontaStoryboard(null, true, accese));
        if (ReferenceEquals(prima, _progetto.Video)) return;
        MostraStoryboard(false);
        Dici($"I key frame sono nella linea Video: {_progetto.Video.Count} clip.");
    }

    private async Task TogliTuttoIlCopione()
    {
        FineScrittura();
        if (await Dialoghi.Domanda(this, "Togliere il copione?", "Spariscono scheda, scene e quello che c'è scritto. Immagini, musica e linea Video restano. Si può tornare indietro con Annulla.", "Togli il copione") == 0) Esegui(new TogliCopione());
    }

    private static readonly FilePickerFileType TipoRiprese = new("Immagini e clip") { Patterns = [.. InfoMedia.Immagini.Concat(InfoMedia.Video).Select(e => "*" + e)] };

    private async Task ScegliAlternative(string ripresa)
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Scegli l'altra versione", AllowMultiple = true, FileTypeFilter = [TipoRiprese] });
        if (scelti.Count == 0) return;
        try { Esegui(new ImportaAlternative(ripresa, [.. scelti.Select(f => InfoMedia.Leggi(f.Path.LocalPath))])); }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }

    private async Task ScegliKeyFrame(string scena, string? ripresa)
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Scegli l'immagine o la clip", AllowMultiple = ripresa is null, FileTypeFilter = [TipoRiprese] });
        if (scelti.Count == 0) return;
        try { Esegui(new MettiKeyFrame(scena, [.. scelti.Select(f => InfoMedia.Leggi(f.Path.LocalPath))], ripresa)); }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }
}
