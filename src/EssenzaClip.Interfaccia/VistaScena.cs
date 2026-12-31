using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>Il copione nel pannello a destra: la scheda del video, e la scena scelta da scrivere con comodo.</summary>
internal sealed partial class VistaProprieta
{
    private readonly List<(Materiale M, Image Dove)> _figure = [];
    private string? _ripresa;
    /// <summary>I riquadri della scena scelta, dove si può lasciare un file. Ripresa nulla = il «+».</summary>
    private bool _siTrascina;
    private readonly List<(Button Riquadro, PostoRipresa Posto, bool Scelto)> _posti = [];
    /// <summary>Tutti i riquadri insieme, da portare in vista quando si trascina.</summary>
    private Control? _riquadri;
    /// <summary>La casella in cui si sta scrivendo, con il testo che c'è già nel montaggio.</summary>
    private (string Chiave, TextBox Casella, string Prima, Func<string, Comando> Comando)? _campo;

    public Miniature? Miniature { get; init; }

    public event Action? ProponiScene;
    public event Action? Monta;
    public event Action? TogliCopione;
    /// <summary>Scegliere un'immagine o una clip per questa scena; se c'è la ripresa, al posto della sua.</summary>
    public event Action<string, string?>? KeyFrame;
    /// <summary>Scegliere un'altra versione di questa ripresa.</summary>
    public event Action<string>? AltraVersione;
    /// <summary>La casella di un'alternativa.</summary>
    public event Action<string, bool>? Accendi;
    /// <summary>Far vedere questo fotogramma.</summary>
    public event Action<int>? Vai;

    // ───────────── Scrivere ─────────────

    /// <summary>Una casella di testo. Quello che si scrive entra nel montaggio quando si esce dalla casella, in un passo solo.</summary>
    private void Campo(string chiave, string testo, int massimo, bool grande, string segnaposto, Func<string, Comando> comando)
    {
        var b = new TextBox { Tag = chiave, Text = testo, MaxLength = massimo, PlaceholderText = segnaposto, FontSize = 14, Padding = new Thickness(10, 7) };
        if (grande) (b.AcceptsReturn, b.NewLine, b.TextWrapping, b.FontSize, b.LineHeight, b.MinHeight) = (true, "\n", TextWrapping.Wrap, 15, 23, 130);
        b.GotFocus += (_, _) => _campo = (chiave, b, testo, comando);
        b.LostFocus += (_, _) => { if (!_costruisco) SalvaCampo(); };
        _corpo.Children.Add(b);
    }

    private static string Pulito(string? s) => (s ?? "").ReplaceLineEndings("\n").Trim();

    /// <summary>Mette nel montaggio quello che si è scritto fin qui.</summary>
    public void SalvaCampo()
    {
        if (_campo is not { } c || Pulito(c.Casella.Text) is var scritto && scritto == c.Prima) return;
        _campo = null; // prima: il comando ricostruisce il pannello
        Fatto?.Invoke(c.Comando(scritto), _scelto);
    }

    /// <summary>Si è aperto un altro montaggio: quello che c'era nella casella non è per lui.</summary>
    public void LasciaCampo() => _campo = null;

    /// <summary>Il pannello si ricostruisce anche mentre l'utente scrive, se Claude cambia qualcosa: testo e cursore devono restare.</summary>
    private (string Chiave, string Testo, int Cursore, int Inizio, int Fine)? Tieni() =>
        _corpo.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.IsFocused && b.Tag is string) is { } b
            ? ((string)b.Tag!, _campo is { } c && ReferenceEquals(c.Casella, b) && Pulito(b.Text) != c.Prima ? b.Text ?? "" : null!, b.CaretIndex, b.SelectionStart, b.SelectionEnd) : null;

    private void Rimetti((string Chiave, string Testo, int Cursore, int Inizio, int Fine)? tenuto)
    {
        if (tenuto is not { } t || _corpo.Children.OfType<TextBox>().FirstOrDefault(b => b.Tag as string == t.Chiave) is not { } casella) return;
        if (t.Testo is not null) casella.Text = t.Testo;
        casella.Focus();
        (casella.CaretIndex, casella.SelectionStart, casella.SelectionEnd) = (t.Cursore, t.Inizio, t.Fine);
    }

    /// <summary>Il cursore nella casella «Cosa si vede», in fondo a quello che c'è.</summary>
    public void ScriviScena()
    {
        if (_corpo.Children.OfType<TextBox>().FirstOrDefault(b => b.Tag is string s && s.StartsWith("vede:")) is not { } b) return;
        b.Focus();
        b.CaretIndex = b.Text?.Length ?? 0;
    }

    // ───────────── Il copione intero ─────────────

    private void SulCopione(Progetto p)
    {
        Etichetta("Copione");
        if (p.Copione is not { } c)
        {
            Pulsante("Proponi le scene…", () => ProponiScene?.Invoke(), "Divide la canzone in scene: ognuna si scrive, e poi diventa un'immagine");
            if (p.Audio.Count == 0) Nota("Prima metti la musica nella linea Audio.", Tinte.Secondario);
            return;
        }
        Nota("Personaggi, stile, luci e colori: quello che resta uguale in tutte le scene.", Tinte.Secondario);
        Campo("scheda", c.Scheda, ComandoCopione.LettereMassime, true, "La scheda del video", s => new ScriviScheda(s));
        var fuori = c.Scene.Count(s => s.Da >= Scene.Fine(p));
        if (fuori > 0) Nota($"{(fuori == 1 ? "1 scena comincia" : $"{fuori} scene cominciano")} dopo la fine della musica e non si {(fuori == 1 ? "vede" : "vedono")}. Per recuperarle scegli l'ultima scena e premi «Unisci con la prossima».", Tinte.Ambra);
        var vuote = Storyboard.Mancanti(p);
        if (vuote.Count > 0) Nota($"Manca il key frame {(vuote.Count == 1 ? "nella scena" : "nelle scene")} {string.Join(", ", vuote.Select(v => v.Numero))}.", Tinte.Secondario);
        Pulsante("Metti nel montaggio", () => Monta?.Invoke(), "Immagini e clip vanno nella linea Video, ognuno al suo tempo, con gli stessi passaggi dello storyboard");
        Interruttore("Testi solo come guida", p.TestiGuida, v => new TestiSoloGuida(v));
        Pulsante("Rifai le scene…", () => ProponiScene?.Invoke());
        Pulsante("Togli il copione…", () => TogliCopione?.Invoke(), "Immagini, musica e linea Video restano");
    }

    // ───────────── Una scena ─────────────

    private void UnaScena(Progetto p, Scena s)
    {
        var tratti = Scene.Tratti(p);
        var i = p.Copione!.Scene.IndexOf(s);
        var (_, da, a) = tratti[i];
        Titolo($"Scena {i + 1}{(s.Titolo == "" ? "" : " · " + s.Titolo)}", a > da ? $"{Minuti(p, da)}–{Minuti(p, a)} · {p.Secondi(a - da):0.0} secondi" : "oltre la fine della musica");

        Campo("titolo:" + s.Id, s.Titolo, 80, false, "Titolo, se vuoi", x => new ModificaScena(s.Id, Titolo: x));
        Etichetta("Versi cantati qui");
        var versi = Scene.Versi(p, da, a);
        // Una strofa lunga scorre qui dentro: la casella da scrivere resta in vista.
        _corpo.Children.Add(new ScrollViewer { MaxHeight = 132, Content = new TextBlock
        {
            Text = versi.Count == 0 ? "Nessuno: qui c'è solo la musica." : string.Join("\n", versi.Select(v => v.Testo)),
            TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21, Foreground = versi.Count == 0 ? Tinte.Secondario : Tinte.Testo,
        } });
        Etichetta("Cosa si vede");
        Campo("vede:" + s.Id, s.CosaSiVede, ComandoCopione.LettereMassime, true, "Luogo, azione, luce, emozione", x => new ModificaScena(s.Id, CosaSiVede: x));

        Riprese(p, s, i);
        InTrasparenza(p, da, a);

        Etichetta("Struttura");
        Pulsante("Dividi qui (S)", () => Dividi?.Invoke(), "Dove sta la riga d'ambra comincia una scena nuova");
        if (i + 1 < p.Copione.Scene.Count) Pulsante("Unisci con la prossima", () => Fatto?.Invoke(new UnisciScena(s.Id), null), "Testi e riprese si sommano, non si perde niente");
        Nota("Sulla linea del tempo: tira il confine per spostarlo, trascina una scena sopra un'altra per scambiarle.", Tinte.Secondario);
    }

    private static string Minuti(Progetto p, int f) => $"{(int)p.Secondi(f) / 60}:{(int)p.Secondi(f) % 60:00}";

    private void Riprese(Progetto p, Scena s, int indice)
    {
        Etichetta(s.Riprese.Count < 2 ? "Immagine o clip" : s.Riprese.Any(r => r.Da is not null) ? "Riprese" : "Riprese, in parti uguali");
        // La scelta può essere una ripresa o una sua alternativa.
        var principale = s.Riprese.Find(r => r.Id == _ripresa || r.Alternative.Any(a => a.Ripresa.Id == _ripresa));
        if (principale is null && s.Riprese.Count == 1) _ripresa = (principale = s.Riprese[0]).Id;
        var alternativa = principale?.Alternative.Find(a => a.Ripresa.Id == _ripresa);
        var griglia = new UniformGrid { Columns = 2, ColumnSpacing = 6, RowSpacing = 6 };
        for (var k = 0; k < s.Riprese.Count; k++)
        {
            var r = s.Riprese[k];
            var nome = Storyboard.Nome(indice, k, s.Riprese.Count);
            Control dentro = r.Materiale is null ? new TextBlock { Text = "da fare", Classes = { "secondario" }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                : Figura(p.Materiale(r.Materiale));
            var etichetta = new Border
            {
                Background = Tinte.Velo, Padding = new Thickness(5, 1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = nome, Foreground = Tinte.Ambra, FontSize = 12 },
            };
            griglia.Children.Add(Posto(new PostoRipresa(s.Id, r.Id, $"della {nome}"), r == principale, Casella(new Panel { Children = { dentro, etichetta } }, r == principale, r.Materiale is null ? "Ripresa ancora senza immagine" : p.Materiale(r.Materiale).NomeFile, () =>
            {
                // Quello che si è scritto va messo via prima di ridisegnare il pannello.
                SalvaCampo();
                ScegliRipresa(r.Id);
            })));
        }
        if (s.Riprese.Count < ComandoCopione.RipreseMassime)
            griglia.Children.Add(Posto(new PostoRipresa(s.Id, null), false, Casella(new TextBlock { Text = "+", FontSize = 22, Foreground = Tinte.Secondario, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, false,
                "Scegli un'immagine o una clip. Puoi anche trascinarla qui dai materiali, o sulla scena nella linea del tempo.", () => KeyFrame?.Invoke(s.Id, null))));
        var insieme = new StackPanel { Spacing = 6, Children = { griglia } };
        _riquadri = insieme;
        _corpo.Children.Add(insieme);
        if (principale is not null) Alternative(p, s, principale, Storyboard.Nome(indice, s.Riprese.IndexOf(principale), s.Riprese.Count), insieme);
        if (s.Riprese.Any(r => r.Da is not null)) Pulsante("Riprese in parti uguali", () => Fatto?.Invoke(new RipreseUguali(s.Id), null), "Toglie i confini scelti in questa scena");
        if (s.Riprese.Count > 0 && s.Riprese.All(r => r.Materiale is not null)) Pulsante("+ Ripresa da fare", () => Fatto?.Invoke(new MettiRipresa(s.Id), null), "Tiene il posto: nello storyboard si vede un cartello");

        if (principale is null) return;
        var scelta = alternativa?.Ripresa ?? principale;
        var suo = alternativa is not null ? $"dell'alternativa {alternativa.Traccia}" : $"della {Storyboard.Nome(indice, s.Riprese.IndexOf(principale), s.Riprese.Count)}";
        if (alternativa is null && ConfineRipresa.Limiti(p, scelta.Id) is { } confine)
        {
            Etichetta($"La {suo[6..]} comincia a {(int)p.Secondi(confine.Da) / 60}:{p.Secondi(confine.Da) % 60:00.00}");
            Scelte([.. new[] { -10, -1, 1, 10 }.Select(n => ($"{(n < 0 ? "−" : "+")} {Math.Abs(n)}", false, (Comando)new ConfineRipresa(scelta.Id, confine.Da + n)))]);
            Nota($"In fotogrammi: {p.Fps} fanno un secondo. Oppure tira il confine fra le due figure, sulla linea del tempo. Con Ctrl la clip resta a tempo con la musica.", Tinte.Secondario);
        }
        PassaggioDellaRipresa(p, principale);
        if (alternativa is not null) Pulsante("Scambia con la principale", () => Fatto?.Invoke(new ScambiaAlternativa(scelta.Id), null), "Questa diventa la principale, e la principale prende il suo posto. Non si perde niente");
        if (scelta.Materiale is { } id && p.Materiale(id) is { Tipo: TipoMateriale.Video } clip)
        {
            Etichetta($"Clip {suo}");
            var ultimo = clip.Fotogrammi(p.Fps) - 1;
            Cursore("Comincia dal secondo", 0, p.Secondi(ultimo), p.Secondi(scelta.Inizio), v => $"{v:0.00} s", v => new ModificaRipresa(scelta.Id, Inizio: Math.Min(p.Fotogrammi(v), ultimo)), 1.0 / p.Fps);
            if (Storyboard.Quadri(p).FirstOrDefault(q => q.Ha(scelta.Id)) is { } q)
            {
                var ferma = Storyboard.Ferma(p, scelta, q.Durata);
                Nota($"La clip dura {clip.Durata:0.0} secondi, il suo spazio {p.Secondi(q.Durata):0.0}." + (ferma > 0 ? $" Negli ultimi {p.Secondi(ferma):0.0} resta ferma." : ""), ferma > 0 ? Tinte.Ambra : Tinte.Secondario);
            }
        }
        if (scelta.Materiale is { } sua && p.Materiale(sua).Tipo == TipoMateriale.Video) { Passo(scelta.Id, scelta.Andatura, $"Velocità {suo}"); Sospeso(scelta.Id, scelta.Still, p.Materiale(sua)); }
        var mv = scelta.Movimento;
        Etichetta($"Movimento {suo}");
        ModificaRipresa Muovi(TipoMovimento tipo) => new(scelta.Id, Movimento: mv with { Tipo = tipo });
        Griglia(3, [("Fermo", TipoMovimento.Fermo), ("Avvicina", TipoMovimento.Avvicina), ("Allontana", TipoMovimento.Allontana)], mv.Tipo, Muovi);
        Griglia(4, [("←", TipoMovimento.VersoSinistra), ("→", TipoMovimento.VersoDestra), ("↑", TipoMovimento.VersoAlto), ("↓", TipoMovimento.VersoBasso)], mv.Tipo, Muovi);
        if (mv.Tipo is not (TipoMovimento.Fermo or TipoMovimento.Libero)) Cursore("Quanto si muove", 0.03, 0.6, mv.Quanto, v => $"{v * 100:0}%", v => new ModificaRipresa(scelta.Id, Movimento: mv with { Quanto = v }), 0.01);
        Campo("nota:" + scelta.Id, scelta.Nota, ComandoCopione.LettereMassime, false, $"Nota {suo}, se vuoi", x => new ModificaRipresa(scelta.Id, Nota: x));
        Pulsante(scelta.Materiale is null ? "Scegli immagine o clip…" : "Cambia immagine o clip…", () => KeyFrame?.Invoke(s.Id, scelta.Id));
        Pulsante(alternativa is not null ? $"Togli l'alternativa {alternativa.Traccia}" : suo.Replace("della", "Togli la"), () => Fatto?.Invoke(new TogliRipresa(scelta.Id), null), principale.Alternative.Count > 0 && alternativa is null ? "Anche le sue alternative. I file restano nei materiali" : "Il file resta nei materiali");
    }

    /// <summary>Le altre versioni della ripresa scelta, ognuna con la sua casella.</summary>
    private void Alternative(Progetto p, Scena s, Ripresa principale, string nome, StackPanel dove)
    {
        dove.Children.Add(new TextBlock { Text = $"Alternative della {nome}", Margin = new Thickness(0, 6, 0, 0) });
        var griglia = new UniformGrid { Columns = 2, ColumnSpacing = 6, RowSpacing = 6 };
        foreach (var a in principale.Alternative)
        {
            var r = a.Ripresa;
            Control dentro = r.Materiale is { } id ? Figura(p.Materiale(id))
                : new TextBlock { Text = r.Nota, Classes = { "secondario" }, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(6, 4) };
            var riquadro = Posto(new PostoRipresa(s.Id, r.Id, $"dell'alternativa {a.Traccia}"), r.Id == _ripresa,
                Casella(dentro, r.Id == _ripresa, r.Materiale is { } m ? p.Materiale(m).NomeFile : r.Nota, () => { SalvaCampo(); ScegliRipresa(r.Id); }));
            var casella = new CheckBox { Content = $"Alternativa {a.Traccia}", IsChecked = a.Accesa, Focusable = false };
            ToolTip.SetTip(casella, "Nello storyboard si vede questa, al posto della principale");
            casella.Click += (_, _) => { SalvaCampo(); Accendi?.Invoke(r.Id, !a.Accesa); };
            griglia.Children.Add(new StackPanel { Spacing = 2, Children = { riquadro, casella } });
        }
        if (principale.Alternative.Count < Alternativa.Tracce)
            griglia.Children.Add(Posto(new PostoRipresa(s.Id, null, $"della {nome}", principale.Id), false, Casella(
                new TextBlock { Text = "+", FontSize = 22, Foreground = Tinte.Secondario, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, false,
                $"Un'altra versione della {nome}, da confrontare. Puoi anche trascinarla qui dai materiali.", () => AltraVersione?.Invoke(principale.Id))));
        dove.Children.Add(griglia);
    }

    private Button Posto(PostoRipresa posto, bool scelto, Button riquadro)
    {
        riquadro.VerticalAlignment = VerticalAlignment.Top;
        _posti.Add((riquadro, posto, scelto));
        return riquadro;
    }

    /// <summary>Un file trascinato qui sopra: su un riquadro prende il suo posto, sul «+» si aggiunge. Il riquadro sotto il mouse si accende.</summary>
    /// <param name="punto">Nelle misure di questo pannello; vuoto = il mouse se n'è andato.</param>
    public PostoRipresa? Arriva(Point? punto)
    {
        PostoRipresa? dove = null;
        // Trascinando non si può scorrere: appena si comincia, i riquadri salgono in vista da soli.
        if (punto is null) _siTrascina = false;
        else if (!_siTrascina && _posti.Count > 0)
        {
            _siTrascina = true;
            _riquadri?.BringIntoView();
        }
        foreach (var (riquadro, posto, scelto) in _posti)
        {
            // Quello che scorre fuori dal pannello non si vede: lì non si lascia niente.
            var sopra = punto is { } p && new Rect(Bounds.Size).Contains(p) && this.TranslatePoint(p, riquadro) is { } q && new Rect(riquadro.Bounds.Size).Contains(q);
            if (sopra) dove = posto;
            riquadro.BorderBrush = sopra || scelto ? Tinte.Ambra : Tinte.Linea;
            riquadro.Opacity = punto is null || sopra ? 1 : 0.55;
        }
        return dove;
    }

    /// <summary>Sceglie una ripresa della scena aperta e la fa vedere.</summary>
    public void ScegliRipresa(string id)
    {
        _ripresa = id;
        Ridisegna();
        if (Storyboard.Quadri(_progetto).FirstOrDefault(q => q.Ha(id)) is { } q) Vai?.Invoke(q.Da);
    }

    private static Button Casella(Control dentro, bool scelta, string spiegazione, Action cosa)
    {
        var b = new Button
        {
            Height = 68, Padding = new Thickness(0), Focusable = false, Content = dentro, ClipToBounds = true, Tag = spiegazione,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            BorderThickness = new Thickness(2), BorderBrush = scelta ? Tinte.Ambra : Tinte.Linea,
        };
        ToolTip.SetTip(b, spiegazione);
        b.Click += (_, _) => cosa();
        return b;
    }

    private Image Figura(Materiale m)
    {
        var i = new Image { Stretch = Stretch.UniformToFill };
        _figure.Add((m, i));
        return i;
    }

    public void AggiornaImmagini()
    {
        foreach (var (m, dove) in _figure)
            if (dove.Source is null && Miniature?.Prendi(m, 0, _progetto.Fps) is { } mini) dove.Source = Tinte.Immagine(mini);
    }
}
