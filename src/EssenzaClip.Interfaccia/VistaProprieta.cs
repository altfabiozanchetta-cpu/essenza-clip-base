using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>Il pannello a destra: quello che si può cambiare della cosa scelta, oppure di tutto il video se non c'è niente di scelto.</summary>
internal sealed partial class VistaProprieta : ScrollViewer
{
    /// <summary>Senza questo Avalonia non gli dà l'aspetto di ScrollViewer, e il pannello non scorre.</summary>
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    private readonly StackPanel _corpo = new() { Margin = new Thickness(14, 10), Spacing = 8 };
    private Progetto _progetto = new();
    private string? _scelto;
    private bool _costruisco;

    /// <summary>Mentre si muove un cursore: com'è il montaggio con questo valore. La clip serve per farla vedere.</summary>
    public event Action<Comando, string?>? InProva;
    public event Action<Comando, string?>? Fatto;
    public event Action? CaricaLogo;
    public event Action<Logo>? MettiLogo;
    public event Action<Logo>? TogliLogo;
    public event Action? Dividi;
    public event Action? NuovoTesto;
    public event Action? IncollaRighe;
    public event Action<string>? ATempo;
    /// <summary>Lo stile con questo nome diventa così, in tutti i testi.</summary>
    public event Action<string, Aspetto>? SalvaStile;
    public event Action<Aspetto>? StileNuovo;

    public VistaProprieta()
    {
        Content = _corpo;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
    }

    public void Mostra(Progetto p, string? scelto)
    {
        if (ReferenceEquals(p, _progetto) && scelto == _scelto && _corpo.Children.Count > 0) return;
        if (scelto != _scelto && _campo is not null)
        {
            // La scelta è cambiata senza uscire dalla casella: quello che c'è scritto non si perde.
            var c = _campo.Value;
            var scritto = Pulito(c.Casella.Text);
            _campo = null;
            if (scritto != c.Prima) Dispatcher.UIThread.Post(() => Fatto?.Invoke(c.Comando(scritto), null));
        }
        var stesso = scelto == _scelto;
        (_progetto, _scelto) = (p, scelto);
        if (!stesso) _ripresa = null;
        Costruisci(stesso);
    }

    private void Ridisegna() => Costruisci(true);

    private void Costruisci(bool stesso)
    {
        var (p, scelto, dove) = (_progetto, _scelto, Offset);
        var tenuto = stesso ? Tieni() : null;
        _costruisco = true;
        _corpo.Children.Clear();
        _figure.Clear();
        _posti.Clear();
        ConStill = null;
        if (p.Video.Find(c => c.Id == scelto) is { } clip) UnaClip(p, clip);
        else if (p.Audio.Find(a => a.Id == scelto) is { } audio) Audio(p, audio);
        else if (p.Grafica.Find(g => g.Id == scelto) is { } grafica) Grafica(p, grafica);
        else if (p.Trasparenze.Find(t => t.Id == scelto) is { } trasparente) UnaTrasparenza(p, trasparente);
        else if (p.Testi.Find(t => t.Id == scelto) is { } testo) Testo(p, testo);
        else if (p.Copione?.Scene.Find(s => s.Id == scelto) is { } scena) UnaScena(p, scena);
        else Tutto(p);
        _costruisco = false;
        AggiornaImmagini();
        Rimetti(tenuto);
        // Cambiando un valore in fondo al pannello non si deve tornare in cima.
        if (!stesso) Offset = default;
        else if (dove.Y > 0) Dispatcher.UIThread.Post(() => Offset = dove, DispatcherPriority.Loaded);
    }

    private void Tutto(Progetto p)
    {
        Titolo("Tutto il video", null);
        Etichetta("Formato");
        Scelte(("16:9", p.Larghezza > p.Altezza, ImpostaFormato.DaNome("16:9")), ("9:16", p.Larghezza < p.Altezza, ImpostaFormato.DaNome("9:16")), ("1:1", p.Larghezza == p.Altezza, ImpostaFormato.DaNome("1:1")));
        Cursore("Comincia dal nero", 0, 3, p.Secondi(p.DalNero), Secondi, v => new ImpostaNero(p.Fotogrammi(v), p.AlNero));
        Cursore("Finisce al nero", 0, 3, p.Secondi(p.AlNero), Secondi, v => new ImpostaNero(p.DalNero, p.Fotogrammi(v)));

        Passaggio(p, "Passaggio fra le clip", null, p.TransizioneNuove, p.DissolvenzaNuove);
        var conAudio = p.Video.Where(c => p.Materiale(c.Materiale).HaAudio).ToList();
        if (conAudio.Count > 0) Interruttore("Senza l'audio delle clip", conAudio.All(c => c.Muta), v => new AudioClip(Muta: v));
        if (p.Audio.Count == 1 && p.Video.Count > 0) Pulsante("Adatta il video alla musica", () => Fatto?.Invoke(new AdattaAllaMusica(), null), "Le clip si accorciano tutte in proporzione, la canzone resta intera");
        SulCopione(p);
        Etichetta("Testi");
        Pulsante("Scrivi sul video (T)", () => NuovoTesto?.Invoke(), "Oppure doppio clic sull'immagine, dove vuoi la scritta");
        Pulsante("Incolla tante righe…", () => IncollaRighe?.Invoke(), "Testo di una canzone, sottotitoli, traduzione: ogni riga diventa una scritta");
        if (p.Video.Count > 1) Pulsante("Movimento lento in tutte le clip", () => Fatto?.Invoke(new MuoviClip(new Movimento { Tipo = TipoMovimento.Avvicina }, Alterna: true), null), "Una clip si avvicina, la successiva si allontana");
        if (p.Video.Count > 0) MieiLoghi(p);
    }

    private void UnaClip(Progetto p, ClipVideo c)
    {
        var m = p.Materiale(c.Materiale);
        Titolo(m.NomeFile, $"{p.Secondi(c.Durata):0.0} secondi" + (c.Andatura.Normale ? "" : $" · {c.Andatura}"));
        var q = c.Inquadratura;
        Etichetta("Nel quadro");
        Scelte(("Riempi", q.Modo == ModoInquadratura.Riempi, new InquadraClip(q with { Modo = ModoInquadratura.Riempi }, c.Id)),
            ("Vedi tutto", q.Modo == ModoInquadratura.Adatta, new InquadraClip(q with { Modo = ModoInquadratura.Adatta }, c.Id)));
        Cursore("Ingrandimento", Math.Min(1, q.Zoom), Math.Max(4, q.Zoom), q.Zoom, v => $"{v:0.0}×", v => new InquadraClip(q with { Zoom = v }, c.Id), 0.05);
        _corpo.Children.Add(new TextBlock { Text = "Per spostare l'inquadratura trascina l'immagine dell'anteprima.", TextWrapping = TextWrapping.Wrap, Classes = { "secondario", "piccolo" } });
        if (q != new Inquadratura { Modo = q.Modo }) Pulsante("Rimetti al centro", () => Fatto?.Invoke(new InquadraClip(new Inquadratura { Modo = q.Modo }, c.Id), c.Id));
        if (p.Video.Count > 1 && p.Video.Any(x => x.Inquadratura != q)) Pulsante("Uguale per tutte le clip", () => Fatto?.Invoke(new InquadraClip(q), c.Id));

        var mv = c.Movimento;
        Etichetta("Movimento di camera");
        MuoviClip Muovi(TipoMovimento tipo) => new(mv with { Tipo = tipo }, c.Id);
        Griglia(3, [("Fermo", TipoMovimento.Fermo), ("Avvicina", TipoMovimento.Avvicina), ("Allontana", TipoMovimento.Allontana)], mv.Tipo, Muovi);
        Griglia(4, [("←", TipoMovimento.VersoSinistra), ("→", TipoMovimento.VersoDestra), ("↑", TipoMovimento.VersoAlto), ("↓", TipoMovimento.VersoBasso)], mv.Tipo, Muovi);
        if (mv.Tipo is not (TipoMovimento.Fermo or TipoMovimento.Libero)) Cursore("Quanto si muove", 0.03, 0.6, mv.Quanto, v => $"{v * 100:0}%", v => new MuoviClip(mv with { Quanto = v }, c.Id), 0.01);

        if (m.Tipo == TipoMateriale.Video)
        {
            Passo(c.Id, c.Andatura, "Velocità");
            if (m.HaAudio && !c.Muta) Nota("Cambiando la velocità si spegne l'audio di questa clip.", Tinte.Secondario);
            var ferma = c.FermaInFondo ? c.Durata - c.Andatura.Mossi(c.Inizio, m.Fotogrammi(p.Fps)) : 0;
            if (ferma > 0) Nota($"La clip finisce prima: negli ultimi {p.Secondi(ferma):0.0} secondi resta ferma.", Tinte.Ambra);
            Sospeso(c.Id, c.Still, m);
        }

        if (p.IndiceClip(c.Id) > 0)
        {
            Passaggio(p, "Passaggio dalla clip prima", c.Id, c.Transizione, c.Dissolvenza);
            Pulsante("Usa per tutte", () => Fatto?.Invoke(new ImpostaTransizione(null, c.Transizione.Tipo, c.Dissolvenza, c.Transizione.Verso, Colore: c.Transizione.ColoreVero(), Forza: c.Transizione.Forza), c.Id), "Questo passaggio fra tutte le clip");
        }
        if (m.HaAudio) Interruttore("Senza audio", c.Muta, v => new AudioClip(Muta: v, Id: c.Id));
        if (m.HaAudio && !c.Muta) Cursore("Volume", 0, 2, c.Volume, Percento, v => new AudioClip(Volume: v, Id: c.Id), 0.05);
        Pulsante("Dividi qui (S)", () => Dividi?.Invoke(), "Divide la clip dove sta la riga d'ambra");
        Pulsante("Togli (Canc)", () => Fatto?.Invoke(new TogliClip(c.Id), null));
    }

    private void Audio(Progetto p, ClipAudio a)
    {
        Titolo(p.Materiale(a.Materiale).NomeFile, $"{p.Secondi(a.Durata):0.0} secondi, da {p.Secondi(a.Da):0.0}");
        Cursore("Volume", 0, 2, a.Volume, Percento, v => new ModificaAudio(a.Id, Volume: v), 0.05);
        Cursore("Entra piano", 0, 10, p.Secondi(a.Entrata), Secondi, v => new ModificaAudio(a.Id, Entrata: p.Fotogrammi(v)));
        Cursore("Finisce sfumando", 0, 10, p.Secondi(a.Uscita), Secondi, v => new ModificaAudio(a.Id, Uscita: p.Fotogrammi(v)));
        if (p.Video.Count > 0) Pulsante("Adatta il video a questa musica", () => Fatto?.Invoke(new AdattaAllaMusica(a.Id), null), "Le clip si accorciano tutte in proporzione, la canzone resta intera");
        Pulsante("Togli (Canc)", () => Fatto?.Invoke(new TogliAudio(a.Id), null));
    }

    private void Grafica(Progetto p, ClipGrafica g)
    {
        Titolo(p.Materiale(g.Materiale).NomeFile, g.Durata is null ? "per tutto il video" : $"{p.Secondi(g.Durata.Value):0.0} secondi");
        Etichetta("Posto");
        Griglia(2, [("Alto sinistra", Angolo.AltoSinistra), ("Alto destra", Angolo.AltoDestra), ("Basso sinistra", Angolo.BassoSinistra), ("Basso destra", Angolo.BassoDestra), ("Centro", Angolo.Centro)],
            g.Posizione, x => new ModificaGrafica(g with { Posizione = x }));
        Cursore("Grandezza", 0.03, 1, g.Altezza, Percento, v => new ModificaGrafica(g with { Altezza = v }), 0.01);
        if (g.Posizione != Angolo.Centro) Cursore("Distanza dal bordo", 0, 0.2, g.Margine, Percento, v => new ModificaGrafica(g with { Margine = v }), 0.005);
        Cursore("Opacità", 0.05, 1, g.Opacita, Percento, v => new ModificaGrafica(g with { Opacita = v }), 0.05);
        Interruttore("Ombra intorno", g.Ombra, v => new ModificaGrafica(g with { Ombra = v }));
        Cursore("Compare in", 0, 3, p.Secondi(g.Entrata), Secondi, v => new ModificaGrafica(g with { Entrata = p.Fotogrammi(v) }));
        Cursore("Sparisce in", 0, 3, p.Secondi(g.Uscita), Secondi, v => new ModificaGrafica(g with { Uscita = p.Fotogrammi(v) }));
        if (g.Da > 0 || g.Durata is not null) Pulsante("Per tutto il video", () => Fatto?.Invoke(new ModificaGrafica(g with { Da = 0, Durata = null }), g.Id));
        Pulsante("Togli (Canc)", () => Fatto?.Invoke(new TogliGrafica(g.Id), null));
    }

    // ───────────── Testi ─────────────

    private static readonly string[] Colori = ["#F0EBE0", "#FFFFFF", "#E0A83A", "#E0C48A", "#F2B8A0", "#E0533A", "#9FC7E8", "#A8D5A2", "#9A948A", "#111214"];
    /// <summary>Quelli che stanno bene sui video, in cima all'elenco (se installati).</summary>
    private static readonly string[] CaratteriBelli = ["Georgia", "Segoe UI", "Palatino Linotype", "Constantia", "Gabriola", "Lato", "Bahnschrift", "Segoe Print", "Segoe Script", "Ink Free"];
    private static readonly List<string> ElencoCaratteri = [.. CaratteriBelli.Where(ControlloTesti.Installati.Contains), .. ControlloTesti.Installati.Except(CaratteriBelli)];

    private void Testo(Progetto p, ClipTesto t)
    {
        var a = t.Aspetto;
        Comando Con(Aspetto nuovo) => new ModificaTesto(t.Id, Aspetto: nuovo);

        Titolo(t.InBreve, $"da {p.Secondi(t.Da):0.0} a {p.Secondi(t.A):0.0} secondi");
        foreach (var avviso in ControlloTesti.Avvisi(p, t)) Nota(avviso, Tinte.Ambra);
        Nota("Clic sulla scritta per scriverci. Trascinala per spostarla, dagli angoli per ingrandirla.", Tinte.Secondario);

        Etichetta("Stile");
        var stili = StiliTesto.Disponibili(p);
        var stile = stili.FirstOrDefault(s => StiliTesto.Uguali(s.Nome, t.Stile));
        Elenco([.. stili.Select(s => s.Nome)], stile?.Nome ?? t.Stile, null, nome => new ModificaTesto(t.Id, Stile: nome));
        if (stile is null || a != stile.Aspetto)
        {
            Pulsante($"Cambia tutto lo stile «{t.Stile}»", () => SalvaStile?.Invoke(t.Stile, t.Aspetto), "Tutti i testi con questo stile diventano come questo, e lo ritrovi negli altri progetti");
            Pulsante("Salva come stile nuovo…", () => StileNuovo?.Invoke(t.Aspetto));
            if (stile is not null) Pulsante("Torna allo stile", () => Fatto?.Invoke(new ModificaTesto(t.Id, Stile: stile.Nome), t.Id), "Toglie i ritocchi di questo testo");
        }

        Etichetta("Carattere");
        Elenco(ElencoCaratteri, a.Carattere, nome => new FontFamily(nome), nome => Con(a with { Carattere = nome }));
        Scelte(("Leggero", a.Peso == Peso.Leggero, Con(a with { Peso = Peso.Leggero })), ("Normale", a.Peso == Peso.Normale, Con(a with { Peso = Peso.Normale })), ("Grassetto", a.Peso == Peso.Grassetto, Con(a with { Peso = Peso.Grassetto })));
        Interruttore("Corsivo", a.Corsivo, v => Con(a with { Corsivo = v }));
        Cursore("Grandezza", 0.02, 0.3, a.Grandezza, v => $"{v * 1000:0}", v => Con(a with { Grandezza = Math.Round(v, 3) }), 0.001);
        Colore(a.Colore, c => Con(a with { Colore = c }));

        Etichetta("Per leggerlo bene");
        Griglia(2, [("Ombra", Sostegno.Ombra), ("Contorno", Sostegno.Contorno), ("Fascia", Sostegno.Fascia), ("Niente", Sostegno.Niente)], a.Sostegno, x => Con(a with { Sostegno = x }));

        Etichetta("Allineamento");
        Scelte(("Sinistra", a.Allinea == Allinea.Sinistra, Con(RitoccoTesto.Allineato(p, t, Allinea.Sinistra))), ("Centro", a.Allinea == Allinea.Centro, Con(RitoccoTesto.Allineato(p, t, Allinea.Centro))),
            ("Destra", a.Allinea == Allinea.Destra, Con(RitoccoTesto.Allineato(p, t, Allinea.Destra))));
        Etichetta("Posto");
        var alto = a with { Allinea = Allinea.Centro, X = 0.5, Ancora = Ancora.Alto, Y = 0.08 };
        var mezzo = a with { Allinea = Allinea.Centro, X = 0.5, Ancora = Ancora.Mezzo, Y = 0.5 };
        var basso = a with { Allinea = Allinea.Centro, X = 0.5, Ancora = Ancora.Basso, Y = 0.92 };
        Scelte(("In alto", a == alto, Con(alto)), ("In mezzo", a == mezzo, Con(mezzo)), ("In basso", a == basso, Con(basso)));

        Etichetta("Come compare");
        Griglia(2, [("Dissolvenza", Comparsa.Dissolvenza), ("Sale piano", Comparsa.Salita), ("Riga per riga", Comparsa.RigaPerRiga), ("A macchina", Comparsa.Macchina), ("Di colpo", Comparsa.Niente)],
            a.Comparsa, x => Con(a with { Comparsa = x, Entrata = a.Entrata == 0 ? p.Fotogrammi(0.5) : a.Entrata }));
        if (a.Comparsa != Comparsa.Niente)
        {
            Cursore("Compare in", 0.1, 3, p.Secondi(a.Entrata), Secondi, v => Con(a with { Entrata = p.Fotogrammi(v) }));
            Cursore("Sparisce in", 0, 3, p.Secondi(a.Uscita), Secondi, v => Con(a with { Uscita = p.Fotogrammi(v) }));
        }
        Cursore("Distanza fra le righe", 0.9, 2.5, a.Interlinea, v => $"{v:0.00}", v => Con(a with { Interlinea = Math.Round(v, 2) }), 0.05);
        Cursore("Spazio fra le lettere", -0.05, 0.5, a.Spaziatura, v => v == 0 ? "normale" : $"{v * 100:0}%", v => Con(a with { Spaziatura = Math.Round(v, 2) }), 0.01);

        if (p.Audio.Count > 0 && TempiTesti.DaSegnare(p, t.Id).Count > 1)
            Pulsante("Metti a tempo con la musica", () => ATempo?.Invoke(t.Id), "La musica parte e tu premi Invio quando comincia ogni riga, da questa in poi");
        if (p.Testi.Count > 1) Nota("Con Maiusc, sulla linea del tempo, trascini insieme anche tutti i testi dopo.", Tinte.Secondario);
        Pulsante("Togli (Canc)", () => Fatto?.Invoke(new TogliTesti([t.Id]), null));
    }

    // ───────────── Pezzi del pannello ─────────────

    private static string Percento(double v) => $"{v * 100:0.#}%";

    private void Nota(string testo, IBrush colore) => _corpo.Children.Add(new TextBlock { Text = testo, TextWrapping = TextWrapping.Wrap, Foreground = colore, Classes = { "piccolo" } });

    /// <summary>Scelte su più righe.</summary>
    private void Griglia<T>(int colonne, (string Nome, T Valore)[] voci, T adesso, Func<T, Comando> comando)
    {
        foreach (var riga in voci.Chunk(colonne))
        {
            Scelte([.. riga.Select(v => (v.Nome, EqualityComparer<T>.Default.Equals(v.Valore, adesso), comando(v.Valore)))]);
            if (_corpo.Children[^1] is UniformGrid g) { g.Columns = colonne; g.Margin = new Thickness(0, riga[0].Nome == voci[0].Nome ? 0 : -4, 0, 0); }
        }
    }

    private void Elenco(IReadOnlyList<string> voci, string adesso, Func<string, FontFamily>? carattere, Func<string, Comando> comando)
    {
        var b = new ComboBox { ItemsSource = voci, SelectedItem = voci.FirstOrDefault(v => v.Equals(adesso, StringComparison.CurrentCultureIgnoreCase)), PlaceholderText = adesso, HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 420 };
        // Ogni carattere si vede scritto con sé stesso.
        if (carattere is not null) b.ItemTemplate = new FuncDataTemplate<string>((nome, _) => new TextBlock { Text = nome, FontFamily = nome is null ? FontFamily.Default : carattere(nome), FontSize = 15 });
        b.SelectionChanged += (_, _) =>
        {
            if (_costruisco || b.SelectedItem is not string nome || nome == adesso) return;
            var (c, id) = (comando(nome), _scelto);
            // Dopo la chiusura dell'elenco: il comando ricostruisce il pannello.
            Dispatcher.UIThread.Post(() => Fatto?.Invoke(c, id));
        };
        _corpo.Children.Add(b);
    }

    /// <param name="tavolozza">Dieci colori con il loro nome; vuoto = quelli dei testi.</param>
    private void Colore(string adesso, Func<string, Comando> comando, string titolo = "Colore", (string Colore, string Nome)[]? tavolozza = null)
    {
        var nome = tavolozza?.FirstOrDefault(x => x.Colore.Equals(adesso, StringComparison.OrdinalIgnoreCase)).Nome;
        Etichetta(nome is null ? titolo : $"{titolo}: {nome}");
        var riga = new UniformGrid { Columns = 5, ColumnSpacing = 4, RowSpacing = 4 };
        foreach (var (c, detto) in tavolozza ?? [.. Colori.Select(x => (x, x))])
        {
            var b = new Button
            {
                Height = 22, Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(3),
                Content = new Border { Background = new SolidColorBrush(Color.Parse(c)), CornerRadius = new CornerRadius(2) }, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                BorderThickness = new Thickness(2), BorderBrush = c.Equals(adesso, StringComparison.OrdinalIgnoreCase) ? Tinte.Ambra : Brushes.Transparent,
            };
            ToolTip.SetTip(b, detto);
            b.Click += (_, _) => Fatto?.Invoke(comando(c), _scelto);
            riga.Children.Add(b);
        }
        _corpo.Children.Add(riga);
        var altro = new TextBox { Text = adesso, FontSize = 12, MaxLength = 7 };
        ToolTip.SetTip(altro, "Un altro colore, scritto come #RRGGBB. Invio per usarlo.");
        altro.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var c = (altro.Text ?? "").Trim();
            Fatto?.Invoke(comando(c.StartsWith('#') ? c : "#" + c), _scelto);
        };
        _corpo.Children.Add(altro);
    }

    private static string Secondi(double v) => v < 0.05 ? "no" : $"{v:0.0} s";

    private void Titolo(string testo, string? sotto)
    {
        _corpo.Children.Add(new TextBlock { Text = testo, FontSize = 15, Foreground = Tinte.Chiaro, TextTrimming = TextTrimming.CharacterEllipsis });
        if (sotto is not null) _corpo.Children.Add(new TextBlock { Text = sotto, Classes = { "secondario", "piccolo" } });
    }

    private void Etichetta(string testo) => _corpo.Children.Add(new TextBlock { Text = testo, Margin = new Thickness(0, 6, 0, 0) });

    private void Scelte(params (string Nome, bool Adesso, Comando Comando)[] voci)
    {
        var riga = new UniformGrid { Rows = 1, ColumnSpacing = 4 };
        foreach (var (nome, adesso, comando) in voci)
        {
            var b = new ToggleButton { Content = nome, IsChecked = adesso, Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            b.Click += (_, _) =>
            {
                b.IsChecked = adesso; // lo stato vero arriva quando il montaggio cambia
                if (!adesso) Fatto?.Invoke(comando, _scelto);
            };
            riga.Children.Add(b);
        }
        _corpo.Children.Add(riga);
    }

    private void Cursore(string nome, double minimo, double massimo, double valore, Func<double, string> scritta, Func<double, Comando> comando, double passo = 0.1)
    {
        var quanto = new TextBlock { Text = scritta(valore), Foreground = Tinte.Chiaro };
        var alto = new DockPanel { Margin = new Thickness(0, 6, 0, -8) };
        DockPanel.SetDock(quanto, Dock.Right);
        alto.Children.AddRange([quanto, new TextBlock { Text = nome }]);
        // Non prende la tastiera: le frecce muovono sempre la testina.
        var s = new Slider { Minimum = minimo, Maximum = Math.Max(massimo, valore), Value = valore, TickFrequency = passo, IsSnapToTickEnabled = true, Focusable = false };
        Comando? ultimo = null;
        s.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty || _costruisco) return;
            quanto.Text = scritta(s.Value);
            InProva?.Invoke(ultimo = comando(s.Value), _scelto);
        };
        void Finito()
        {
            if (ultimo is not { } c) return;
            ultimo = null;
            Fatto?.Invoke(c, _scelto);
        }
        s.AddHandler(PointerReleasedEvent, (_, _) => Finito(), RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        s.AddHandler(PointerCaptureLostEvent, (_, _) => Finito(), RoutingStrategies.Bubble, true);
        _corpo.Children.AddRange([alto, s]);
    }

    private void Interruttore(string nome, bool adesso, Func<bool, Comando> comando)
    {
        var b = new CheckBox { Content = nome, IsChecked = adesso, Focusable = false, Margin = new Thickness(0, 4, 0, 0) };
        b.Click += (_, _) => Fatto?.Invoke(comando(!adesso), _scelto);
        _corpo.Children.Add(b);
    }

    private void Pulsante(string nome, Action cosa, string? spiegazione = null)
    {
        var b = new Button { Content = nome, Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (spiegazione is not null) ToolTip.SetTip(b, spiegazione);
        b.Click += (_, _) => cosa();
        _corpo.Children.Add(b);
    }
}
