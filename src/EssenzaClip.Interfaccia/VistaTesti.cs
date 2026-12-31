using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.Threading;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// Sta sopra l'anteprima e si occupa delle scritte: sceglierle, trascinarle, ingrandirle e scriverci dentro, proprio dove si vedono.
/// Le lettere le disegna sempre il compositore; qui ci sono solo riquadro, maniglie, guide e cursore.
/// Dove non c'è un testo il mouse passa sotto, all'anteprima.
/// </summary>
internal sealed class VistaTesti : Control, ICustomHitTest
{
    private enum Presa { Niente, Dentro, Angolo, Lato }

    private const double Bordo = 6, Maniglia = 9;

    private readonly VistaAnteprima _vista;
    private readonly DispatcherTimer _battito = new() { Interval = TimeSpan.FromMilliseconds(530) };
    private readonly Cursor _sposta = new(StandardCursorType.SizeAll), _ingrandisci = new(StandardCursorType.BottomRightCorner),
        _allarga = new(StandardCursorType.SizeWestEast), _scrive = new(StandardCursorType.Ibeam);

    private Progetto _progetto = new();
    private Progetto? _prova;
    private int _fotogramma;
    private bool _inMoto, _acceso = true;
    private string? _scelto, _sotto;
    private (Presa Presa, ClipTesto Testo, Point Da, bool Mosso, bool GiaScelto)? _t;
    private Comando? _comando;
    private (double? X, double? Y) _guide;
    private (string Id, string Testo, int Inizio, int Cursore)? _scrittura;
    private int _primaLettera = -1;
    private string? _avviso;

    public event Action<string>? Scelto;
    public event Action<Comando>? InProva;
    public event Action<Comando>? Fatto;
    public event Action? ProvaFinita;
    /// <summary>Si vuole scrivere in questo testo, col cursore prima di questa lettera.</summary>
    public event Action<string, int>? Scrivi;
    /// <summary>Mentre si scrive, il mouse ha messo il cursore o scelto delle lettere.</summary>
    public event Action<int, int>? Cursorato;

    public VistaTesti(VistaAnteprima vista)
    {
        _vista = vista;
        ClipToBounds = true;
        _vista.Cambiata += InvalidateVisual;
        _battito.Tick += (_, _) => { _acceso = !_acceso; InvalidateVisual(); };
    }

    // ───────────── Stato ─────────────

    public void Mostra(Progetto progetto, int fotogramma, string? scelto, bool inMoto)
    {
        if (ReferenceEquals(progetto, _progetto) && fotogramma == _fotogramma && scelto == _scelto && inMoto == _inMoto) return;
        if (!ReferenceEquals(progetto, _progetto)) (_t, _prova, _comando, _guide) = (null, null, null, default);
        (_progetto, _fotogramma, _scelto, _inMoto) = (progetto, fotogramma, scelto, inMoto);
        InvalidateVisual();
    }

    /// <summary>Si sta scrivendo: dov'è il cursore e cosa è scelto. Null = si è finito.</summary>
    public (string Id, string Testo, int Inizio, int Cursore)? Scrittura
    {
        get => _scrittura;
        set
        {
            _scrittura = value;
            _acceso = true;
            _battito.Stop();
            if (value is not null) _battito.Start();
            InvalidateVisual();
        }
    }

    /// <summary>Una riga grande sopra il video (per segnare i tempi con la musica).</summary>
    public string? Avviso { get => _avviso; set { _avviso = value; InvalidateVisual(); } }

    /// <summary>Un comando in prova da un altro posto (il pannello): il riquadro lo segue.</summary>
    public void Segui(Progetto? prova)
    {
        if (_t is not null) return;
        _prova = prova;
        InvalidateVisual();
    }

    public bool Ferma()
    {
        if (_t is not { } t) return false;
        (_t, _prova, _comando, _guide) = (null, null, null, default);
        InvalidateVisual();
        if (t.Mosso) ProvaFinita?.Invoke();
        return t.Mosso;
    }

    // ───────────── Misure ─────────────

    private Progetto Adesso => _prova ?? _progetto;
    private Rect Quadro => _vista.Quadro;

    private IEnumerable<ClipTesto> Visti => _inMoto ? [] : Adesso.Testi.Where(t => (!Adesso.TestiGuida || t.Id == (_scrittura?.Id ?? _scelto)) && _fotogramma >= t.Da && _fotogramma < t.A);

    /// <summary>Il testo com'è adesso, con quello che si sta scrivendo.</summary>
    private ClipTesto Vero(ClipTesto t) => _scrittura is { } s && s.Id == t.Id ? t with { Testo = s.Testo } : t;

    internal Rect Riquadro(ClipTesto t)
    {
        var (q, r) = (Quadro, RitoccoTesto.Riquadro(Adesso, Vero(t)));
        return new Rect(q.X + r.Left * q.Width, q.Y + r.Top * q.Height, r.Width * q.Width, r.Height * q.Height).Inflate(Bordo);
    }

    private static Point[] Angoli(Rect r) => [r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft];
    private static Point[] Lati(Rect r) => [new(r.X, r.Center.Y), new(r.Right, r.Center.Y)];
    private static bool Vicino(Point a, Point b) => Math.Abs(a.X - b.X) <= Maniglia && Math.Abs(a.Y - b.Y) <= Maniglia;

    private (Presa Presa, ClipTesto Testo)? Sotto(Point p)
    {
        if (Quadro.Width <= 0) return null;
        if (Visti.FirstOrDefault(t => t.Id == (_scrittura?.Id ?? _scelto)) is { } s)
        {
            var r = Riquadro(s);
            if (_scrittura is null && Angoli(r).Any(a => Vicino(a, p))) return (Presa.Angolo, s);
            if (_scrittura is null && Lati(r).Any(a => Vicino(a, p))) return (Presa.Lato, s);
            if (r.Contains(p)) return (Presa.Dentro, s); // quello scelto vince su quelli sopra
        }
        foreach (var t in Visti.Reverse()) if (Riquadro(t).Contains(p)) return (Presa.Dentro, t);
        return null;
    }

    public bool HitTest(Point p) => _t is not null || _primaLettera >= 0 || Sotto(p) is not null;

    // ───────────── Mouse ─────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Sotto(p) is not { } qui) return;
        e.Handled = true; // anche perché un clic non tolga la tastiera alla scrittura
        if (_scrittura is { } s && qui.Testo.Id == s.Id)
        {
            var lettera = Lettera(qui.Testo, p);
            if (e.ClickCount == 2) { var (da, a) = Parola(s.Testo, lettera); Cursorato?.Invoke(da, a); return; }
            if (e.ClickCount == 3) { Cursorato?.Invoke(0, s.Testo.Length); return; }
            _primaLettera = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? s.Inizio : lettera;
            Cursorato?.Invoke(_primaLettera, lettera);
            e.Pointer.Capture(this);
            return;
        }
        if (e.ClickCount == 2) { Scrivi?.Invoke(qui.Testo.Id, Lettera(qui.Testo, p)); return; }
        var gia = qui.Testo.Id == _scelto && _scrittura is null;
        Scelto?.Invoke(qui.Testo.Id);
        _t = (qui.Presa, qui.Testo, p, false, gia);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_primaLettera >= 0 && _scrittura is { } s && _progetto.Testi.Find(x => x.Id == s.Id) is { } scritto) { Cursorato?.Invoke(_primaLettera, Lettera(scritto, p)); return; }
        if (_t is not { } t)
        {
            var sotto = Sotto(p);
            Cursor = sotto?.Presa switch
            {
                Presa.Angolo => _ingrandisci, Presa.Lato => _allarga,
                Presa.Dentro => _scrittura is { } w && w.Id == sotto?.Testo.Id ? _scrive : _sposta, _ => null,
            };
            if (_sotto != sotto?.Testo.Id) { _sotto = sotto?.Testo.Id; InvalidateVisual(); }
            return;
        }
        var q = Quadro;
        var v = p - t.Da;
        if (!t.Mosso && Math.Abs(v.X) + Math.Abs(v.Y) < 4) return;
        _t = t with { Mosso = true };
        _guide = default;
        Aspetto a;
        if (t.Presa == Presa.Dentro)
        {
            // Con Alt si sposta libero, senza attaccarsi alle guide.
            (a, var gx, var gy) = RitoccoTesto.Muovi(_progetto, t.Testo, v.X / q.Width, v.Y / q.Height, e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 0 : 0.014);
            _guide = (gx, gy);
        }
        else if (t.Presa == Presa.Lato) a = RitoccoTesto.Allarga(t.Testo.Aspetto, (p.X - q.X) / q.Width);
        else
        {
            var fermo = new Point(q.X + t.Testo.Aspetto.X * q.Width, q.Y + t.Testo.Aspetto.Y * q.Height);
            a = RitoccoTesto.Ingrandisci(t.Testo.Aspetto, Distanza(p, fermo) / Math.Max(20, Distanza(t.Da, fermo)));
        }
        _comando = a == t.Testo.Aspetto ? null : new ModificaTesto(t.Testo.Id, Aspetto: a);
        var mostra = _comando ?? new ModificaTesto(t.Testo.Id);
        _prova = mostra.Applica(_progetto);
        InProva?.Invoke(mostra);
        InvalidateVisual();

        static double Distanza(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_primaLettera >= 0) { _primaLettera = -1; e.Pointer.Capture(null); return; }
        if (_t is not { } t) return;
        var c = _comando;
        (_t, _prova, _comando, _guide) = (null, null, null, default);
        e.Pointer.Capture(null);
        InvalidateVisual();
        if (t.Mosso) { if (c is not null) Fatto?.Invoke(c); else ProvaFinita?.Invoke(); }
        else if (t.GiaScelto && t.Presa == Presa.Dentro) Scrivi?.Invoke(t.Testo.Id, Lettera(t.Testo, t.Da)); // secondo clic: si scrive
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _primaLettera = -1;
        Ferma();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_sotto is null) return;
        _sotto = null;
        InvalidateVisual();
    }

    private int Lettera(ClipTesto t, Point p) =>
        Composto(t).Lettera((float)((p.X - Quadro.X) / Scala), (float)((p.Y - Quadro.Y) / Scala));

    private static (int Da, int A) Parola(string s, int i)
    {
        int da = Math.Min(i, s.Length), a = da;
        while (da > 0 && !char.IsWhiteSpace(s[da - 1])) da--;
        while (a < s.Length && !char.IsWhiteSpace(s[a])) a++;
        return (da, a);
    }

    private TestoComposto Composto(ClipTesto t) => TestoComposto.Componi(Vero(t).Testo, t.Aspetto, Adesso.Larghezza, Adesso.Altezza);
    private double Scala => Quadro.Width / TestoComposto.Quadro(Adesso.Larghezza, Adesso.Altezza).Larghezza;

    /// <summary>Freccia su e giù, Inizio e Fine: seguono le righe che si vedono, non quelle scritte.</summary>
    public int? Muovi(Key tasto)
    {
        if (_scrittura is not { } s || Adesso.Testi.Find(t => t.Id == s.Id) is not { } testo) return null;
        var c = Composto(testo);
        var riga = c.RigaDi(s.Cursore);
        return tasto switch
        {
            Key.Up => riga == 0 ? 0 : c.LetteraInRiga(c.Cursore(s.Cursore).X, riga - 1),
            Key.Down => riga == c.Righe.Count - 1 ? s.Testo.Length : c.LetteraInRiga(c.Cursore(s.Cursore).X, riga + 1),
            Key.Home => c.Righe[riga].Primo,
            Key.End => c.Righe[riga].Primo + c.Righe[riga].Lunghezza,
            _ => null,
        };
    }

    // ───────────── Disegno ─────────────

    public override void Render(DrawingContext c)
    {
        var q = Quadro;
        if (q.Width <= 0) return;
        if (_avviso is { } avviso)
        {
            var scritta = Tinte.Scritta(avviso, 18, Tinte.Chiaro, q.Width - 40);
            var r = new Rect(q.Center.X - scritta.Width / 2 - 14, q.Y + 12, scritta.Width + 28, scritta.Height + 14);
            c.DrawRectangle(Tinte.Velo, new Pen(Tinte.Ambra), r, 4, 4);
            c.DrawText(scritta, new Point(r.X + 14, r.Y + 7));
        }
        if (_inMoto) return;

        if (_t is { Mosso: true, Presa: Presa.Dentro })
        {
            // I margini consigliati, appena visibili, e le guide a cui il testo si è attaccato.
            var m = Math.Min(q.Width, q.Height) * RitoccoTesto.Margine;
            c.DrawRectangle(null, new Pen(Tinte.AmbraVelo, 1, DashStyle.Dash), q.Deflate(m));
            var guida = new Pen(Tinte.Ambra);
            if (_guide.X is { } x) c.DrawLine(guida, new Point(q.X + x * q.Width, q.Y), new Point(q.X + x * q.Width, q.Bottom));
            if (_guide.Y is { } y) c.DrawLine(guida, new Point(q.X, q.Y + y * q.Height), new Point(q.Right, q.Y + y * q.Height));
        }

        foreach (var t in Visti)
        {
            var scritto = _scrittura?.Id == t.Id;
            if (t.Id != _scelto && t.Id != _sotto && !scritto) continue;
            var r = Riquadro(t);
            c.DrawRectangle(null, new Pen(t.Id == _scelto || scritto ? Tinte.Ambra : Tinte.Secondario, 1, scritto ? DashStyle.Dash : null), r);
            if (scritto) { DisegnaCursore(c, t); continue; }
            if (t.Id != _scelto) continue;
            foreach (var a in Angoli(r)) c.DrawRectangle(Tinte.Ambra, new Pen(Tinte.Fondo), new Rect(a.X - 4, a.Y - 4, 8, 8), 1, 1);
            foreach (var a in Lati(r)) c.DrawRectangle(Tinte.Ambra, new Pen(Tinte.Fondo), new Rect(a.X - 3, a.Y - 7, 6, 14), 2, 2);
        }
    }

    private void DisegnaCursore(DrawingContext c, ClipTesto t)
    {
        var s = _scrittura!.Value;
        var (composto, q, k) = (Composto(t), Quadro, Scala);
        int da = Math.Min(s.Inizio, s.Cursore), a = Math.Max(s.Inizio, s.Cursore);
        for (var i = 0; da < a && i < composto.Righe.Count; i++)
        {
            var r = composto.Righe[i];
            int primo = Math.Max(da, r.Primo), ultimo = Math.Min(a, r.Primo + r.Lunghezza);
            if (ultimo <= primo) continue;
            double x1 = r.X + r.Punti[primo - r.Primo], x2 = r.X + r.Punti[ultimo - r.Primo], y = composto.Riquadro.Top + i * composto.AltezzaRiga;
            c.FillRectangle(Tinte.AmbraVelo, new Rect(q.X + x1 * k, q.Y + y * k, (x2 - x1) * k, composto.AltezzaRiga * k));
        }
        if (!_acceso) return;
        var (x, alto, basso) = composto.Cursore(s.Cursore);
        c.FillRectangle(Tinte.Ambra, new Rect(Math.Round(q.X + x * k) - 1, q.Y + alto * k, 2, (basso - alto) * k));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _battito.Stop();
    }
}
