using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Interfaccia;

/// <summary>Mostra i fotogrammi del riproduttore, al centro e senza deformarli.</summary>
public sealed class VistaAnteprima : Control
{
    private Riproduttore? _riproduttore;
    private WriteableBitmap? _immagine;
    private bool _inAttesa;

    public int Fotogramma { get; private set; }
    public event Action? Cambiata;

    private readonly Cursor _mano = new(StandardCursorType.SizeAll);
    private Point? _da;

    /// <summary>L'immagine viene trascinata: spostamento dall'inizio in frazioni del quadro, e se è finita.</summary>
    public event Action<double, double, bool>? Trascinata;
    public event Action? TrascinamentoPerso;
    /// <summary>Doppio clic sull'immagine: il punto, in frazioni del quadro.</summary>
    public event Action<double, double>? DoppioClic;

    /// <summary>Vero quando trascinare serve a spostare l'inquadratura.</summary>
    public bool SiTrascina
    {
        get;
        set { field = value; Cursor = value ? _mano : null; }
    }

    public Riproduttore? Riproduttore
    {
        get => _riproduttore;
        set
        {
            if (_riproduttore is not null) _riproduttore.Pronto -= Avvisata;
            _riproduttore = value;
            if (value is not null) value.Pronto += Avvisata;
            Avvisata();
        }
    }

    private void Avvisata() => Dispatcher.UIThread.Post(Chiedi);

    private void Chiedi()
    {
        if (_inAttesa || TopLevel.GetTopLevel(this) is not { } finestra) return;
        _inAttesa = true;
        finestra.RequestAnimationFrame(_ =>
        {
            _inAttesa = false;
            if (_riproduttore is not { } r) return;
            if (r.Prendi(Copia)) { InvalidateVisual(); Cambiata?.Invoke(); }
            if (r.InMoto) Chiedi(); // a ogni aggiornamento dello schermo si guarda se è ora del prossimo
        });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Avvisata();
    }

    private unsafe void Copia(SKBitmap b, int fotogramma)
    {
        var misura = new PixelSize(b.Width, b.Height);
        if (_immagine is null || _immagine.PixelSize != misura)
        {
            _immagine?.Dispose();
            _immagine = new WriteableBitmap(misura, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }
        using var dove = _immagine.Lock();
        for (var r = 0; r < b.Height; r++)
            Buffer.MemoryCopy((byte*)b.GetPixels() + (long)r * b.RowBytes, (byte*)dove.Address + (long)r * dove.RowBytes, dove.RowBytes, b.Width * 4);
        Fotogramma = fotogramma;
    }

    /// <summary>Dove sta l'immagine dentro la vista.</summary>
    internal Rect Quadro
    {
        get
        {
            if (_immagine is null) return default;
            var s = Math.Min(Bounds.Width / _immagine.PixelSize.Width, Bounds.Height / _immagine.PixelSize.Height);
            var (l, a) = (_immagine.PixelSize.Width * s, _immagine.PixelSize.Height * s);
            return new Rect((Bounds.Width - l) / 2, (Bounds.Height - a) / 2, l, a);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount == 2 && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && Quadro is { Width: > 0 } q && q.Contains(e.GetPosition(this)))
        {
            e.Handled = true; // altrimenti il clic toglierebbe la tastiera alla scritta appena nata
            var p = e.GetPosition(this);
            DoppioClic?.Invoke((p.X - q.X) / q.Width, (p.Y - q.Y) / q.Height);
            return;
        }
        if (!SiTrascina || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !Quadro.Contains(e.GetPosition(this))) return;
        _da = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Segui(e, false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_da is null) return;
        Segui(e, true);
        _da = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_da is null) return;
        _da = null;
        TrascinamentoPerso?.Invoke();
    }

    private void Segui(PointerEventArgs e, bool finito)
    {
        if (_da is not { } da || Quadro is not { Width: > 0, Height: > 0 } q) return;
        var v = e.GetPosition(this) - da;
        Trascinata?.Invoke(v.X / q.Width, v.Y / q.Height, finito);
    }

    public override void Render(DrawingContext c)
    {
        c.FillRectangle(Tinte.Fondo, new Rect(Bounds.Size)); // così anche i bordi sentono il mouse
        if (_immagine is null) return;
        using (c.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality }))
            c.DrawImage(_immagine, Quadro);
    }
}
