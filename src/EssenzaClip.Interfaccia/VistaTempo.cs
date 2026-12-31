using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// La linea del tempo: copione (se c'è), grafica, testi, video e audio, uno sotto l'altro. Si sceglie, si trascina, si accorcia dai bordi.
/// Non cambia mai il montaggio da sola: mentre si trascina mostra una prova, alla fine manda il comando alla finestra.
/// </summary>
internal sealed class VistaTempo : Control
{
    internal enum Corsia { Copione, Riprese, Trasparenza, Grafica, Testi, Video, Audio }
    internal enum Parte { Dentro, Sinistra, Destra }
    internal readonly record struct Presa(string Id, Corsia Corsia, Parte Parte);

    internal const double Testa = 64, Righello = 24;
    /// <summary>Testi insieme nello stesso momento (per esempio canzone e traduzione) stanno su file diverse.</summary>
    private const int FileMassime = 3;
    private const double AltaFila = 22, AltaScena = 88, AltaFigura = 44, AltaTrasparenza = 34;
    /// <summary>La traccia di un'alternativa; quella ancora vuota, dove se ne può lasciare un'altra; la casella.</summary>
    private const double AltaAlternativa = 36, AltaVuota = 20, Spunta = 14;
    private const double Bordo = 7, Aggancio = 8, Coda = 24;

    private sealed class Trascinamento
    {
        public Presa Presa;
        public Point Partenza;
        public bool Testina, Mosso, Maiuscolo, Controllo;
        public Comando? Comando;
        /// <summary>La scena con cui si farebbe lo scambio.</summary>
        public string? Altra;
        public int Testa0;
    }

    private readonly Cursor _tira = new(StandardCursorType.SizeWestEast);
    private readonly Miniature _miniature;
    private Progetto _progetto = new();
    private Progetto? _prova;
    private LineaTempo _linea = new(new Progetto());
    private double _scala = 1, _scorri, _slitta;
    private bool _tutto = true;
    private Trascinamento? _t;
    private Point _mouse;
    private (int Posto, int Da, string? Scena, PostoRipresa? Alternativa, PostoTrasparenza? Trasparenza, Materiale M)? _arrivo;
    /// <summary>Quante tracce alternative sono usate.</summary>
    private int _alternative;
    private int _testina, _file = 1;
    private Dictionary<string, int> _fila = [];

    public string? Scelto { get; private set; }
    public bool Trascina => _t is { Testina: false, Mosso: true };
    public double ScalaAttuale => _scala;
    public double Scorrimento => _scorri;

    public event Action<int>? Vai;
    public event Action? SceltaCambiata;
    /// <summary>Durante il trascinamento: il montaggio come diventerebbe, e il fotogramma da far vedere.</summary>
    public event Action<Progetto, int>? InProva;
    public event Action? ProvaFinita;
    /// <summary>Il comando da eseguire, e dove rimettere la testina.</summary>
    public event Action<Comando, int>? Fatto;
    /// <summary>Doppio clic su un testo o su una scena: si vuole scriverci.</summary>
    public event Action<string>? Scrivi;
    /// <summary>La casella di un'alternativa: id, e come deve diventare.</summary>
    public event Action<string, bool>? Accendi;
    /// <summary>Clic su un'alternativa: la sua scena è già scelta.</summary>
    public event Action<string>? AlternativaScelta;
    /// <summary>Zoom o scorrimento cambiati (per la barra di scorrimento).</summary>
    public event Action? VistaCambiata;

    public VistaTempo(Miniature miniature)
    {
        _miniature = miniature;
        ClipToBounds = true;
        Focusable = true;
        MinHeight = AltezzaGiusta;
        LogicalChildren.Add(_riga);
        VisualChildren.Add(_riga);
    }

    // ───────────── Stato ─────────────

    public int Testina
    {
        get => _testina;
        set
        {
            if (_testina == value) return;
            _testina = value;
            MettiTestina();
        }
    }

    /// <summary>Si guarda lo storyboard: la testina arriva fino in fondo alla musica, anche se il video è più corto o non c'è.</summary>
    public bool ConStoryboard { get; set; }

    private int Fine => ConStoryboard ? Math.Max(_linea.Durata, Scene.Fine(_progetto)) : _linea.Durata;

    /// <summary>Durante il play la testina resta in vista, girando pagina.</summary>
    public void Segui()
    {
        var x = X(_testina);
        if (_t is not null || _tutto || (x >= Testa && x < Bounds.Width - 10)) return;
        Scorri(_testina - 20 / _scala);
    }

    /// <param name="nuovo">È un altro montaggio: si vede tutto e non c'è niente di scelto.</param>
    public void Mostra(Progetto p, bool nuovo)
    {
        if (ReferenceEquals(p, _progetto) && _prova is null && !nuovo) return;
        Ferma();
        (_progetto, _prova, _linea) = (p, null, new LineaTempo(p));
        (_fila, _file) = File(p, FileMassime);
        _alternative = Scene.Riprese(p).SelectMany(r => r.Alternative).Select(a => a.Traccia).DefaultIfEmpty(0).Max();
        MinHeight = AltezzaGiusta;
        if (nuovo) { _tutto = true; Scegli(null); }
        else if (Scelto is { } s && !Esiste(s)) Scegli(null);
        Adegua();
        Ridisegna();
    }

    private bool Esiste(string id) => _progetto.Video.Any(c => c.Id == id) || _progetto.Audio.Any(a => a.Id == id) || _progetto.Grafica.Any(g => g.Id == id) || _progetto.Trasparenze.Any(t => t.Id == id) || _progetto.Testi.Any(t => t.Id == id) || EUnaScena(id);

    private bool EUnaScena(string? id) => _progetto.Copione?.Scene.Any(s => s.Id == id) == true;

    /// <summary>Su quale fila sta ogni testo, e quante file servono.</summary>
    internal static (Dictionary<string, int> Fila, int Quante) File(Progetto p, int massime)
    {
        var fila = new Dictionary<string, int>();
        var fine = new List<int>();
        foreach (var t in p.Testi.OrderBy(t => t.Da).ThenBy(t => StiliTesto.Uguali(t.Stile, StiliTesto.Traduzione)))
        {
            var i = fine.FindIndex(f => f <= t.Da);
            if (i < 0 && fine.Count < massime) { i = fine.Count; fine.Add(0); }
            if (i < 0) i = massime - 1;
            fine[i] = Math.Max(fine[i], t.A);
            fila[t.Id] = i;
        }
        return (fila, Math.Max(1, fine.Count));
    }

    public void Scegli(string? id)
    {
        if (id == Scelto) return;
        Scelto = id;
        SceltaCambiata?.Invoke();
        Ridisegna();
    }

    /// <summary>Lascia perdere il trascinamento in corso.</summary>
    public bool Ferma()
    {
        if (_t is null) return false;
        var provava = _prova is not null;
        _t = null;
        _slitta = 0;
        _prova = null;
        _linea = new LineaTempo(_progetto);
        (_fila, _) = File(_progetto, FileMassime);
        Cursor = null;
        Ridisegna();
        if (provava) ProvaFinita?.Invoke();
        return true;
    }

    // ───────────── Zoom e scorrimento ─────────────

    private double Spazio => Math.Max(50, Bounds.Width - Testa - Coda);
    private int DurataVista => Math.Max(_progetto.Fps * 10, Math.Max(_linea.Durata, _progetto.Audio.Select(a => a.Da + a.Durata).DefaultIfEmpty(0).Max()));
    private double ScalaTutto => Spazio / DurataVista;
    public double ScorriMassimo => Math.Max(0, DurataVista - Spazio / _scala);
    /// <summary>Quanti fotogrammi si vedono.</summary>
    public double Pagina => Spazio / _scala;

    private void Adegua()
    {
        if (_tutto) (_scala, _scorri) = (ScalaTutto, 0);
        else _scorri = Math.Clamp(_scorri, 0, ScorriMassimo);
        MettiTestina();
        VistaCambiata?.Invoke();
    }

    public void MostraTutto() { _tutto = true; Adegua(); Ridisegna(); }

    public void Zoom(double fattore, double? x = null)
    {
        if (_t is not null) return;
        var fermo = x ?? (X(_testina) is var t && t >= Testa && t <= Bounds.Width ? t : Testa + Spazio / 2);
        var f = Fotogramma(fermo);
        var minimo = ScalaTutto;
        _scala = Math.Clamp(_scala * fattore, minimo, Math.Max(minimo, 20));
        _tutto = _scala <= minimo * 1.001;
        _scorri = f - (fermo - Testa) / _scala;
        Adegua();
        Ridisegna();
    }

    public void Scorri(double fotogramma)
    {
        if (_t is not null) return;
        _scorri = Math.Clamp(fotogramma, 0, ScorriMassimo);
        VistaCambiata?.Invoke();
        Ridisegna();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_t is null) Adegua();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        e.Handled = true;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) Zoom(Math.Pow(1.25, e.Delta.Y), Math.Max(Testa, e.GetPosition(this).X));
        else Scorri(_scorri - (e.Delta.Y + e.Delta.X) * 80 / _scala);
    }

    internal double X(double fotogramma) => Testa + (fotogramma - _scorri + _slitta) * _scala;
    internal double Fotogramma(double x) => (x - Testa) / _scala + _scorri - _slitta;

    /// <summary>La linea Copione sta in cima, e prende posto solo se serve.</summary>
    private double FineCopione => Righello + (_progetto.Copione is null ? 0 : AltaScena + 4 + (TracceInVista == 0 ? 0 : RigaAlternativa(TracceInVista) is var (y, h) ? y + h + 4 - RigaAlternativa(1).Y : 0));
    /// <summary>La riga delle clip in trasparenza c'è solo se se ne usa almeno una.</summary>
    private double SottoCopione => FineCopione + (_progetto.Trasparenze.Count == 0 ? 0 : AltaTrasparenza + 4);
    private double SottoTesti => SottoCopione + 28 + _file * AltaFila + 4;
    internal double AltezzaGiusta => SottoTesti + 72 + 46 + 8;

    /// <summary>Quelle usate più una vuota, che dice dove lasciare un'altra versione. Senza nessuna immagine non serve ancora.</summary>
    internal int TracceInVista => Scene.Riprese(_progetto).Any(r => r.Materiale is not null) ? Math.Min(Alternativa.Tracce, _alternative + 1) : 0;

    internal (double Y, double Altezza) RigaAlternativa(int traccia) =>
        (Righello + 2 + AltaScena + 4 + (traccia - 1) * (AltaAlternativa + 2), traccia > _alternative ? AltaVuota : AltaAlternativa);

    /// <summary>La casella di un'alternativa. Nulla se non c'è posto: si usa quella del pannello.</summary>
    internal Rect? CasellaDi(Storyboard.Quadro q, int traccia)
    {
        var (y, h) = RigaAlternativa(traccia);
        double da = Math.Max(X(q.Da), Testa), a = X(q.Da + q.Durata);
        return a - da < Spunta + 6 ? null : new Rect(da + 4, y + (h - Spunta) / 2, Spunta, Spunta);
    }

    /// <summary>La traccia alternativa e la ripresa sotto quel punto.</summary>
    private (int Traccia, Storyboard.Quadro Quadro)? AlternativaSotto(Point p)
    {
        if (p.X < Testa) return null;
        for (var t = 1; t <= TracceInVista; t++)
        {
            var (y, h) = RigaAlternativa(t);
            if (p.Y < y || p.Y >= y + h) continue;
            var f = Fotogramma(p.X);
            return Storyboard.Quadri(_progetto).FirstOrDefault(q => f >= q.Da && f < q.Da + q.Durata) is { } q ? (t, q) : null;
        }
        return null;
    }

    internal (double Y, double Altezza) Riga(Corsia c) => c switch
    {
        Corsia.Copione => (Righello + 2, _progetto.Copione is null ? 0 : AltaScena),
        Corsia.Riprese => (Righello + 2, 0), // solo i confini, dentro la riga del copione
        Corsia.Trasparenza => (FineCopione + 2, _progetto.Trasparenze.Count == 0 ? 0 : AltaTrasparenza),
        Corsia.Grafica => (SottoCopione + 2, 24),
        Corsia.Testi => (SottoCopione + 28, _file * AltaFila + 2),
        Corsia.Video => (SottoTesti, 68),
        _ => (SottoTesti + 72, 46),
    };

    private (double Y, double Altezza) RigaDi(Corsia c, string id) =>
        c == Corsia.Testi ? (Riga(c).Y + 1 + Math.Min(_file - 1, _fila.GetValueOrDefault(id)) * AltaFila, AltaFila) : Riga(c);

    // ───────────── Cosa c'è sotto il mouse ─────────────

    private IEnumerable<(string Id, Corsia Corsia, int Da, int A)> Pezzi()
    {
        var p = _prova ?? _progetto;
        // Nella dissolvenza sta sopra la clip che entra: si guarda per prima.
        foreach (var t in _linea.Tratti.Reverse()) yield return (t.Clip.Id, Corsia.Video, t.Da, t.A);
        foreach (var a in p.Audio.Reverse()) yield return (a.Id, Corsia.Audio, a.Da, a.Da + a.Durata);
        foreach (var t in p.Testi.Reverse()) yield return (t.Id, Corsia.Testi, t.Da, t.A);
        foreach (var g in p.Grafica.Reverse()) yield return (g.Id, Corsia.Grafica, g.Da, FineGrafica(g));
        foreach (var t in p.Trasparenze.Reverse()) yield return (t.Id, Corsia.Trasparenza, t.Da, t.Da + t.Durata);
        foreach (var (s, da, a) in Scene.Tratti(p)) if (a > da) yield return (s.Id, Corsia.Copione, da, a);
    }

    private int FineGrafica(ClipGrafica g) => Math.Max(g.Da + 1, Math.Min(_linea.Durata, g.Durata is { } d ? g.Da + d : int.MaxValue));

    internal Presa? Sotto(Point p)
    {
        if (p.X < Testa) return null;
        Presa? dentro = null;
        var (vicino, distanza) = ((Presa?)null, double.MaxValue);
        foreach (var (id, corsia, da, a) in Pezzi())
        {
            var (y, h) = RigaDi(corsia, id);
            if (p.Y < y || p.Y >= y + h) continue;
            double s = X(da), d = X(a);
            if (p.X >= s && p.X <= d) dentro ??= new Presa(id, corsia, Parte.Dentro);
            if (d - s < Bordo * 3) continue;
            // Fra due clip attaccate: a sinistra del confine si prende la fine della prima, a destra l'inizio della seconda.
            if (p.X >= s && p.X - s < Bordo && p.X - s < distanza) (vicino, distanza) = (new Presa(id, corsia, Parte.Sinistra), p.X - s);
            if (p.X <= d && d - p.X < Bordo && d - p.X < distanza) (vicino, distanza) = (new Presa(id, corsia, Parte.Destra), d - p.X);
        }
        if (ConfineRipreseA(p) is { } confine && (vicino is not { Corsia: Corsia.Copione } || Confine(vicino.Value).Parte == Parte.Dentro)) return confine;
        return vicino is { Corsia: Corsia.Copione } c ? Confine(c) : vicino ?? dentro;
    }

    /// <summary>Il confine fra due riprese della stessa scena, sulle figure del copione.</summary>
    private Presa? ConfineRipreseA(Point p)
    {
        var y = Riga(Corsia.Copione).Y;
        if (_progetto.Copione is null || p.Y < y || p.Y >= y + AltaFigura) return null;
        var vicino = Storyboard.Quadri(_progetto).Where(q => q.Ripresa is not null && q.Ripresa != q.Scena.Riprese[0] && Math.Abs(X(q.Da) - p.X) < Bordo && q.Durata * _scala > Bordo)
            .MinBy(q => Math.Abs(X(q.Da) - p.X));
        return vicino is null ? null : new Presa(vicino.Ripresa!.Id, Corsia.Riprese, Parte.Sinistra);
    }

    /// <summary>Fra due scene c'è un confine solo, ed è l'inizio della seconda. L'inizio e la fine della canzone non si tirano.</summary>
    private Presa Confine(Presa p)
    {
        var scene = _progetto.Copione!.Scene;
        var i = scene.FindIndex(s => s.Id == p.Id) + (p.Parte == Parte.Destra ? 1 : 0);
        return i > 0 && i < scene.Count && scene[i].Da < Scene.Fine(_progetto) ? new Presa(scene[i].Id, Corsia.Copione, Parte.Sinistra) : p with { Parte = Parte.Dentro };
    }

    // ───────────── Mouse ─────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        var p = e.GetPosition(this);
        Ferma();
        if (p.X < Testa) { Scegli(null); return; }
        if (AlternativaSotto(p) is { } sotto && sotto.Quadro.Ripresa?.Alternative.Find(a => a.Traccia == sotto.Traccia) is { } alternativa)
        {
            if (CasellaDi(sotto.Quadro, sotto.Traccia) is { } casella && casella.Inflate(4).Contains(p)) { Accendi?.Invoke(alternativa.Ripresa.Id, !alternativa.Accesa); return; }
            Scegli(sotto.Quadro.Scena.Id);
            AlternativaScelta?.Invoke(alternativa.Ripresa.Id);
            return;
        }
        var presa = p.Y < Righello ? null : Sotto(p);
        if (p.Y >= Righello) Scegli(presa is { Corsia: Corsia.Riprese } r ? _progetto.Copione!.Scene.Find(s => s.Riprese.Any(x => x.Id == r.Id))!.Id : presa?.Id);
        if (e.ClickCount == 2 && presa is { Corsia: Corsia.Testi or Corsia.Copione } testo) { Scrivi?.Invoke(testo.Id); return; }
        _t = new Trascinamento { Presa = presa ?? default, Testina = presa is null, Partenza = p, Testa0 = _testina };
        e.Pointer.Capture(this);
        if (_t.Testina) PortaTestina(p.X);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _mouse = e.GetPosition(this);
        if (_t is not { } t)
        {
            var sotto = _mouse.Y < Righello ? null : Sotto(_mouse);
            Cursor = sotto?.Parte is Parte.Sinistra or Parte.Destra ? _tira : null;
            return;
        }
        if (t.Testina) { PortaTestina(_mouse.X); return; }
        if (!t.Mosso && Math.Abs(_mouse.X - t.Partenza.X) < 4) return;
        t.Maiuscolo = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        t.Controllo = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        t.Mosso = true;
        Prova(t);
        Ridisegna();
    }

    private void PortaTestina(double x) => Vai?.Invoke((int)Math.Round(Math.Clamp((x - Testa) / _scala + _scorri, 0, Math.Max(0, Fine - 1))));

    /// <summary>Vicino alla testina (o all'inizio) ci si aggancia. «Posti» sono i bordi che si muovono, com'erano prima.</summary>
    private int Agganciato(double sposta, params int[] posti)
    {
        foreach (var posto in posti)
            foreach (var punto in new[] { _t!.Testa0, 0 })
                if (Math.Abs(posto + sposta - punto) * _scala < Aggancio) return punto - posto;
        return (int)Math.Round(sposta);
    }

    /// <summary>Scene e riprese di solito cominciano con un verso: ci si aggancia. Con Maiusc si va liberi.</summary>
    private int AlVerso(Progetto p, int da, double sposta, bool libero)
    {
        if (libero) return da + (int)Math.Round(sposta);
        var verso = p.Testi.Select(x => x.Da).Where(d => Math.Abs(d - da - sposta) * _scala < Aggancio).OrderBy(d => Math.Abs(d - da - sposta)).Cast<int?>().FirstOrDefault();
        return verso ?? da + Agganciato(sposta, da);
    }

    private void Prova(Trascinamento t)
    {
        var p = _progetto;
        var prima = new LineaTempo(p);
        var sposta = (_mouse.X - t.Partenza.X) / _scala;
        var (id, corsia, parte) = t.Presa;
        _slitta = 0;
        if (corsia == Corsia.Video)
        {
            var tratto = prima.Tratto(id);
            if (parte == Parte.Dentro)
            {
                // Le clip restano ferme: si vede solo dove andrà a finire.
                var qui = p.IndiceClip(id);
                var posto = Ritocco.Posto(prima, (_mouse.X - Testa) / _scala + _scorri, id);
                t.Comando = posto == qui ? null : new SpostaClip(id, posto);
                return;
            }
            var taglio = parte == Parte.Sinistra ? Ritocco.Sinistra(p, id, Agganciato(sposta, tratto.Da)) : Ritocco.Destra(p, id, Agganciato(sposta, tratto.A));
            t.Comando = taglio.Inizio == tratto.Clip.Inizio && taglio.Durata == tratto.Clip.Durata ? null : taglio;
            Applica(taglio.Applica(p));
            var ora = _linea.Tratto(id);
            // Tirando il bordo sinistro è lui che segue il mouse: quello che viene dopo sta fermo, e si riavvicina alla fine.
            if (parte == Parte.Sinistra) _slitta = prima.DurataVideo - _linea.DurataVideo;
            var dopo = p.IndiceClip(id) + 1;
            var coda = dopo < _linea.Tratti.Count ? _linea.Tratti[dopo].Dissolvenza : 0;
            InProva?.Invoke(_prova!, parte == Parte.Sinistra ? Math.Min(ora.Da + ora.Dissolvenza, ora.A - 1) : Math.Max(ora.Da, ora.A - 1 - coda));
            return;
        }

        if (corsia == Corsia.Riprese)
        {
            if (ConfineRipresa.Limiti(p, id) is not { } limiti || limiti.Ultimo < limiti.Primo) return;
            var f = Math.Clamp(AlVerso(p, limiti.Da, sposta, t.Maiuscolo), limiti.Primo, limiti.Ultimo);
            // Con Ctrl la clip resta a tempo. Dove non ha più immagini, il confine si ferma lì.
            if (t.Controllo && Storyboard.Quadri(p).First(q => q.Ha(id)).Ripresa is { } sua && (sua.Accesa()?.Ripresa ?? sua) is { Materiale: { } mat } vista && p.Materiale(mat) is { Tipo: TipoMateriale.Video } clip)
                f = Math.Clamp(f, Math.Max(limiti.Primo, limiti.Da - vista.Inizio), Math.Max(limiti.Primo, Math.Min(limiti.Ultimo, limiti.Da + clip.Fotogrammi(p.Fps) - 1 - vista.Inizio)));
            var tira = new ConfineRipresa(id, f, t.Controllo);
            Applica(tira.Applica(p));
            t.Comando = f == limiti.Da ? null : tira;
            InProva?.Invoke(_prova!, f);
            return;
        }

        if (corsia == Corsia.Copione)
        {
            var scene = p.Copione!.Scene;
            var i = scene.FindIndex(s => s.Id == id);
            if (parte == Parte.Dentro)
            {
                // Le scene restano ferme: si vede solo con quale si scambia.
                var f = Fotogramma(_mouse.X);
                var altra = Scene.Tratti(p).Where(x => f >= x.Da && f < x.A).Select(x => x.Scena.Id).FirstOrDefault();
                t.Altra = altra == id ? null : altra;
                t.Comando = t.Altra is null ? null : new ScambiaScene(id, t.Altra);
                return;
            }
            int minimo = scene[i - 1].Da + p.Fps, massimo = (i + 1 < scene.Count ? Math.Min(scene[i + 1].Da, Scene.Fine(p)) : Scene.Fine(p)) - p.Fps;
            if (massimo < minimo) return;
            var nuovoDa = Math.Clamp(AlVerso(p, scene[i].Da, sposta, t.Maiuscolo), minimo, massimo);
            var sposto = new ConfineScena(id, nuovoDa);
            Applica(sposto.Applica(p));
            t.Comando = nuovoDa == scene[i].Da ? null : sposto;
            InProva?.Invoke(_prova!, nuovoDa);
            return;
        }

        if (corsia == Corsia.Testi)
        {
            var testo = p.Testi.Find(x => x.Id == id)!;
            // Con Maiusc si porta dietro anche tutti i testi che vengono dopo.
            Comando cambia = parte switch
            {
                Parte.Sinistra => RitoccoTesto.Sinistra(p, id, Agganciato(sposta, testo.Da)),
                Parte.Destra => RitoccoTesto.Destra(p, id, Agganciato(sposta, testo.A)),
                _ => TempiTesti.Sposta(p, [.. t.Maiuscolo ? p.Testi.Where(x => x.Da >= testo.Da).Select(x => x.Id) : [id]], Agganciato(sposta, testo.Da, testo.A)),
            };
            Applica(cambia.Applica(p));
            var ora = _prova!.Testi.Find(x => x.Id == id)!;
            t.Comando = ora == testo ? null : cambia;
            // Dei bordi si guarda il punto esatto in cui il testo compare o sparisce.
            InProva?.Invoke(_prova, parte switch { Parte.Sinistra => ora.Da, Parte.Destra => ora.A - 1, _ => t.Testa0 });
            return;
        }
        if (corsia == Corsia.Trasparenza)
        {
            var clip = p.Trasparenze.Find(x => x.Id == id)!;
            var cambia = parte switch
            {
                Parte.Sinistra => RitoccoTrasparenza.Sinistra(p, id, Agganciato(sposta, clip.Da)),
                Parte.Destra => RitoccoTrasparenza.Destra(p, id, Agganciato(sposta, clip.Da + clip.Durata)),
                _ => RitoccoTrasparenza.Sposta(p, id, Agganciato(sposta, clip.Da, clip.Da + clip.Durata)),
            };
            Applica(cambia.Applica(p));
            t.Comando = cambia.Clip == clip ? null : cambia;
            InProva?.Invoke(_prova!, parte switch { Parte.Sinistra => cambia.Clip.Da, Parte.Destra => cambia.Clip.Da + cambia.Clip.Durata - 1, _ => t.Testa0 });
            return;
        }
        if (corsia == Corsia.Grafica)
        {
            var g = p.Grafica.Find(x => x.Id == id)!;
            var cambia = parte switch
            {
                Parte.Sinistra => RitoccoTesto.GraficaSinistra(p, id, Agganciato(sposta, g.Da)),
                Parte.Destra => RitoccoTesto.GraficaDestra(p, id, Agganciato(sposta, FineGrafica(g))),
                _ => RitoccoTesto.GraficaSposta(p, id, Agganciato(sposta, g.Da)),
            };
            Applica(cambia.Applica(p));
            t.Comando = cambia.Grafica == g ? null : cambia;
            return;
        }

        var a = p.Audio.Find(x => x.Id == id)!;
        var nuovo = parte switch
        {
            Parte.Sinistra => Ritocco.AudioSinistra(p, id, Agganciato(sposta, a.Da)),
            Parte.Destra => Ritocco.AudioDestra(p, id, Agganciato(sposta, a.Da + a.Durata)),
            _ => Ritocco.AudioSposta(p, id, Agganciato(sposta, a.Da, a.Da + a.Durata)),
        };
        Applica(nuovo.Applica(p));
        t.Comando = _prova!.Audio.Find(x => x.Id == id) == a ? null : nuovo;
    }

    private void Applica(Progetto p)
    {
        (_prova, _linea) = (p, new LineaTempo(p));
        (_fila, _) = File(p, FileMassime);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_t is not { } t || e.InitialPressMouseButton != MouseButton.Left) return;
        var testina = t.Testa0;
        if (t.Comando is TagliaClip && t.Presa.Parte == Parte.Sinistra && new LineaTempo(_progetto).Tratto(t.Presa.Id) is var prima && testina >= prima.Da)
            testina = Math.Max(prima.Da, testina - (int)Math.Round(_slitta)); // la testina resta sulla stessa immagine
        Ferma();
        e.Pointer.Capture(null);
        if (t.Comando is { } c) Fatto?.Invoke(c, testina);
        // Un clic su un testo lo fa anche vedere, se la testina è altrove.
        else if (!t.Mosso && !t.Testina && _progetto.Testi.Find(x => x.Id == t.Presa.Id) is { } scelto && (_testina < scelto.Da || _testina >= scelto.A)) Vai?.Invoke(scelto.Da);
        else if (!t.Mosso && !t.Testina && _progetto.Trasparenze.Find(x => x.Id == t.Presa.Id) is { } sopra)
        {
            if (FinestraPrincipale.DoveSiVede(_progetto, sopra, _testina) is var f && f != _testina) Vai?.Invoke(f);
        }
        else if (!t.Mosso && !t.Testina && Scene.Tratti(_progetto).FirstOrDefault(x => x.Scena.Id == t.Presa.Id) is { Scena: not null } scena && (_testina < scena.Da || _testina >= scena.A) && scena.Da < Fine) Vai?.Invoke(scena.Da);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Ferma();
    }

    // ───────────── Materiali in arrivo ─────────────

    /// <summary>Segna dove andrebbe un materiale lasciato qui. Null se il punto è fuori dalla linea del tempo.</summary>
    public (int Posto, int Da, string? Scena, PostoRipresa? Alternativa, PostoTrasparenza? Trasparenza)? Arriva(Point? punto, Materiale? m)
    {
        var prima = _arrivo;
        _arrivo = null;
        if (punto is { } p && m is not null && new Rect(Bounds.Size).Contains(p))
        {
            var f = Math.Max(0, Fotogramma(p.X));
            if (f * _scala < 40) f = 0; // vicino all'inizio si vuole l'inizio
            var (y, h) = Riga(Corsia.Copione);
            var scena = m.Tipo == TipoMateriale.Audio || p.Y < y || p.Y >= y + h ? null
                : Scene.Tratti(_progetto).Where(x => Fotogramma(p.X) >= x.Da && Fotogramma(p.X) < x.A).Select(x => x.Scena.Id).FirstOrDefault();
            PostoRipresa? alternativa = null;
            if (m.Tipo != TipoMateriale.Audio && AlternativaSotto(p) is var (traccia, q) && q.Ripresa is { } r)
                alternativa = r.Alternative.Find(a => a.Traccia == traccia) is { } gia
                    ? new PostoRipresa(q.Scena.Id, gia.Ripresa.Id, $"dell'alternativa {traccia} della {q.Nome}")
                    : new PostoRipresa(q.Scena.Id, null, $"della {q.Nome}", r.Id, traccia);
            PostoTrasparenza? trasparenza = null;
            var riga = Riga(Corsia.Trasparenza);
            if (m.Tipo != TipoMateriale.Audio && p.X >= Testa && p.Y >= riga.Y && p.Y < riga.Y + riga.Altezza)
                trasparenza = new PostoTrasparenza(_progetto.Trasparenze.Find(x => f >= x.Da && f < x.Da + x.Durata)?.Id, (int)f);
            _arrivo = (Ritocco.Posto(_linea, Fotogramma(p.X)), (int)Math.Round(f), scena, alternativa, trasparenza, m);
        }
        if (prima != _arrivo) Ridisegna();
        return _arrivo is { } a ? (a.Posto, a.Da, a.Scena, a.Alternativa, a.Trasparenza) : null;
    }

    // ───────────── Disegno ─────────────

    public override void Render(DrawingContext c)
    {
        var p = _prova ?? _progetto;
        var tutto = new Rect(Bounds.Size);
        c.FillRectangle(Tinte.Fondo, tutto);
        foreach (var r in Enum.GetValues<Corsia>())
        {
            var (y, h) = Riga(r);
            if (h == 0) continue;
            c.FillRectangle(Tinte.Superficie, new Rect(Testa, y, Math.Max(0, Bounds.Width - Testa), h));
            c.DrawText(Tinte.Scritta(r == Corsia.Trasparenza ? "Traspar." : r.ToString(), 12, r == Corsia.Copione ? Tinte.Ambra : Tinte.Secondario), new Point(10, y + h / 2 - 8));
        }

        for (var t = 1; t <= TracceInVista; t++)
        {
            var (y, h) = RigaAlternativa(t);
            c.FillRectangle(Tinte.Superficie, new Rect(Testa, y, Math.Max(0, Bounds.Width - Testa), h));
            c.DrawText(Tinte.Scritta($"Altern. {t}", 12, t > _alternative ? Tinte.Secondario : Tinte.Ambra), new Point(10, y + h / 2 - 8));
        }

        using (c.PushClip(new Rect(Testa, 0, Math.Max(0, Bounds.Width - Testa), Bounds.Height)))
        {
            DisegnaRighello(c, p.Fps);
            DisegnaCopione(c, p);
            DisegnaAlternative(c, p);
            foreach (var t in p.Trasparenze) DisegnaTrasparenza(c, p, t);
            foreach (var g in p.Grafica) DisegnaGrafica(c, p, g);
            foreach (var t in p.Testi) DisegnaTesto(c, p, t);
            foreach (var t in _linea.Tratti) DisegnaClip(c, p, t);
            foreach (var t in _linea.Tratti) DisegnaDissolvenza(c, t);
            foreach (var a in p.Audio) DisegnaAudio(c, p, a);
            if (p.Video.Count == 0 && _arrivo is null)
            {
                var (y, h) = Riga(Corsia.Video);
                c.DrawText(Tinte.Scritta(p.Copione is null ? "Trascina qui i video e le immagini" : "Vuota, finché non premi «Metti nel montaggio»", 13, Tinte.Secondario), new Point(Testa + 16, y + h / 2 - 9));
            }
            DisegnaSpostamento(c, p);
        }
    }

    private void DisegnaRighello(DrawingContext c, int fps)
    {
        var passo = new[] { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800 }.First(s => s * fps * _scala >= 64 || s == 1800);
        var penna = new Pen(Tinte.Linea);
        for (var s = (int)Math.Max(0, Math.Floor(Fotogramma(Testa) / fps / passo)) * passo; X(s * fps) < Bounds.Width; s += passo)
        {
            var x = Math.Round(X(s * fps)) + 0.5;
            c.DrawLine(penna, new Point(x, Righello - 8), new Point(x, Bounds.Height));
            c.DrawText(Tinte.Scritta($"{s / 60}:{s % 60:00}", 11, Tinte.Secondario), new Point(x + 4, 3));
        }
    }

    private Rect Casella(Corsia corsia, double da, double a)
    {
        var (y, h) = Riga(corsia);
        return new Rect(X(da), y, Math.Max(2, (a - da) * _scala), h);
    }

    private bool InVista(Rect r) => r.Right > Testa && r.X < Bounds.Width;

    private void Contorno(DrawingContext c, Rect r, string id) =>
        c.DrawRectangle(null, id == Scelto ? new Pen(Tinte.Ambra, 2) : new Pen(Tinte.Fondo), r.Deflate(id == Scelto ? 1 : 0.5), 4, 4);

    /// <summary>Il nome resta leggibile anche se la clip comincia fuori a sinistra.</summary>
    private static void Nome(DrawingContext c, Rect r, string testo, bool conVelo, double salta = 0)
    {
        var x = Math.Max(r.X + salta, Testa) + 6;
        if (r.Right - x < 24) return;
        var t = Tinte.Scritta(testo, 11, Tinte.Chiaro, r.Right - x - 6);
        if (conVelo) c.FillRectangle(Tinte.Velo, new Rect(r.X, r.Bottom - 17, r.Width, 17));
        c.DrawText(t, new Point(x, r.Bottom - 16));
    }

    private void DisegnaClip(DrawingContext c, Progetto p, Tratto t)
    {
        var r = Casella(Corsia.Video, t.Da, t.A);
        if (!InVista(r)) return;
        var m = p.Materiale(t.Clip.Materiale);
        using (c.PushClip(new RoundedRect(r, 4)))
        {
            c.FillRectangle(Tinte.Clip, r);
            Pellicola(c, r, m, p.Fps, t.Clip.Inizio, t.Clip.Durata, t.Clip.Andatura);
            Nome(c, r, m.NomeFile, true, t.Dissolvenza * _scala); // sotto la croce della dissolvenza non si leggerebbe
        }
        Contorno(c, r, t.Clip.Id);
    }

    /// <summary>Le miniature una accanto all'altra, come una pellicola.</summary>
    private void Pellicola(DrawingContext c, Rect r, Materiale m, int fps, int inizio, int durata, Andatura andatura)
    {
        var larga = Math.Clamp(r.Height * m.Larghezza / m.Altezza, 20, r.Height * 2);
        var secondi = larga / _scala * andatura.Velocita / fps;
        var file = m.Fotogrammi(fps);
        // Le miniature sono già quasi della misura giusta, e qui sono decine: una qualità più alta costa e non si vede.
        using (c.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality }))
            for (var k = (int)Math.Max(0, Math.Floor((Testa - r.X) / larga)); r.X + k * larga < Math.Min(r.Right, Bounds.Width); k++)
            {
                // Un quarto di casella: più largo, la prima miniatura mostrerebbe un punto tagliato via dalla clip.
                if (_miniature.Prendi(m, andatura.NelFile(inizio, durata, file, k * larga / _scala) / fps, fps, secondi / 4) is not { } mini) continue;
                // Riempie la casella ritagliando, senza deformare.
                var dove = new Rect(r.X + k * larga, r.Y, larga + 0.5, r.Height);
                var s = Math.Min(mini.Larghezza / dove.Width, mini.Altezza / dove.Height);
                var da = new Rect((mini.Larghezza - dove.Width * s) / 2, (mini.Altezza - dove.Height * s) / 2, dove.Width * s, dove.Height * s);
                c.DrawImage(Tinte.Immagine(mini), da, dove);
            }
    }

    private static readonly Pen Tratteggio = new(Tinte.Secondario, 1.5, new DashStyle([3, 3], 0));

    /// <summary>Ogni scena: sopra i key frame, sotto numero, titolo e copione. Tratteggiata se manca un'immagine.</summary>
    private void DisegnaCopione(DrawingContext c, Progetto p)
    {
        if (p.Copione is null) return;
        var quadri = Storyboard.Quadri(p);
        var numero = 0;
        foreach (var (s, da, a) in Scene.Tratti(p))
        {
            numero++;
            var r = Casella(Corsia.Copione, da, a);
            if (a <= da || !InVista(r)) continue;
            var sue = quadri.Index().Where(q => q.Item.Numero == numero).ToList();
            using (c.PushClip(new RoundedRect(r, 4)))
            {
                c.FillRectangle(Tinte.Clip, r);
                foreach (var (posto, q) in sue)
                {
                    var f = new Rect(X(q.Da), r.Y, Math.Max(1, q.Durata * _scala), AltaFigura);
                    if (!InVista(f)) continue;
                    using var ritaglio = c.PushClip(f);
                    if (q.Ripresa is { Materiale: { } id } sua)
                    {
                        Pellicola(c, f, p.Materiale(id), p.Fps, sua.Inizio, q.Durata, sua.Andatura);
                        // Dove la clip è già finita e resta ferma, si vede più scuro.
                        if (Storyboard.Ferma(p, q) is > 0 and var ferma) c.FillRectangle(Tinte.Velo, new Rect(X(q.Da + q.Durata - ferma), f.Y, ferma * _scala, f.Height));
                    }
                    else
                    {
                        c.FillRectangle(Tinte.Superficie, f);
                        if (f.Width > 40) c.DrawText(Tinte.Scritta("manca il key frame", 11, Tinte.Secondario, f.Width - 12), new Point(Math.Max(f.X, Testa) + 6, f.Y + AltaFigura / 2 - 8));
                    }
                    // Si guarda un'alternativa: la principale resta in ombra.
                    if (q.Ripresa?.Accesa() is not null) c.FillRectangle(Tinte.Velo, f);
                    // Il passaggio: una riga d'ambra lunga quanto dura.
                    if (Storyboard.Entra(p, quadri, posto) is > 0 and var entra) c.FillRectangle(Tinte.Ambra, new Rect(f.X, f.Bottom - 3, Math.Max(2, entra * _scala), 3));
                    if (sue.Count < 2) continue;
                    c.FillRectangle(Tinte.Fondo, new Rect(f.X, f.Y, 1, f.Height));
                    if (_t is { Mosso: true, Presa: { Corsia: Corsia.Riprese } tirata } && tirata.Id == q.Ripresa?.Id) c.FillRectangle(Tinte.Ambra, new Rect(f.X, f.Y, 3, f.Height));
                    if (f.Width < 26) continue;
                    c.FillRectangle(Tinte.Velo, new Rect(f.X + 1, f.Y, 24, 15));
                    c.DrawText(Tinte.Scritta(q.Nome, 11, Tinte.Ambra), new Point(f.X + 4, f.Y));
                }
                var x = Math.Max(r.X, Testa) + 6;
                if (r.Right - x > 8)
                {
                    c.DrawText(Tinte.Scritta(s.Titolo == "" ? $"{numero}" : $"{numero} · {s.Titolo}", 13, Tinte.Chiaro, r.Right - x - 4), new Point(x, r.Y + AltaFigura + 3));
                    if (r.Right - x > 24) c.DrawText(Tinte.Scritta(s.CosaSiVede.Split('\n')[0], 11, Tinte.Testo, r.Right - x - 4), new Point(x, r.Y + AltaFigura + 23));
                }
            }
            if (s.Id != Scelto && sue.Any(q => q.Item.Ripresa?.Materiale is null)) c.DrawRectangle(null, Tratteggio, r.Deflate(1), 4, 4);
            else Contorno(c, r, s.Id);
            if (s.Id == _arrivo?.Scena || s.Id == _t?.Altra) c.DrawRectangle(Tinte.AmbraVelo, new Pen(Tinte.Ambra, 2), r.Deflate(1), 4, 4);
        }
    }

    /// <summary>Le altre versioni, ognuna sotto la sua ripresa. Con la casella accesa hanno il bordo d'ambra.</summary>
    private void DisegnaAlternative(DrawingContext c, Progetto p)
    {
        if (p.Copione is null || TracceInVista == 0) return;
        foreach (var q in Storyboard.Quadri(p))
        {
            for (var t = 1; t <= TracceInVista; t++)
            {
                var (y, h) = RigaAlternativa(t);
                var r = new Rect(X(q.Da), y, Math.Max(2, q.Durata * _scala), h);
                if (!InVista(r)) continue;
                if (q.Ripresa?.Alternative.Find(a => a.Traccia == t) is { } a)
                {
                    using (c.PushClip(new RoundedRect(r.Deflate(0.5), 4)))
                    {
                        c.FillRectangle(Tinte.Clip, r);
                        var nome = a.Ripresa.Nota;
                        if (a.Ripresa.Materiale is { } id)
                        {
                            var m = p.Materiale(id);
                            nome = m.NomeFile;
                            Pellicola(c, r, m, p.Fps, a.Ripresa.Inizio, q.Durata, a.Ripresa.Andatura);
                            if (Storyboard.Ferma(p, a.Ripresa, q.Durata) is > 0 and var ferma) c.FillRectangle(Tinte.Velo, new Rect(X(q.Da + q.Durata - ferma), y, ferma * _scala, h));
                        }
                        if (CasellaDi(q, t) is { } casella)
                        {
                            c.DrawRectangle(a.Accesa ? Tinte.Ambra : Tinte.Fondo, new Pen(a.Accesa ? Tinte.Ambra : Tinte.Chiaro, 1.2), casella, 2, 2);
                            if (a.Accesa)
                            {
                                var segno = new Pen(Tinte.Fondo, 2);
                                c.DrawLine(segno, casella.TopLeft + new Point(3, 7), casella.TopLeft + new Point(6, 10.5));
                                c.DrawLine(segno, casella.TopLeft + new Point(6, 10.5), casella.TopLeft + new Point(11, 3.5));
                            }
                            // Il nome solo se ci sta: la figura conta di più.
                            if (r.Right - casella.Right > 70)
                            {
                                var testo = Tinte.Scritta(nome, 11, Tinte.Chiaro, r.Right - casella.Right - 18);
                                c.FillRectangle(Tinte.Velo, new Rect(casella.Right + 4, y + h / 2 - 8, testo.Width + 8, 17));
                                c.DrawText(testo, new Point(casella.Right + 8, y + h / 2 - 8));
                            }
                        }
                    }
                    c.DrawRectangle(null, a.Accesa ? new Pen(Tinte.Ambra, 2) : new Pen(Tinte.Fondo), r.Deflate(a.Accesa ? 1 : 0.5), 4, 4);
                }
                if (_arrivo?.Alternativa is { } arriva && _arrivo is { } qui && q.Ha(arriva.Ripresa ?? arriva.Di!) && t == (arriva.Traccia ?? q.Ripresa!.Alternative.Find(x => x.Ripresa.Id == arriva.Ripresa)!.Traccia))
                    c.DrawRectangle(Tinte.AmbraVelo, new Pen(Tinte.Ambra, 2), r.Deflate(1), 4, 4);
            }
        }
        if (_alternative == 0 && _arrivo?.Alternativa is null)
        {
            var (y, h) = RigaAlternativa(1);
            c.DrawText(Tinte.Scritta("Lascia qui un'altra versione di una ripresa, per confrontarla", 11, Tinte.Secondario), new Point(Testa + 16, y + h / 2 - 8));
        }
    }

    private void DisegnaDissolvenza(DrawingContext c, Tratto t)
    {
        if (t.Dissolvenza == 0) return;
        var r = Casella(Corsia.Video, t.Da, t.Da + t.Dissolvenza);
        if (!InVista(r)) return;
        c.FillRectangle(Tinte.Velo, r);
        var penna = new Pen(Tinte.Ambra, 1.2);
        c.DrawLine(penna, r.TopLeft, r.BottomRight);
        c.DrawLine(penna, r.BottomLeft, r.TopRight);
        if (t.Clip.Transizione.Tipo == TipoTransizione.Dissolvenza || r.Width < 40) return;
        var nome = Tinte.Scritta(t.Clip.Transizione.NomeSuo(), 11, Tinte.Ambra, r.Width - 6);
        c.FillRectangle(Tinte.Fondo, new Rect(r.Center.X - nome.Width / 2 - 3, r.Center.Y - 9, nome.Width + 6, 18));
        c.DrawText(nome, new Point(r.Center.X - nome.Width / 2, r.Center.Y - 8));
    }

    private void DisegnaAudio(DrawingContext c, Progetto p, ClipAudio a)
    {
        var r = Casella(Corsia.Audio, a.Da, a.Da + a.Durata);
        if (!InVista(r)) return;
        var m = p.Materiale(a.Materiale);
        using (c.PushClip(new RoundedRect(r, 4)))
        {
            c.FillRectangle(Tinte.Clip, r);
            if (_miniature.Onda(m) is { } onda)
            {
                double meta = r.Y + (r.Height - 14) / 2, alta = (r.Height - 18) / 2, puntiPerFotogramma = (double)Miniature.PuntiOnda / p.Fps;
                var forma = new StreamGeometry();
                using (var g = forma.Open())
                {
                    var primo = true;
                    var basso = new List<Point>();
                    for (var x = Math.Max(r.X, Testa); x < Math.Min(r.Right, Bounds.Width) + 2; x += 2)
                    {
                        var f = (x - r.X) / _scala;
                        int da = (int)((a.Inizio + f) * puntiPerFotogramma), fino = Math.Max(da + 1, (int)((a.Inizio + f + 2 / _scala) * puntiPerFotogramma));
                        var v = 0f;
                        for (var i = Math.Max(0, da); i < fino && i < onda.Length; i++) v = Math.Max(v, onda[i]);
                        double sfuma = a.Volume;
                        if (a.Entrata > 0) sfuma *= Math.Clamp(f / a.Entrata, 0, 1);
                        if (a.Uscita > 0) sfuma *= Math.Clamp((a.Durata - f) / a.Uscita, 0, 1);
                        var h = Math.Max(0.5, alta * Math.Min(1, v * sfuma));
                        if (primo) g.BeginFigure(new Point(x, meta - h), true); else g.LineTo(new Point(x, meta - h));
                        primo = false;
                        basso.Add(new Point(x, meta + h));
                    }
                    for (var i = basso.Count - 1; i >= 0; i--) g.LineTo(basso[i]);
                    if (!primo) g.EndFigure(true);
                }
                c.DrawGeometry(Tinte.Onda, null, forma);
            }
            Nome(c, r, m.NomeFile, false);
        }
        Contorno(c, r, a.Id);
    }

    private void DisegnaGrafica(DrawingContext c, Progetto p, ClipGrafica g)
    {
        var r = Casella(Corsia.Grafica, g.Da, FineGrafica(g));
        if (!InVista(r)) return;
        c.DrawRectangle(Tinte.Clip, null, r, 4, 4);
        Nome(c, r, p.Materiale(g.Materiale).NomeFile, false);
        Contorno(c, r, g.Id);
    }

    /// <summary>Tratteggiata finché è solo un segnaposto; più scura dove la clip è già finita e non si vede.</summary>
    private void DisegnaTrasparenza(DrawingContext c, Progetto p, ClipTrasparente t)
    {
        var r = Casella(Corsia.Trasparenza, t.Da, t.Da + t.Durata);
        if (!InVista(r)) return;
        using (c.PushClip(new RoundedRect(r, 4)))
        {
            c.FillRectangle(t.Materiale is null ? Tinte.Superficie : Tinte.Clip, r);
            if (t.Materiale is { } id) Pellicola(c, r, p.Materiale(id), p.Fps, t.Inizio, t.Durata, new Andatura());
            if (X(Trasparenze.Fine(p, t)) is var fine && fine < r.Right) c.FillRectangle(Tinte.Velo, new Rect(fine, r.Y, r.Right - fine, r.Height));
            Nome(c, r, t.Materiale is { } m ? p.Materiale(m).NomeFile : "segnaposto: trascina qui la clip", t.Materiale is not null);
        }
        if (t.Materiale is null && t.Id != Scelto) c.DrawRectangle(null, Tratteggio, r.Deflate(1), 4, 4);
        else Contorno(c, r, t.Id);
        if (_arrivo?.Trasparenza?.Id == t.Id) c.DrawRectangle(Tinte.AmbraVelo, new Pen(Tinte.Ambra, 2), r.Deflate(1), 4, 4);
    }

    private void DisegnaTesto(DrawingContext c, Progetto p, ClipTesto t)
    {
        var (y, h) = RigaDi(Corsia.Testi, t.Id);
        var r = new Rect(X(t.Da), y, Math.Max(2, t.Durata * _scala), h);
        if (!InVista(r)) return;
        c.DrawRectangle(Tinte.Clip, null, r, 4, 4);
        // Una riga del colore del testo: si riconosce a colpo d'occhio la traduzione dall'originale.
        if (Color.TryParse(t.Aspetto.Colore, out var colore)) c.FillRectangle(new SolidColorBrush(colore), new Rect(r.X, r.Y + 3, 2, r.Height - 6));
        var fine = _linea.Durata;
        Nome(c, r, t.InBreve, false);
        if (fine > 0 && t.A > fine) c.FillRectangle(Tinte.Velo, new Rect(Math.Max(r.X, X(fine)), r.Y, Math.Max(0, r.Right - Math.Max(r.X, X(fine))), r.Height));
        Contorno(c, r, t.Id);
    }

    /// <summary>La clip trascinata segue il mouse, e una riga d'ambra dice dove andrà.</summary>
    private void DisegnaSpostamento(DrawingContext c, Progetto p)
    {
        if (_arrivo is { } a)
        {
            if (a.M.Tipo == TipoMateriale.Audio)
                c.DrawRectangle(Tinte.AmbraVelo, new Pen(Tinte.Ambra), Casella(Corsia.Audio, a.Da, a.Da + Math.Max(1, a.M.Fotogrammi(p.Fps))), 4, 4);
            else if (a.Trasparenza is { } qui)
            {
                if (qui.Id is null) c.FillRectangle(Tinte.Ambra, new Rect(X(qui.Da) - 2, Riga(Corsia.Trasparenza).Y - 2, 4, AltaTrasparenza + 4));
            }
            else if (a.Scena is null && a.Alternativa is null) Segno(a.Posto, null);
        }
        if (_t is { Mosso: true, Presa: { Corsia: Corsia.Copione, Parte: Parte.Dentro } } st && Scene.Tratti(p).FirstOrDefault(x => x.Scena.Id == st.Presa.Id) is { Scena: not null } sposta)
            c.DrawRectangle(Tinte.AmbraVelo, new Pen(Tinte.Ambra), Casella(Corsia.Copione, sposta.Da, sposta.A).Translate(new Vector(_mouse.X - st.Partenza.X, 0)), 4, 4);
        if (_t is not { Mosso: true, Presa: { Corsia: Corsia.Video, Parte: Parte.Dentro } } t) return;
        var tratto = _linea.Tratto(t.Presa.Id);
        var r = Casella(Corsia.Video, tratto.Da, tratto.A).Translate(new Vector(_mouse.X - t.Partenza.X, 0));
        c.DrawRectangle(Tinte.AmbraVelo, new Pen(Tinte.Ambra), r, 4, 4);
        if (t.Comando is SpostaClip s) Segno(s.Posizione, t.Presa.Id);

        void Segno(int posto, string? senza)
        {
            var altre = _linea.Tratti.Where(x => x.Clip.Id != senza).ToList();
            var f = altre.Count == 0 ? 0 : posto < altre.Count ? altre[posto].Da : altre[^1].A;
            var (y, h) = Riga(Corsia.Video);
            c.FillRectangle(Tinte.Ambra, new Rect(X(f) - 2, y - 3, 4, h + 6));
        }
    }

    /// <summary>
    /// La riga d'ambra è un controllo a parte: durante la riproduzione si muove solo lei, e il resto della linea del tempo non si ridisegna.
    /// </summary>
    private sealed class Lancetta : Control
    {
        public const double Larga = 12;
        public override void Render(DrawingContext c)
        {
            c.DrawLine(new Pen(Tinte.Ambra, 1.5), new Point(Larga / 2, 0), new Point(Larga / 2, Bounds.Height));
            c.DrawRectangle(Tinte.Ambra, null, new Rect(Larga / 2 - 5, 0, 10, 9), 2, 2);
        }
    }

    private readonly Lancetta _riga = new() { IsHitTestVisible = false, RenderTransform = new TranslateTransform() };

    private void Ridisegna()
    {
        MettiTestina();
        InvalidateVisual();
    }

    /// <summary>Dove si vede la riga d'ambra; nullo se è fuori.</summary>
    internal double? RigaDAmbra => _riga.IsVisible ? ((TranslateTransform)_riga.RenderTransform!).X + Lancetta.Larga / 2 : null;

    private void MettiTestina()
    {
        var x = Math.Round(X(_testina)) + 0.5;
        _riga.IsVisible = x >= Testa && x <= Bounds.Width;
        ((TranslateTransform)_riga.RenderTransform!).X = x - Lancetta.Larga / 2;
    }

    protected override Size ArrangeOverride(Size misura)
    {
        _riga.Arrange(new Rect(0, 0, Lancetta.Larga, misura.Height));
        return misura;
    }

    protected override Size MeasureOverride(Size spazio)
    {
        _riga.Measure(spazio);
        return default;
    }
}
