using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Claude;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>Le azioni dell'utente: ogni modifica passa da un comando, lo stesso che userebbe Claude.</summary>
public sealed partial class FinestraPrincipale
{
    // ───────────── Comandi e prove ─────────────

    /// <param name="testina">Dove rimettere la testina dopo; vuoto = resta dov'è.</param>
    internal async void Esegui(Comando c, int? testina = null)
    {
        try
        {
            SalvaScritto();
            _ritorno = testina;
            _banco.Montaggio.Esegui(c);
            Mostra();
            _ritorno = null;
        }
        catch (ErroreMontaggio e) { Lascia(e.Message); }
        catch (ErroreClipCorte e)
        {
            Lascia(e.Message);
            if (c is AdattaAllaMusica a) await ChiediComeAllungare(a, e.Message);
        }

        void Lascia(string messaggio)
        {
            _ritorno = null;
            FineProva();
            Dici(messaggio);
        }
    }

    /// <summary>Le strade che funzionano davvero quando le clip non bastano per la musica.</summary>
    internal List<(string Nome, Comando Comando)> Strade(AdattaAllaMusica a)
    {
        var strade = new List<(string, Comando)>();
        foreach (var (nome, come) in new[] { ("Rallenta un poco le clip", SeCorte.Rallenta), ("Ripeti le clip", SeCorte.Ripeti), ("Finisci prima la musica, sfumando", SeCorte.SfumaMusica) })
        {
            var prova = a with { SeCorte = come };
            try { prova.Applica(_progetto); strade.Add((nome, prova)); }
            catch (Exception e) when (e is ErroreMontaggio or ErroreClipCorte) { }
        }
        return strade;
    }

    private async Task ChiediComeAllungare(AdattaAllaMusica a, string messaggio)
    {
        var strade = Strade(a);
        var breve = messaggio.Split(" Si può:")[0] + " Cosa faccio? Puoi anche lasciare com'è e aggiungere altre clip.";
        var scelta = await Dialoghi.Domanda(this, "Le clip sono troppo corte", breve, [.. strade.Select(s => s.Nome)]);
        if (scelta >= 0) Esegui(strade[scelta].Comando);
    }

    /// <summary>Mostra come diventerebbe, senza cambiare niente.</summary>
    private void Prova(Progetto p, int fotogramma)
    {
        if (Riproduttore is not { } r) return;
        LasciaSagoma();
        (_inProva, _giro) = (true, null);
        r.Aggiorna(DaVedere(p));
        r.Vai(fotogramma);
    }

    private void FineProva()
    {
        if (!_inProva || Riproduttore is not { } r) return;
        _inProva = false;
        _testi.Segui(null);
        _trasparenza.Segui(null);
        r.Aggiorna(_visto);
        r.Vai(_tempo.Testina);
        AggiornaTempi();
    }

    private void ProvaComando(Comando c, string? clip)
    {
        try
        {
            SalvaScritto();
            var p = c.Applica(_progetto);
            _testi.Segui(p);
            _trasparenza.Segui(p);
            if (c is ModificaTrasparenza { Clip: var t } && _progetto.Trasparenze.Find(x => x.Id == t.Id) is { } prima)
            {
                // Regolando la comparsa si vuole guardare proprio quel punto.
                var comparsa = (t.Entrata, t.Uscita) != (prima.Entrata, prima.Uscita) && _tempo.Testina >= t.Da && _tempo.Testina < Trasparenze.Fine(p, t);
                Prova(p, comparsa ? _tempo.Testina : DoveSiVede(p, t, _tempo.Testina));
                return;
            }
            Prova(p, DoveGuardare(p, c is ImpostaTransizione x ? x.Id : clip, c is ImpostaTransizione));
        }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }

    /// <summary>Il punto di adesso, se lì si vede la clip; altrimenti l'inizio della clip. Per un passaggio, il suo mezzo.</summary>
    private int DoveGuardare(Progetto p, string? clip, bool dissolvenza = false)
    {
        var testina = _tempo.Testina;
        var tratti = new LineaTempo(DaVedere(p)).Tratti;
        if (dissolvenza && clip is null) return tratti.Skip(1).MinBy(t => Math.Abs(t.Da - testina)) is { } vicino ? vicino.Da + vicino.Dissolvenza / 2 : testina;
        if (dissolvenza && _storyboard && Storyboard.Quadri(p).ToList().FindIndex(q => q.Ha(clip!)) is >= 0 and var k) return tratti[k].Da + tratti[k].Dissolvenza / 2;
        if (clip is null || new LineaTempo(p).Tratti.FirstOrDefault(t => t.Clip.Id == clip) is not { } t) return testina;
        if (dissolvenza) return t.Da + t.Dissolvenza / 2;
        var inizio = Math.Min(t.Da + t.Dissolvenza, t.A - 1);
        return testina >= inizio && testina < t.A ? testina : inizio;
    }

    private void SpostaInquadratura(double dx, double dy, bool finito)
    {
        if (_tempo.Scelto is not { } id || _progetto.Video.All(c => c.Id != id)) return;
        var c = Ritocco.Inquadra(_progetto, id, dx, dy);
        if (!finito) { ProvaComando(c, id); return; }
        if (c.Inquadratura == _progetto.Video[_progetto.IndiceClip(id)].Inquadratura) FineProva();
        else Esegui(c, DoveGuardare(_progetto, id));
    }

    internal void Dividi()
    {
        FineScrittura();
        var f = _tempo.Testina;
        // Con una scena scelta, o senza ancora un video, si divide il copione.
        if (ScenaScelta is not null || (_progetto.Video.Count == 0 && HaScene(_progetto))) { Esegui(new DividiScena(f)); return; }
        var sotto = new LineaTempo(_progetto).Visibili(f).ToList();
        if (sotto.Count == 0) return;
        // Se la clip scelta è sotto la testina vale lei.
        var t = sotto.Find(x => x.Clip.Id == _tempo.Scelto) ?? sotto[^1];
        Esegui(new DividiClip(t.Clip.Id, f));
    }

    internal void Togli()
    {
        FineScrittura();
        if (_tempo.Scelto is not { } id) return;
        if (ScenaScelta is not null) { Dici("Una scena non si toglie, così non restano buchi: si unisce con quella vicina."); return; }
        Esegui(_progetto.Video.Any(c => c.Id == id) ? new TogliClip(id) : _progetto.Audio.Any(a => a.Id == id) ? new TogliAudio(id)
            : _progetto.Testi.Any(t => t.Id == id) ? new TogliTesti([id]) : _progetto.Trasparenze.Any(t => t.Id == id) ? new TogliTrasparenza(id) : new TogliGrafica(id));
    }

    private void Annulla() { FineScrittura(); _banco.Montaggio.Annulla(); }
    private void Ripeti() { FineScrittura(); _banco.Montaggio.Ripeti(); }

    private void SpostaScelta(int passo)
    {
        if (ScenaScelta is { } s) { ScambiaScelta(s, passo); return; }
        var i = _progetto.Video.FindIndex(c => c.Id == _tempo.Scelto);
        if (i >= 0 && i + passo >= 0 && i + passo < _progetto.Video.Count) Esegui(new SpostaClip(_tempo.Scelto!, i + passo));
    }

    /// <summary>Solo per le prove: si suona senza farsi sentire.</summary>
    internal bool Muto { get; set; }

    private async Task PlayPausa()
    {
        FineScrittura();
        if (Riproduttore is not { } r || _inProva) return;
        try
        {
            if (r.InMoto || _giro is not null) FermaMusica();
            else if (new LineaTempo(_visto).Durata > 0) await r.Riproduci(Muto);
        }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); }
        AggiornaTempi();
    }

    private async void Tasti(object? mittente, KeyEventArgs e)
    {
        if (Riproduttore is not { } r) return;
        if (_scrivo is not null) { e.Handled = TastiScrittura(e); return; }
        if (TastiSagoma(e)) { e.Handled = true; return; }
        if (TastiATempo(e)) { e.Handled = true; return; }
        if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control) { MostraPannello(!_pannello.IsVisible); e.Handled = true; return; }
        // In una casella del pannello i tasti servono a scrivere.
        if (FocusManager?.GetFocusedElement() is TextBox)
        {
            if (e.Key == Key.Escape) { _tempo.Focus(); e.Handled = true; }
            return;
        }
        var maiuscolo = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var passo = maiuscolo ? _progetto.Fps : 1;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Space: await PlayPausa(); break;
            case Key.Left when ctrl: SpostaScelta(-1); break;
            case Key.Right when ctrl: SpostaScelta(1); break;
            case Key.Left: VaiA(r.Posizione - passo); break;
            case Key.Right: VaiA(r.Posizione + passo); break;
            case Key.Home: VaiA(0); break;
            case Key.End: VaiA(int.MaxValue); break;
            case Key.Z when ctrl && !maiuscolo: Annulla(); break;
            case Key.Y or Key.Z when ctrl: Ripeti(); break;
            case Key.S when ctrl && maiuscolo: await SalvaCome(); break;
            case Key.S when ctrl: await Salva(); break;
            case Key.O when ctrl: await ScegliProgetto(); break;
            case Key.N when ctrl: Nuovo(); break;
            case Key.I when ctrl: await ScegliFile(); break;
            case Key.E when ctrl: MostraMenuEsporta(); break;
            case Key.D0 or Key.NumPad0 when ctrl: _tempo.MostraTutto(); break;
            case Key.OemPlus or Key.Add when ctrl: _tempo.Zoom(1.5); break;
            case Key.OemMinus or Key.Subtract when ctrl: _tempo.Zoom(1 / 1.5); break;
            case Key.S when e.KeyModifiers == KeyModifiers.None: Dividi(); break;
            case Key.T when e.KeyModifiers == KeyModifiers.None: NuovoTesto(); break;
            case Key.Enter when _progetto.Testi.Any(t => t.Id == _tempo.Scelto): Scrivi(_tempo.Scelto!, int.MaxValue); break;
            case Key.Enter when ScenaScelta is { } s: ScriviScena(s.Id); break;
            case Key.Delete or Key.Back: Togli(); break;
            case Key.Escape: if (!_still.Ferma() && !_tempo.Ferma() && !_testi.Ferma() && !_trasparenza.Ferma()) _tempo.Scegli(null); break;
            default: e.Handled = false; break;
        }

        void VaiA(int f) { _giro = null; r.Vai(f); AggiornaTempi(); }
    }

    // ───────────── File e materiali ─────────────

    private void TrascinaMateriale(Materiale? m, PointerEventArgs? e, bool lasciato)
    {
        if (m is null || e is null) { _fantasma.IsVisible = false; _tempo.Arriva(null, null); _proprieta.Arriva(null); _trasparenza.Arriva(null, null); return; }
        // La musica non va in una ripresa: i riquadri non si accendono nemmeno.
        var posto = m.Tipo == TipoMateriale.Audio || !_proprieta.IsEffectivelyVisible ? null : _proprieta.Arriva(e.GetPosition(_proprieta));
        var dove = _tempo.Arriva(e.GetPosition(_tempo), m);
        var trasparenza = _trasparenza.Arriva(e.GetPosition(_trasparenza), m) ?? dove?.Trasparenza;
        if (lasciato)
        {
            _fantasma.IsVisible = false;
            _tempo.Arriva(null, null);
            _proprieta.Arriva(null);
            _trasparenza.Arriva(null, null);
            if (trasparenza is not null) { MettiInTrasparenza(trasparenza.Metti(m.Id)); return; }
            if ((posto ?? dove?.Alternativa) is { } r) { MettiNelPosto(r, r.Metti(m.Id)); return; }
            if (dove is { } d) Esegui(d.Scena is { } scena ? new MettiRipresa(scena, m.Id) : new MettiNelMontaggio([m.Id], d.Posto, d.Da));
            return;
        }
        _fantasma.Child = new TextBlock { Text = (posto ?? dove?.Alternativa)?.Scritta(m.NomeFile) ?? trasparenza?.Scritta(m.NomeFile) ?? m.NomeFile, Foreground = Tinte.Chiaro };
        _fantasma.IsVisible = true;
        var p = e.GetPosition(_sopra);
        // Vicino al bordo destro la scritta va a sinistra del mouse, se no si taglia.
        _fantasma.Measure(Size.Infinity);
        Canvas.SetLeft(_fantasma, Math.Min(p.X + 12, Math.Max(0, Bounds.Width - _fantasma.DesiredSize.Width - 6)));
        Canvas.SetTop(_fantasma, p.Y + 8);
    }

    /// <summary>Mette un file in un riquadro della scena scelta, e lo fa vedere subito.</summary>
    private void MettiNelPosto(PostoRipresa posto, Comando c)
    {
        var prima = _progetto;
        Esegui(c);
        if (ReferenceEquals(prima, _progetto)) return; // non riuscito: il perché è già scritto
        if (posto.Ripresa is null && posto.Di is not null) Dici("Alternativa aggiunta. Accendi la sua casella per vederla nello storyboard.");
        // Lasciato sulla linea del tempo: la scena si apre nel pannello.
        _tempo.Scegli(posto.Scena);
        // Un posto che c'era già, o quello appena nato, o quello vuoto che si è riempito.
        var gia = Scene.Riprese(prima).Where(r => r.Materiale is not null).Select(r => r.Id).ToHashSet();
        if ((posto.Ripresa ?? Scene.Riprese(_progetto).FirstOrDefault(r => r.Materiale is not null && !gia.Contains(r.Id))?.Id) is { } id) _proprieta.ScegliRipresa(id);
    }

    /// <summary>File arrivati da fuori. Lasciati sulla linea del tempo vanno anche nel montaggio, altrimenti solo fra i materiali.</summary>
    internal async Task Ricevi(string[] percorsi, Point? sullaLinea = null, PostoRipresa? posto = null, Point? sullImmagine = null)
    {
        if (percorsi.Length == 1 && Path.GetExtension(percorsi[0]).Equals(FileProgetto.Estensione, StringComparison.OrdinalIgnoreCase)) { Apri(percorsi[0]); return; }
        if (percorsi.Length == 1 && RigheTesto.EUnTesto(percorsi[0]))
        {
            try { await IncollaRighe(RigheTesto.LeggiFile(percorsi[0])); }
            catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); }
            return;
        }
        var m = _banco.Montaggio;
        Dici("Leggo i file…");
        var letti = new List<Materiale>();
        var saltati = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                foreach (var f in Ponte.Espandi(percorsi))
                {
                    try { letti.Add(InfoMedia.Leggi(f)); }
                    catch (ErroreMontaggio e) { saltati.Add(e.Message); }
                }
            });
        }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); return; }
        // Intanto si può essere aperto un altro progetto: i file erano per quello di prima.
        if (!ReferenceEquals(m, _banco.Montaggio)) { Dici("Il progetto è cambiato mentre leggevo i file: importali di nuovo."); return; }

        var fatto = letti.Count switch { 0 => "Nessun file da importare.", 1 => "Importato 1 file.", var n => $"Importati {n} file." };
        Dici(fatto + (saltati.Count > 0 ? " Saltati: " + string.Join(" ", saltati) : ""));
        if (letti.Count == 0) return;
        var dove = sullaLinea is { } p ? _tempo.Arriva(p, letti[0]) : null;
        _tempo.Arriva(null, null);
        var trasparenza = _trasparenza.Arriva(sullImmagine, letti.Find(x => x.Tipo != TipoMateriale.Audio)) ?? dove?.Trasparenza;
        _trasparenza.Arriva(null, null);
        if (trasparenza is not null) { MettiInTrasparenza(trasparenza.Metti(letti)); return; }
        if ((posto ?? dove?.Alternativa) is { } r) { MettiNelPosto(r, r.Metti(letti)); return; }
        Esegui(dove is not { } d ? new ImportaMateriali(letti) : d.Scena is { } scena ? new MettiKeyFrame(scena, letti) : new ImportaEMetti(letti, d.Posto, d.Da));
    }

    private static readonly FilePickerFileType TipoMedia = new("Video, immagini e audio") { Patterns = [.. InfoMedia.Video.Concat(InfoMedia.Immagini).Concat(InfoMedia.Audio).Select(e => "*" + e)] };
    private static readonly FilePickerFileType TipoProgetto = new("Progetti di Essenza Clip") { Patterns = ["*" + FileProgetto.Estensione] };

    private async Task ScegliFile()
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Importa", AllowMultiple = true, FileTypeFilter = [TipoMedia] });
        if (scelti.Count > 0) await Ricevi([.. scelti.Select(f => f.Path.LocalPath)]);
    }

    private async Task Ritrova(Materiale m)
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = $"Dov'è «{m.NomeFile}»?", FileTypeFilter = [TipoMedia] });
        if (scelti.Count == 0) return;
        try { Esegui(new RicollegaMateriale(m.Id, InfoMedia.Leggi(scelti[0].Path.LocalPath))); }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }

    // ───────────── I miei loghi ─────────────

    private static readonly FilePickerFileType TipoLogo = new("Immagini") { Patterns = [.. InfoMedia.Immagini.Select(e => "*" + e)] };

    private async Task CaricaLogo()
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Scegli il tuo logo", FileTypeFilter = [TipoLogo] });
        if (scelti.Count > 0) AggiungiLogo(scelti[0].Path.LocalPath);
    }

    /// <summary>Lo mette nell'elenco. Nel video ci va con un clic, quando si vuole.</summary>
    internal void AggiungiLogo(string file)
    {
        try
        {
            var l = Loghi.Miei.Aggiungi(file);
            Registro.Scrivi("Utente", $"carica il logo «{l.Nome}»");
            _proprieta.AggiornaLoghi();
            Dici(Loghi.HaTrasparenza(l.File) ? $"Logo «{l.Nome}» caricato." : $"Logo «{l.Nome}» caricato, ma lo sfondo non è trasparente: sul video si vedrà il rettangolo.");
        }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); }
    }

    /// <summary>Se nel video c'è già un logo, il nuovo prende il suo posto.</summary>
    private void MettiLogo(Logo l)
    {
        try
        {
            var m = InfoMedia.Leggi(l.File);
            var gia = _progetto.Grafica.Find(g => Loghi.Miei.Riconosce(_progetto.Materiale(g.Materiale).Percorso));
            Esegui(gia is null ? new MettiLogo(m) : new CambiaLogo(gia.Id, m));
        }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }

    private void TogliLogo(Logo l)
    {
        try { Loghi.Miei.Togli(l.Nome); }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); return; }
        Registro.Scrivi("Utente", $"toglie il logo «{l.Nome}» dall'elenco");
        _proprieta.AggiornaLoghi();
        Dici($"«{l.Nome}» non è più nell'elenco. I video già fatti non cambiano.");
    }

    // ───────────── Progetto ─────────────

    internal void Apri(string file)
    {
        _proprieta.SalvaCampo();
        try { _banco.Apri(file); Mostra(); }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); }
    }

    internal void Nuovo()
    {
        _proprieta.SalvaCampo();
        _banco.Usa(new Montaggio());
        Mostra();
    }

    private async Task Rinomina()
    {
        if (await Dialoghi.Chiedi(this, "Nome del montaggio", _progetto.Nome, "Va bene") is { } nome && nome.Trim() != _progetto.Nome) Esegui(new Rinomina(nome));
    }

    private async Task Salva()
    {
        _proprieta.SalvaCampo();
        if (!_banco.Montaggio.HaUnFile) { await SalvaCome(); return; }
        try { _banco.Montaggio.Salva(); Dici($"Salvato in {_banco.Montaggio.Percorso}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Dici(e.Message); }
    }

    private async Task SalvaCome()
    {
        _proprieta.SalvaCampo();
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Salva il progetto", SuggestedFileName = _progetto.Nome + FileProgetto.Estensione,
            DefaultExtension = FileProgetto.Estensione[1..], FileTypeChoices = [TipoProgetto], ShowOverwritePrompt = false,
        });
        if (file is null) return;
        try
        {
            _banco.Montaggio.SalvaCome(file.Path.LocalPath);
            _impostazioni.Ricorda(_banco.Montaggio.Percorso);
            Dici($"Salvato in {_banco.Montaggio.Percorso}");
        }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException) { Dici(e.Message); }
    }

    private async Task ScegliProgetto()
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Apri un progetto", FileTypeFilter = [TipoProgetto] });
        if (scelti.Count > 0) Apri(scelti[0].Path.LocalPath);
    }

    /// <summary>In un menu la lineetta bassa segnerebbe una lettera: si raddoppia per vederla.</summary>
    private static MenuItem Voce(string nome, Action? cosa, string? tasti = null)
    {
        var v = new MenuItem { Header = nome.Replace("_", "__"), IsEnabled = cosa is not null, InputGesture = tasti is null ? null : KeyGesture.Parse(tasti) };
        v.Click += (_, _) => cosa?.Invoke();
        return v;
    }

    private void MostraMenuProgetto()
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        menu.Items.Add(Voce("Nuovo", Nuovo, "Ctrl+N"));
        menu.Items.Add(Voce("Apri…", async () => await ScegliProgetto(), "Ctrl+O"));
        menu.Items.Add(Voce("Salva con nome…", async () => await SalvaCome(), "Ctrl+Shift+S"));
        var aperto = _banco.Montaggio.Percorso;
        var recenti = _impostazioni.Recenti.Where(r => File.Exists(r) && !r.Equals(aperto, StringComparison.OrdinalIgnoreCase)).ToList();
        if (recenti.Count > 0) menu.Items.Add(new Separator());
        foreach (var r in recenti) menu.Items.Add(Voce(Path.GetFileNameWithoutExtension(r), () => Apri(r)));
        var persi = Montaggio.SenzaNome(5).Where(x => !x.File.Equals(aperto, StringComparison.OrdinalIgnoreCase)).ToList();
        if (persi.Count > 0)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Voce("Non ancora salvati con un nome", null));
            foreach (var (f, nome, quando) in persi) menu.Items.Add(Voce($"{nome} · {quando:d MMMM, HH:mm}", () => Apri(f)));
        }
        menu.ShowAt(_progettoMenu);
    }

    // ───────────── Esportazione ─────────────

    private async void MostraMenuEsporta()
    {
        if (_banco.Esportazione is { Stato: StatoEsportazione.InCorso }) { await _banco.AnnullaEsportazione(); return; }
        _proprieta.SalvaCampo();
        if (_progetto.Video.Count == 0 && !HaScene(_progetto)) { Dici("Non c'è ancora niente da esportare."); return; }
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        menu.Items.Add(Voce($"Va in {Path.GetDirectoryName(_banco.DestinazioneProposta())}", null));
        if (_progetto.Video.Count > 0)
        {
            // Prima di esportare si sa cosa manca.
            foreach (var t in _progetto.Trasparenze)
                if (Trasparenze.Avviso(_progetto, t) is { } avviso) menu.Items.Add(Voce($"Attenzione, a {Foglio.Ora(_progetto.Secondi(t.Da))}: {avviso}", null));
            menu.Items.Add(Voce("Qualità buona", () => Esporta(null, Qualita.Buona)));
            menu.Items.Add(Voce("Più veloce", () => Esporta(null, Qualita.Veloce)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Voce("Scegli dove…", async () => await EsportaDove()));
            menu.Items.Add(Voce("Per YouTube, con Claude…", () => { MostraPannello(true); _pannello.Proponi(AzioniClaude.YouTube); }));
        }
        if (HaScene(_progetto)) menu.Items.Add(Voce("Solo lo storyboard, da guardare", () => Esporta(null, Qualita.Veloce, storyboard: true)));
        menu.ShowAt(_esporta);
    }

    private async Task EsportaDove()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Esporta il video", SuggestedFileName = Path.GetFileName(_banco.DestinazioneProposta()), DefaultExtension = "mp4",
            FileTypeChoices = [new FilePickerFileType("Video MP4") { Patterns = ["*.mp4"] }], ShowOverwritePrompt = false,
        });
        if (file is not null) Esporta(file.Path.LocalPath, Qualita.Buona);
    }

    internal void Esporta(string? dove, Qualita qualita, bool storyboard = false)
    {
        try { MostraEsportazione(_banco.Esporta(dove, qualita, storyboard: storyboard)); }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }

    private async void Chiudendo(object? mittente, WindowClosingEventArgs e)
    {
        _proprieta.SalvaCampo();
        if (_chiudoComunque || _banco.Esportazione is not { Stato: StatoEsportazione.InCorso }) return;
        e.Cancel = true;
        if (await Dialoghi.Domanda(this, "Sto ancora esportando", "Se chiudi adesso il video non viene creato. Il progetto resta salvato.", "Chiudi lo stesso") != 0) return;
        _chiudoComunque = true;
        Close();
    }
}
