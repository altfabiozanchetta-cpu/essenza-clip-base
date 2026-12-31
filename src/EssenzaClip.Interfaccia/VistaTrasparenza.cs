using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// Sta sopra l'anteprima, sotto le scritte: la forma della clip in trasparenza si trascina, si ingrandisce e si allarga dove si vede.
/// La figura la disegna il compositore; qui ci sono solo contorno, maniglie e guide.
/// </summary>
internal sealed class VistaTrasparenza : Control, ICustomHitTest
{
    private enum Presa { Dentro, Angolo, Largo, Alto }

    private const double Maniglia = 9;

    private readonly VistaAnteprima _vista;
    private readonly Cursor _sposta = new(StandardCursorType.SizeAll), _ingrandisci = new(StandardCursorType.BottomRightCorner),
        _allarga = new(StandardCursorType.SizeWestEast), _alza = new(StandardCursorType.SizeNorthSouth);
    private Progetto _progetto = new();
    private Progetto? _prova;
    private int _fotogramma;
    private bool _inMoto, _storyboard;
    private string? _scelto, _sotto, _arriva;
    private (Presa Presa, ClipTrasparente Clip, Point Da, bool Mosso)? _t;
    private Comando? _comando;
    private (double? X, double? Y) _guide;

    public event Action<string>? Scelto;
    public event Action<Comando>? InProva;
    public event Action<Comando>? Fatto;
    public event Action? ProvaFinita;

    public VistaTrasparenza(VistaAnteprima vista)
    {
        _vista = vista;
        ClipToBounds = true;
        _vista.Cambiata += InvalidateVisual;
    }

    // ───────────── Stato ─────────────

    public void Mostra(Progetto progetto, int fotogramma, string? scelto, bool inMoto, bool storyboard)
    {
        if (ReferenceEquals(progetto, _progetto) && fotogramma == _fotogramma && scelto == _scelto && inMoto == _inMoto && storyboard == _storyboard) return;
        if (!ReferenceEquals(progetto, _progetto)) (_t, _prova, _comando, _guide) = (null, null, null, default);
        (_progetto, _fotogramma, _scelto, _inMoto, _storyboard) = (progetto, fotogramma, scelto, inMoto, storyboard);
        InvalidateVisual();
    }

    /// <summary>Un comando in prova dal pannello: il contorno lo segue.</summary>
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

    /// <summary>Una clip trascinata qui sopra: dice in quale forma cadrebbe, e la accende.</summary>
    public PostoTrasparenza? Arriva(Point? punto, Materiale? m)
    {
        var id = punto is { } p && m is not null && m.Tipo != TipoMateriale.Audio && Vista is { } t && Contiene(t, p) ? t.Id : null;
        if (id != _arriva) { _arriva = id; InvalidateVisual(); }
        return id is null ? null : new PostoTrasparenza(id, 0);
    }

    // ───────────── Misure ─────────────

    private Progetto Adesso => _prova ?? _progetto;
    private Rect Quadro => _vista.Quadro;

    /// <summary>Quella di questo momento: ce n'è al massimo una. Il segnaposto vuoto, nel video, c'è solo se è scelto.</summary>
    private ClipTrasparente? Vista => _inMoto || Quadro.Width <= 0 ? null
        : Adesso.Trasparenze.Find(t => _fotogramma >= t.Da && _fotogramma < t.Da + t.Durata && (_storyboard || t.Id == _scelto || (t.Materiale is not null && _fotogramma < Trasparenze.Fine(Adesso, t))));

    internal Rect Riquadro(ClipTrasparente t)
    {
        var q = Quadro;
        double l = t.Larghezza * q.Width, a = t.Altezza * q.Height;
        return new Rect(q.X + t.X * q.Width - l / 2, q.Y + t.Y * q.Height - a / 2, l, a);
    }

    /// <summary>La forma può uscire dal quadro: le maniglie restano sempre dentro, se no non si prenderebbero.</summary>
    internal (Point Angolo, Point Largo, Point Alto)[] Maniglie(ClipTrasparente t)
    {
        var r = Riquadro(t);
        var c = r.Center;
        var v = r.Intersect(Quadro.Deflate(6));
        return [(v.TopLeft, new(v.X, Dentro(c.Y, v.Y, v.Bottom)), new(Dentro(c.X, v.X, v.Right), v.Y)), (v.BottomRight, new(v.Right, Dentro(c.Y, v.Y, v.Bottom)), new(Dentro(c.X, v.X, v.Right), v.Bottom)),
            (v.TopRight, new(v.X, Dentro(c.Y, v.Y, v.Bottom)), new(Dentro(c.X, v.X, v.Right), v.Y)), (v.BottomLeft, new(v.Right, Dentro(c.Y, v.Y, v.Bottom)), new(Dentro(c.X, v.X, v.Right), v.Bottom))];

        static double Dentro(double x, double da, double a) => Math.Clamp(x, da, Math.Max(da, a));
    }

    private bool Contiene(ClipTrasparente t, Point p)
    {
        var r = Riquadro(t);
        if (!Quadro.Contains(p) || !r.Contains(p)) return false;
        double x = (p.X - r.Center.X) / (r.Width / 2), y = (p.Y - r.Center.Y) / (r.Height / 2);
        return t.Forma == FormaTrasparente.Rettangolo || x * x + y * y <= 1;
    }

    private static bool Vicino(Point a, Point b) => Math.Abs(a.X - b.X) <= Maniglia && Math.Abs(a.Y - b.Y) <= Maniglia;

    private (Presa Presa, ClipTrasparente Clip)? Sotto(Point p)
    {
        if (Vista is not { } t) return null;
        if (t.Id == _scelto)
        {
            var m = Maniglie(t);
            if (m.Any(x => Vicino(x.Angolo, p))) return (Presa.Angolo, t);
            if (m.Any(x => Vicino(x.Largo, p))) return (Presa.Largo, t);
            if (m.Any(x => Vicino(x.Alto, p))) return (Presa.Alto, t);
        }
        // Con una clip del video scelta, trascinare l'immagine sposta la sua inquadratura: qui si lascia passare.
        else if (_vista.SiTrascina) return null;
        return Contiene(t, p) ? (Presa.Dentro, t) : null;
    }

    public bool HitTest(Point p) => _t is not null || Sotto(p) is not null;

    // ───────────── Mouse ─────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Sotto(p) is not { } qui) return;
        e.Handled = true;
        // Il doppio clic qui non apre una scritta: mentre si regola la forma capita per sbaglio.
        Scelto?.Invoke(qui.Clip.Id);
        _t = (qui.Presa, qui.Clip, p, false);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_t is not { } t)
        {
            var sotto = Sotto(p);
            Cursor = sotto?.Presa switch { Presa.Angolo => _ingrandisci, Presa.Largo => _allarga, Presa.Alto => _alza, Presa.Dentro => _sposta, _ => null };
            if (_sotto != sotto?.Clip.Id) { _sotto = sotto?.Clip.Id; InvalidateVisual(); }
            return;
        }
        var q = Quadro;
        var v = p - t.Da;
        if (!t.Mosso && Math.Abs(v.X) + Math.Abs(v.Y) < 4) return;
        _t = t with { Mosso = true };
        _guide = default;
        var centro = Riquadro(t.Clip).Center;
        ClipTrasparente nuova;
        if (t.Presa == Presa.Dentro)
        {
            // Con Alt si sposta libera, senza attaccarsi al centro.
            (nuova, var gx, var gy) = RitoccoTrasparenza.Muovi(t.Clip, v.X / q.Width, v.Y / q.Height, e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 0 : 0.014);
            _guide = (gx, gy);
        }
        else
        {
            var k = t.Presa switch
            {
                Presa.Largo => Quanto(p.X - centro.X, t.Da.X - centro.X),
                Presa.Alto => Quanto(p.Y - centro.Y, t.Da.Y - centro.Y),
                _ => Quanto(Distanza(p, centro), Distanza(t.Da, centro)),
            };
            nuova = RitoccoTrasparenza.Ingrandisci(t.Clip, t.Presa == Presa.Alto ? 1 : k, t.Presa == Presa.Largo ? 1 : k);
        }
        var c = new ModificaTrasparenza(nuova);
        _comando = nuova == t.Clip ? null : c;
        _prova = c.Applica(_progetto);
        InProva?.Invoke(c);
        InvalidateVisual();

        static double Quanto(double ora, double prima) => Math.Abs(ora) / Math.Max(12, Math.Abs(prima));
        static double Distanza(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_t is not { } t) return;
        var c = _comando;
        (_t, _prova, _comando, _guide) = (null, null, null, default);
        e.Pointer.Capture(null);
        InvalidateVisual();
        if (!t.Mosso) return;
        if (c is not null) Fatto?.Invoke(c); else ProvaFinita?.Invoke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Ferma();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_sotto is null) return;
        _sotto = null;
        InvalidateVisual();
    }

    // ───────────── Disegno ─────────────

    public override void Render(DrawingContext c)
    {
        if (Vista is not { } t) return;
        var (q, scelta, arriva) = (Quadro, t.Id == _scelto, t.Id == _arriva);
        if (!scelta && !arriva && t.Id != _sotto) return;
        using var ritaglio = c.PushClip(q);
        if (_guide.X is { } x) c.DrawLine(new Pen(Tinte.Ambra), new Point(q.X + x * q.Width, q.Y), new Point(q.X + x * q.Width, q.Bottom));
        if (_guide.Y is { } y) c.DrawLine(new Pen(Tinte.Ambra), new Point(q.X, q.Y + y * q.Height), new Point(q.Right, q.Y + y * q.Height));

        var r = Riquadro(t);
        var penna = new Pen(scelta || arriva ? Tinte.Ambra : Tinte.Secondario, arriva ? 2 : 1);
        if (t.Forma == FormaTrasparente.Ellisse) c.DrawEllipse(arriva ? Tinte.AmbraVelo : null, penna, r.Center, r.Width / 2, r.Height / 2);
        else c.DrawRectangle(arriva ? Tinte.AmbraVelo : null, penna, r);
        if (!scelta) return;
        if (t.Forma == FormaTrasparente.Ellisse) c.DrawRectangle(null, new Pen(Tinte.AmbraVelo, 1, DashStyle.Dash), r);
        foreach (var (angolo, largo, alto) in Maniglie(t))
        {
            c.DrawRectangle(Tinte.Ambra, new Pen(Tinte.Fondo), new Rect(largo.X - 3, largo.Y - 7, 6, 14), 2, 2);
            c.DrawRectangle(Tinte.Ambra, new Pen(Tinte.Fondo), new Rect(alto.X - 7, alto.Y - 3, 14, 6), 2, 2);
            c.DrawRectangle(Tinte.Ambra, new Pen(Tinte.Fondo), new Rect(angolo.X - 4, angolo.Y - 4, 8, 8), 1, 1);
        }
    }
}
