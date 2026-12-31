using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>Sta sopra l'anteprima: la sagoma del super still si disegna con pochi clic, poi i suoi punti si trascinano.</summary>
internal sealed class VistaStill : Control, ICustomHitTest
{
    private const double Presa = 9, Bordo = 7;

    private readonly VistaAnteprima _vista;
    private readonly Cursor _croce = new(StandardCursorType.Cross), _mano = new(StandardCursorType.Hand);
    private List<PuntoSagoma> _punti = [];
    private Rect _parte; // dove sta l'immagine, in frazioni del quadro
    private Point? _mouse;
    private bool _visibile;
    private (int Punto, Point Da, bool Mosso)? _t;

    /// <summary>I punti mentre si trascinano, e se è finito.</summary>
    public event Action<IReadOnlyList<PuntoSagoma>, bool>? Cambiata;
    public event Action? Persa;
    /// <summary>Il giro è chiuso.</summary>
    public event Action<IReadOnlyList<PuntoSagoma>>? Chiusa;

    public VistaStill(VistaAnteprima vista)
    {
        _vista = vista;
        ClipToBounds = true;
        _vista.Cambiata += InvalidateVisual;
    }

    public bool Disegna { get; private set; }
    internal IReadOnlyList<PuntoSagoma> Punti => _punti;
    public bool Trascina => _t is not null;

    public void Comincia(Rect parte)
    {
        (Disegna, _visibile, _parte, _punti, _t) = (true, true, parte, [], null);
        Cursor = _croce;
        InvalidateVisual();
    }

    public void Lascia()
    {
        if (!Disegna) return;
        (Disegna, _visibile, _punti, Cursor) = (false, false, [], null);
        InvalidateVisual();
    }

    /// <param name="parte">Dove sta l'immagine; vuoto = niente da mostrare.</param>
    public void Mostra(SuperStill? s, Rect? parte)
    {
        if (Disegna || _t is not null) return;
        var visibile = s is { Sagoma.Count: > 2 } && parte is not null;
        if (!visibile && !_visibile) return;
        _visibile = visibile;
        if (visibile) (_parte, _punti) = (parte!.Value, [.. s!.Sagoma]);
        InvalidateVisual();
    }

    public bool Ferma()
    {
        if (_t is not { } t) return false;
        _t = null;
        _visibile = false; // la rimette la finestra, com'era
        InvalidateVisual();
        Persa?.Invoke();
        return t.Mosso;
    }

    public void TogliUltimo()
    {
        if (!Disegna || _punti.Count == 0) return;
        _punti.RemoveAt(_punti.Count - 1);
        InvalidateVisual();
    }

    public void Chiudi() { if (Disegna && _punti.Count > 2) Chiusa?.Invoke([.. _punti]); }

    // ───────────── Misure ─────────────

    private Rect Quadro => _vista.Quadro;
    private Rect Immagine => new(Quadro.X + _parte.X * Quadro.Width, Quadro.Y + _parte.Y * Quadro.Height, _parte.Width * Quadro.Width, _parte.Height * Quadro.Height);

    internal Point Dove(PuntoSagoma p) => new(Immagine.X + p.X * Immagine.Width, Immagine.Y + p.Y * Immagine.Height);

    /// <summary>I punti fuori dal quadro si prendono dal suo bordo.</summary>
    internal Point Maniglia(PuntoSagoma p)
    {
        var (d, q) = (Dove(p), Quadro.Deflate(4));
        return new(Math.Clamp(d.X, q.X, Math.Max(q.X, q.Right)), Math.Clamp(d.Y, q.Y, Math.Max(q.Y, q.Bottom)));
    }

    private PuntoSagoma Punto(Point p)
    {
        var (q, i) = (Quadro, Immagine);
        // Vicino al bordo del quadro la figura esce: il punto va fuori, se no lì il bordo sfumato la mangerebbe.
        var x = p.X < q.X + Bordo ? q.X - 0.12 * q.Width : p.X > q.Right - Bordo ? q.Right + 0.12 * q.Width : p.X;
        var y = p.Y < q.Y + Bordo ? q.Y - 0.12 * q.Height : p.Y > q.Bottom - Bordo ? q.Bottom + 0.12 * q.Height : p.Y;
        return new(Math.Clamp((x - i.X) / i.Width, -1, 2), Math.Clamp((y - i.Y) / i.Height, -1, 2));
    }

    private int Vicino(Point p) => _punti.FindIndex(x => Math.Abs(Maniglia(x).X - p.X) <= Presa && Math.Abs(Maniglia(x).Y - p.Y) <= Presa);

    /// <summary>Dopo quale punto passa la linea, qui sotto.</summary>
    private int SullaLinea(Point p)
    {
        if (!Quadro.Contains(p)) return -1;
        var k = 0;
        foreach (var (a, b, c, d) in SuperStill.Curva(_punti))
        {
            for (var t = 0.0; t <= 1; t += 0.04)
            {
                var u = 1 - t;
                double x = u * u * u * a.X + 3 * u * u * t * b.X + 3 * u * t * t * c.X + t * t * t * d.X, y = u * u * u * a.Y + 3 * u * u * t * b.Y + 3 * u * t * t * c.Y + t * t * t * d.Y;
                var v = Dove(new(x, y)) - p;
                if (v.X * v.X + v.Y * v.Y < 49) return k;
            }
            k++;
        }
        return -1;
    }

    public bool HitTest(Point p) => _t is not null || (Quadro.Width > 0 && (Disegna ? Quadro.Inflate(12).Contains(p) : _visibile && (Vicino(p) >= 0 || SullaLinea(p) >= 0)));

    // ───────────── Mouse ─────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        var p = e.GetPosition(this);
        var qui = Vicino(p);
        if (Disegna)
        {
            if (_punti.Count > 2 && (qui == 0 || e.ClickCount == 2)) { Chiudi(); return; }
            if (qui >= 0 || _punti.Count >= SuperStill.PuntiMassimi) return;
            _punti.Add(Punto(p));
            InvalidateVisual();
            return;
        }
        if (e.ClickCount == 2 && qui >= 0)
        {
            if (_punti.Count < 4) return;
            _punti.RemoveAt(qui);
            Cambiata?.Invoke([.. _punti], true);
            return;
        }
        var nuovo = false;
        if (qui < 0 && SullaLinea(p) is >= 0 and var dopo && _punti.Count < SuperStill.PuntiMassimi) { _punti.Insert(qui = dopo + 1, Punto(p)); nuovo = true; }
        if (qui < 0) return;
        _t = (qui, p, nuovo);
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _mouse = p;
        if (Disegna) { InvalidateVisual(); return; }
        if (_t is not { } t) { Cursor = _visibile && (Vicino(p) >= 0 || SullaLinea(p) >= 0) ? _mano : null; return; }
        if (!t.Mosso && Math.Abs(p.X - t.Da.X) + Math.Abs(p.Y - t.Da.Y) < 3) return;
        _t = t with { Mosso = true };
        _punti[t.Punto] = Punto(p);
        Cambiata?.Invoke([.. _punti], false);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_t is not { } t) return;
        _t = null;
        e.Pointer.Capture(null);
        if (t.Mosso) Cambiata?.Invoke([.. _punti], true);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Ferma();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _mouse = null;
        if (Disegna) InvalidateVisual();
    }

    // ───────────── Disegno ─────────────

    public override void Render(DrawingContext c)
    {
        if (!_visibile || Quadro.Width <= 0) return;
        using var ritaglio = c.PushClip(Quadro);
        if (Disegna)
        {
            var scritta = Tinte.Scritta(_punti.Count < 3 ? "Fai clic intorno alla figura, un punto alla volta. Esc = lascia stare" : "Per chiudere: clic sul primo punto, o Invio. Canc = togli l'ultimo", 13, Tinte.Chiaro);
            c.DrawRectangle(new SolidColorBrush(Color.FromArgb(200, 17, 18, 20)), null, new Rect(Quadro.Center.X - scritta.Width / 2 - 10, Quadro.Y + 10, scritta.Width + 20, scritta.Height + 10), 5, 5);
            c.DrawText(scritta, new Point(Quadro.Center.X - scritta.Width / 2, Quadro.Y + 15));
        }
        if (_punti.Count == 0) return;
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(Dove(_punti[0]), false);
            if (Disegna)
            {
                foreach (var p in _punti.Skip(1)) s.LineTo(Dove(p));
                if (_mouse is { } m) s.LineTo(m);
                s.EndFigure(false);
            }
            else
            {
                foreach (var (_, b, d, a) in SuperStill.Curva(_punti)) s.CubicBezierTo(Dove(b), Dove(d), Dove(a));
                s.EndFigure(true);
            }
        }
        // Prima scura e più larga: si legge anche sul chiaro.
        c.DrawGeometry(null, new Pen(Tinte.Fondo, 3), g);
        c.DrawGeometry(null, new Pen(Tinte.Ambra, 1.5), g);
        for (var i = 0; i < _punti.Count; i++)
        {
            var r = Disegna && i == 0 && _punti.Count > 2 ? 7 : 4;
            c.DrawEllipse(Tinte.Ambra, new Pen(Tinte.Fondo), Maniglia(_punti[i]), r, r);
        }
    }
}
