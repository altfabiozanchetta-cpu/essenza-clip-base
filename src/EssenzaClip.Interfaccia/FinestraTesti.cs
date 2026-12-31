using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Le scritte: scriverle sull'immagine, incollarne tante, metterle a tempo ascoltando la musica.</summary>
public sealed partial class FinestraPrincipale
{
    internal const string Segnaposto = "Scrivi qui";
    private const string ComeFinire = "Scrivi. Esc o un clic fuori per finire.";

    /// <summary>
    /// La casella vera che riceve la tastiera: non si vede, ma così accenti, incolla, selezione e scrittura cinese funzionano come in ogni programma.
    /// Quello che si legge lo disegna il compositore, già com'è nel video.
    /// </summary>
    private readonly TextBox _casella = new()
    {
        Opacity = 0, IsHitTestVisible = false, IsVisible = false, AcceptsReturn = true, NewLine = "\n", MaxLength = RegoleTesto.LettereMassime,
        Width = 300, Height = 60, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
    };

    private string? _scrivo;
    private bool _testoNuovo, _cambioCasella, _invioGiu;
    private (List<string> Id, List<int> Inizi)? _aTempo;

    internal TextBox Casella => _casella;
    internal VistaTesti Testi => _testi;
    internal bool StoScrivendo => _scrivo is not null;

    private void CollegaTesti()
    {
        _testi.Scelto += id => { if (id != _scrivo) FineScrittura(); _tempo.Scegli(id); };
        _testi.InProva += c => ProvaComando(c, null);
        _testi.Fatto += c => Esegui(c);
        _testi.ProvaFinita += FineProva;
        _testi.Scrivi += Scrivi;
        _testi.Cursorato += (da, a) => { MettiCursore(da, a); _casella.Focus(); };
        _vista.DoppioClic += (x, y) => { if (!_storyboard) NuovoTesto(x, y); };
        _tempo.Scrivi += id => { if (_progetto.Testi.Any(t => t.Id == id)) Scrivi(id, int.MaxValue); else ScriviScena(id); };
        _proprieta.NuovoTesto += () => NuovoTesto();
        _proprieta.IncollaRighe += async () => await IncollaRighe();
        _proprieta.ATempo += CominciaATempo;
        _proprieta.SalvaStile += SalvaStile;
        _proprieta.StileNuovo += async a => await StileNuovo(a);

        AddHandler(KeyUpEvent, (_, e) => { if (e.Key == Key.Enter) _invioGiu = false; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _casella.PropertyChanged += (_, e) =>
        {
            if (_scrivo is null || _cambioCasella) return;
            if (e.Property == TextBox.TextProperty) MostraScritto();
            else if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty) MostraCursore();
        };
        // Passando a un altro programma si resta a scrivere; cliccando altrove nella finestra si è finito.
        _casella.LostFocus += (_, _) => { if (_scrivo is not null && IsActive) FineScrittura(); };
    }

    // ───────────── Scrivere sull'immagine ─────────────

    /// <summary>Una scritta nuova dove sta la riga d'ambra, subito pronta da scrivere. Con un doppio clic nasce lì dove si è cliccato.</summary>
    internal void NuovoTesto(double? x = null, double? y = null)
    {
        MostraStoryboard(false); // si scrive sul video, non sullo storyboard
        FermaMusica();
        AggiornaTempi();
        var p = _progetto;
        var durata = RegoleTesto.DurataGiusta(p, Segnaposto);
        var fine = new LineaTempo(p).Durata;
        // Proprio in fondo al video non resterebbe il tempo di leggere: si parte un poco prima.
        var da = fine > 0 && fine - _tempo.Testina < p.Fps ? Math.Max(0, fine - durata) : _tempo.Testina;
        // Si riparte dallo stile dell'ultimo testo aggiunto: di solito si vuole lo stesso.
        var stile = StiliTesto.Trova(p, p.Testi.FindLast(t => !StiliTesto.Uguali(t.Stile, StiliTesto.Traduzione))?.Stile ?? "Titolo");
        var aspetto = x is null ? null : stile.Aspetto with { X = Math.Clamp(x.Value, 0, 1), Y = Math.Clamp(y!.Value, 0, 1), Ancora = Ancora.Mezzo };
        Esegui(new AggiungiTesto(Segnaposto, da, durata, stile.Nome, aspetto));
        if (_progetto.Testi.Count == p.Testi.Count) return;
        Scrivi(_progetto.Testi[^1].Id, 0);
        _testoNuovo = true;
        MettiCursore(0, Segnaposto.Length);
    }

    internal void Scrivi(string id, int lettera)
    {
        if (_scrivo == id) return;
        MostraStoryboard(false);
        if (_progetto.Testi.Find(t => t.Id == id) is not { } t || Riproduttore is not { } r) return;
        r.Pausa();
        AggiornaTempi();
        _tempo.Scegli(id);
        VaiAlTesto(t);
        _testoNuovo = false;
        _cambioCasella = true;
        _casella.IsVisible = true;
        _casella.Text = t.Testo;
        _casella.IsUndoEnabled = false; // il «prima» di questa casella era un altro testo
        _casella.IsUndoEnabled = true;
        _cambioCasella = false;
        _scrivo = id;
        MettiCursore(Math.Min(lettera, t.Testo.Length), Math.Min(lettera, t.Testo.Length));
        _casella.Focus();
        MostraCursore();
        Dici(ComeFinire);
    }

    /// <summary>Se la riga d'ambra è fuori dal testo scelto, ce la porta: altrimenti non si vedrebbe.</summary>
    private void VaiAlTesto(ClipTesto t)
    {
        if (_tempo.Testina >= t.Da && _tempo.Testina < t.A) return;
        Riproduttore?.Vai(t.Da);
        AggiornaTempi();
    }

    private string Scritto => (_casella.Text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    /// <param name="fermo">Da dove parte la scelta; uguale a «dove» = nessuna scelta.</param>
    private void MettiCursore(int fermo, int dove)
    {
        _casella.CaretIndex = dove;
        _casella.SelectionStart = fermo;
        _casella.SelectionEnd = dove;
    }

    private void MostraCursore()
    {
        if (_scrivo is not { } id) return;
        int n = Scritto.Length, da = Math.Min(_casella.SelectionStart, n), a = Math.Min(_casella.SelectionEnd, n), qui = Math.Min(_casella.CaretIndex, n);
        _testi.Scrittura = da == a ? (id, Scritto, qui, qui) : (id, Scritto, da, a);
    }

    /// <summary>A ogni tasto il video mostra già la scritta vera.</summary>
    private void MostraScritto()
    {
        if (_scrivo is not { } id || _progetto.Testi.Find(t => t.Id == id) is not { } t) return;
        if (_casella.Text?.Contains('\r') == true) { _casella.Text = Scritto; return; } // incollato da Windows
        Prova(_progetto with { Testi = _progetto.Testi.Replace(t, t with { Testo = Scritto }) }, _tempo.Testina);
        MostraCursore();
    }

    /// <summary>Mette nel montaggio quello che si è scritto fin qui, continuando a scrivere.</summary>
    private void SalvaScritto()
    {
        _proprieta.SalvaCampo();
        if (_scrivo is not { } id || _progetto.Testi.Find(t => t.Id == id) is not { } t) return;
        if (string.IsNullOrWhiteSpace(Scritto) || Scritto.TrimEnd() == t.Testo) return;
        var durata = _testoNuovo ? RegoleTesto.DurataGiusta(_progetto, Scritto) : (int?)null;
        _testoNuovo = false;
        _banco.Montaggio.Esegui(new ModificaTesto(id, Scritto, Durata: durata));
        Mostra();
    }

    /// <summary>Si è finito di scrivere: quello che c'è resta. Una scritta vuota si toglie.</summary>
    internal void FineScrittura()
    {
        _proprieta.SalvaCampo();
        if (_scrivo is not { } id) return;
        var vuota = string.IsNullOrWhiteSpace(Scritto) || (_testoNuovo && Scritto == Segnaposto);
        if (!vuota) SalvaScritto();
        LasciaScrittura();
        FineProva();
        if (vuota && _progetto.Testi.Any(t => t.Id == id)) Esegui(new TogliTesti([id]));
        _tempo.Focus();
    }

    /// <summary>La scritta non c'è più (tolta da Claude, o è un altro progetto): si smette senza salvare.</summary>
    private void LasciaScrittura()
    {
        (_scrivo, _testoNuovo, _testi.Scrittura) = (null, false, null);
        _casella.IsVisible = false;
        if (_stato.Text == ComeFinire) { _messaggio.Stop(); MostraStato(); }
    }

    /// <summary>I tasti mentre si scrive. Vero = già fatto; tutto il resto va alla casella.</summary>
    private bool TastiScrittura(KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.Escape || (e.Key == Key.Enter && ctrl)) { FineScrittura(); return true; }
        if (ctrl || e.Key is not (Key.Up or Key.Down or Key.Home or Key.End) || _testi.Muovi(e.Key) is not { } dove) return false;
        MettiCursore(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _casella.SelectionStart : dove, dove);
        return true;
    }

    // ───────────── Stili ─────────────

    /// <summary>L'aspetto di questo testo diventa lo stile: cambiano tutti quelli che lo usano, e si ritrova nei prossimi progetti.</summary>
    private void SalvaStile(string nome, Aspetto a)
    {
        var quanti = _progetto.Testi.Count(t => StiliTesto.Uguali(t.Stile, nome));
        Esegui(new ImpostaStile(nome, a));
        if (!_progetto.Stili.Any(s => StiliTesto.Uguali(s.Nome, nome) && s.Aspetto == a)) return; // non riuscito: il perché è già scritto
        if (ConservaStile(nome, a)) Dici($"Stile «{nome}» cambiato{(quanti > 1 ? $" in {quanti} testi" : "")}. Lo ritrovi anche negli altri progetti.");
    }

    private bool ConservaStile(string nome, Aspetto a)
    {
        try { StiliTesto.Salva(new StileTesto(nome, a)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dici($"Lo stile resta solo in questo progetto: {e.Message}"); return false; }
    }

    private async Task StileNuovo(Aspetto a)
    {
        FineScrittura();
        if (_tempo.Scelto is not { } id || await Dialoghi.Chiedi(this, "Nome del nuovo stile", "", "Salva") is not { } nome || string.IsNullOrWhiteSpace(nome)) return;
        nome = nome.Trim();
        if (StiliTesto.Disponibili(_progetto).Any(s => StiliTesto.Uguali(s.Nome, nome))) { Dici($"Lo stile «{nome}» c'è già: scegli un altro nome."); return; }
        if (_progetto.Testi.All(t => t.Id != id)) return; // tolto da Claude mentre si scriveva il nome
        Esegui(new Gruppo($"Crea lo stile «{nome}»", [new ImpostaStile(nome, a), new ModificaTesto(id, Stile: nome, Aspetto: a)]));
        if (_progetto.Stili.Any(s => s.Nome == nome) && ConservaStile(nome, a)) Dici($"Stile «{nome}» salvato. Lo ritrovi anche negli altri progetti.");
    }

    // ───────────── Tante righe ─────────────

    internal async Task IncollaRighe(string? testo = null)
    {
        FineScrittura();
        FermaMusica();
        AggiornaTempi();
        if (await DialogoRighe.Chiedi(this, _progetto, _tempo.Testina, testo) is { } c) MettiRighe(c);
    }

    internal void MettiRighe(Comando c)
    {
        var prima = _progetto.Testi.Count;
        Esegui(c);
        var nuovi = _progetto.Testi.Count - prima;
        if (nuovi <= 0) return;
        _tempo.Scegli(_progetto.Testi[prima].Id);
        VaiAlTesto(_progetto.Testi[prima]);
        Dici($"{(nuovi == 1 ? "Messa 1 scritta" : $"Messe {nuovi} scritte")} nella traccia Testi.");
    }

    // ───────────── A tempo con la musica ─────────────

    /// <summary>Parte la musica: a ogni riga cantata si preme Invio, e la scritta comincia lì.</summary>
    internal async void CominciaATempo(string id)
    {
        MostraStoryboard(false);
        if (_progetto.Testi.Find(t => t.Id == id) is not { } primo || Riproduttore is not { } r) return;
        r.Pausa();
        AggiornaTempi();
        _invioGiu = false;
        _aTempo = ([.. TempiTesti.DaSegnare(_progetto, id).Select(t => t.Id)], []);
        // Due secondi prima, per prendere il ritmo.
        r.Vai(Math.Max(0, Math.Min(primo.Da, _tempo.Testina) - 2 * _progetto.Fps));
        MostraRigaDaSegnare();
        await PlayPausa();
    }

    private void MostraRigaDaSegnare()
    {
        if (_aTempo is not { } t) return;
        var testo = _progetto.Testi.Find(x => x.Id == t.Id[Math.Min(t.Inizi.Count, t.Id.Count - 1)])?.InBreve;
        _testi.Avviso = $"Invio quando comincia:  {testo}";
        Dici($"Riga {t.Inizi.Count + 1} di {t.Id.Count}. Esc per finire, Indietro per rifare l'ultima.");
    }

    private bool TastiATempo(KeyEventArgs e)
    {
        // Tenuto premuto vale una volta: anche dopo l'ultima riga, altrimenti aprirebbe la scritta.
        if (e.Key == Key.Enter && _invioGiu) return true;
        if (_aTempo is not { } t || Riproduttore is not { } r) return false;
        switch (e.Key)
        {
            case Key.Enter:
                if (!r.InMoto) return true;
                _invioGiu = true;
                t.Inizi.Add(t.Inizi.Count > 0 ? Math.Max(r.Posizione, t.Inizi[^1] + 1) : r.Posizione);
                if (t.Inizi.Count == t.Id.Count) FineATempo(); else MostraRigaDaSegnare();
                return true;
            case Key.Back:
                if (t.Inizi.Count > 0) t.Inizi.RemoveAt(t.Inizi.Count - 1);
                MostraRigaDaSegnare();
                return true;
            case Key.Escape:
                FineATempo();
                return true;
            case Key.Space: return false; // pausa e ripresa vanno bene anche qui
            default: return true; // gli altri tasti cambierebbero il montaggio a metà del lavoro
        }
    }

    internal void FineATempo()
    {
        if (_aTempo is not { } t) return;
        _aTempo = null;
        _testi.Avviso = null;
        FermaMusica();
        AggiornaTempi();
        if (t.Inizi.Count == 0) return;
        Esegui(TempiTesti.Segnati(_progetto, t.Id, t.Inizi));
        Dici(t.Inizi.Count == 1 ? "Messa a tempo 1 riga." : $"Messe a tempo {t.Inizi.Count} righe.");
    }
}
