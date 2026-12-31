using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// Dà al compositore le immagini di cui ha bisogno. Tiene aperti i lettori delle clip vicine e le immagini già caricate.
/// Ogni lavoro (anteprima, esportazione) ha il suo: non si divide fra thread.
/// </summary>
/// <param name="copie">Per l'anteprima: se la copia leggera è pronta si usa quella. Null = sempre gli originali (esportazione).</param>
public sealed class Sorgenti(CopieLeggere? copie = null) : IDisposable
{
    private const int LettoriMassimi = 7; // tre insieme, in un passaggio con una clip in trasparenza sopra; gli altri per chi va avanti e indietro

    private sealed record Aperto(LettoreVideo Lettore, string File, int Larghezza, int Altezza) { public long Uso; }

    // Un lettore per clip e non per file: nella dissolvenza fra due pezzi dello stesso video servono due punti diversi insieme.
    private readonly Dictionary<string, Aperto> _lettori = [];
    private readonly Dictionary<string, (SKImage Immagine, int Larghezza)> _immagini = [];
    private readonly Dictionary<string, SKImage> _grafiche = [];
    private long _uso;

    public DisegnoTesti Testi { get; } = new();
    internal DisegnoTrasparenze Trasparenze { get; } = new();

    /// <summary>L'immagine di una clip a un suo istante. Va buttata subito dopo il disegno se «buttare» è vero.</summary>
    /// <param name="larghezza">Quanto grande servirà sullo schermo tutto il materiale: inutile leggerlo più grande.</param>
    /// <param name="alContrario">La clip va all'indietro: il lettore si prepara i fotogrammi prima di questo.</param>
    public SKImage Clip(string clip, Materiale m, double secondi, int fps, int larghezza, int altezza, out bool buttare, bool alContrario = false)
    {
        if (m.Tipo == TipoMateriale.Immagine)
        {
            buttare = false;
            return Immagine(m, larghezza, altezza);
        }

        var file = copie?.VideoPronto(m, fps) ?? m.Percorso;
        // Una copia leggera si legge intera: è già piccola.
        var (l, a) = file == m.Percorso ? (Math.Min(larghezza, m.Larghezza), Math.Min(altezza, m.Altezza)) : (0, 0);
        if (!_lettori.TryGetValue(clip, out var aperto) || aperto.File != file || aperto.Larghezza != l || aperto.Altezza != a)
        {
            aperto?.Lettore.Dispose();
            _lettori.Remove(clip);
            if (_lettori.Count >= LettoriMassimi)
            {
                var vecchio = _lettori.MinBy(x => x.Value.Uso);
                vecchio.Value.Lettore.Dispose();
                _lettori.Remove(vecchio.Key);
            }
            aperto = new Aperto(new LettoreVideo(file, l, a), file, l, a);
            _lettori[clip] = aperto;
        }
        aperto.Uso = ++_uso;
        var q = alContrario ? aperto.Lettore.LeggiIndietro(secondi) : aperto.Lettore.Leggi(secondi);
        buttare = true;
        return SKImage.FromPixels(new SKImageInfo(q.Larghezza, q.Altezza, SKColorType.Bgra8888, SKAlphaType.Opaque), q.Dati, q.Passo);
    }

    private sealed record Sospeso(string File, int Istante, int Larghezza, int Altezza, SKImage Intera) { public SuperStill? Di; public SKImage? Strato; public long Uso; }

    private readonly Dictionary<string, Sospeso> _sospesi = [];

    /// <summary>La parte ferma di un super still, col bordo già sfumato. Si legge e si ritaglia una volta sola, poi si tiene.</summary>
    internal SKImage Fermo(string clip, Materiale m, SuperStill s, int fps, int larghezza, int altezza)
    {
        var file = copie?.VideoPronto(m, fps) ?? m.Percorso;
        var (l, a) = file == m.Percorso ? (Math.Min(larghezza, m.Larghezza), Math.Min(altezza, m.Altezza)) : (0, 0);
        if (!_sospesi.TryGetValue(clip, out var f) || f.File != file || f.Istante != s.Istante || f.Larghezza != l || f.Altezza != a)
        {
            Butta(clip);
            if (_sospesi.Count >= 4) Butta(_sospesi.MinBy(x => x.Value.Uso).Key);
            // Il lettore resta aperto fra gli altri: scegliendo l'istante con il cursore se ne leggono tanti di fila.
            using var letta = Clip("fermo " + clip, m, (double)s.Istante / fps, fps, larghezza, altezza, out _);
            using var copia = SKSurface.Create(new SKImageInfo(letta.Width, letta.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            copia.Canvas.DrawImage(letta, 0, 0);
            _sospesi[clip] = f = new Sospeso(file, s.Istante, l, a, copia.Snapshot());
        }
        f.Uso = ++_uso;
        if (s.Sagoma.Count < 3) return f.Intera;
        if (f.Strato is not null && ReferenceEquals(f.Di, s)) return f.Strato;
        f.Strato?.Dispose();
        f.Di = s;
        return f.Strato = Ritaglia(f.Intera, s);
    }

    private static SKImage Ritaglia(SKImage intera, SuperStill s)
    {
        var (l, a) = (intera.Width, intera.Height);
        using var tela = SKSurface.Create(new SKImageInfo(l, a, SKColorType.Bgra8888, SKAlphaType.Premul));
        tela.Canvas.DrawImage(intera, 0, 0);
        using var linea = new SKPath();
        linea.MoveTo(Punto(s.Sagoma[0]));
        foreach (var (_, b, c, d) in SuperStill.Curva(s.Sagoma)) linea.CubicTo(Punto(b), Punto(c), Punto(d));
        linea.Close();
        var sfuma = (float)(s.Bordo * Math.Min(l, a));
        using var filtro = sfuma > 0.3f ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sfuma, false) : null;
        using var pieno = new SKPaint { Color = SKColors.White, IsAntialias = true, MaskFilter = filtro };
        // Su un livello a parte: così il ritaglio vale anche dove la sagoma non arriva.
        using var come = new SKPaint { BlendMode = s.SfondoFermo ? SKBlendMode.DstOut : SKBlendMode.DstIn };
        tela.Canvas.SaveLayer(come);
        tela.Canvas.DrawPath(linea, pieno);
        tela.Canvas.Restore();
        return tela.Snapshot();

        SKPoint Punto(PuntoSagoma p) => new((float)(p.X * l), (float)(p.Y * a));
    }

    private void Butta(string clip)
    {
        if (!_sospesi.Remove(clip, out var f)) return;
        f.Strato?.Dispose();
        f.Intera.Dispose();
    }

    private SKImage Immagine(Materiale m, int larghezza, int altezza)
    {
        // Rimpicciolita una volta sola, bene: disegnarla grande a ogni fotogramma sarebbe lento e sfarfallerebbe.
        var l = Math.Min(larghezza, m.Larghezza);
        if (_immagini.TryGetValue(m.Percorso, out var c) && c.Larghezza == l) return c.Immagine;
        c.Immagine?.Dispose(); // ricordate per file e non per id: un altro progetto può avere un altro «m1»
        var nuova = Rimpicciolisci(Carica(m), l, Math.Min(altezza, m.Altezza));
        _immagini[m.Percorso] = (nuova, l);
        return nuova;
    }

    /// <summary>La grafica pronta da disegnare, con la sua ombra, larga e alta quanto serve più il bordo.</summary>
    public SKImage Grafica(ClipGrafica g, Materiale m, int larghezza, int altezza, int bordo)
    {
        var chiave = $"{m.Percorso}|{larghezza}x{altezza}|{bordo}";
        if (_grafiche.TryGetValue(chiave, out var pronta)) return pronta;
        if (_grafiche.Count > 30) { foreach (var i in _grafiche.Values) i.Dispose(); _grafiche.Clear(); }

        using var logo = Rimpicciolisci(Carica(m), larghezza, altezza);
        using var s = SKSurface.Create(new SKImageInfo(larghezza + 2 * bordo, altezza + 2 * bordo, SKColorType.Bgra8888, SKAlphaType.Premul));
        s.Canvas.Clear(SKColors.Transparent);
        using var pennello = new SKPaint();
        if (bordo > 0)
        {
            // Un'ombra scura tutta intorno: un logo chiaro si legge anche su un cielo chiaro.
            using var ombra = SKImageFilter.CreateDropShadow(0, bordo / 8f, bordo / 3f, bordo / 3f, new SKColor(0, 0, 0, 200));
            pennello.ImageFilter = ombra;
            s.Canvas.DrawImage(logo, bordo, bordo, pennello);
        }
        else s.Canvas.DrawImage(logo, 0, 0, pennello);
        return _grafiche[chiave] = s.Snapshot();
    }

    private static SKBitmap Carica(Materiale m)
    {
        if (!File.Exists(m.Percorso)) throw new ErroreMontaggio($"Il file «{m.Percorso}» non c'è.");
        using var codec = SKCodec.Create(m.Percorso) ?? throw new ErroreMontaggio($"«{m.NomeFile}» non è un'immagine leggibile.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var b = new SKBitmap(info);
        if (codec.GetPixels(info, b.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            b.Dispose();
            throw new ErroreMontaggio($"«{m.NomeFile}» non è un'immagine leggibile.");
        }
        return codec.EncodedOrigin == SKEncodedOrigin.TopLeft ? b : Raddrizza(b, codec.EncodedOrigin);
    }

    /// <summary>Le foto del telefono dicono nel file da che parte sta l'alto.</summary>
    private static SKBitmap Raddrizza(SKBitmap b, SKEncodedOrigin verso)
    {
        using (b)
        {
            int l = b.Width, a = b.Height;
            var girata = verso is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            var m = verso switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, l, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, l, 0, -1, a, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, a, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, a, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, a, -1, 0, l, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, l, 0, 0, 1),
                _ => SKMatrix.Identity,
            };
            var dritta = new SKBitmap(new SKImageInfo(girata ? a : l, girata ? l : a, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var c = new SKCanvas(dritta);
            c.Clear(SKColors.Transparent);
            c.SetMatrix(m);
            c.DrawBitmap(b, 0, 0);
            return dritta;
        }
    }

    /// <summary>A metà per volta finché si può, poi la misura giusta: bordi puliti anche da 1024 a 130 punti.</summary>
    private static SKImage Rimpicciolisci(SKBitmap b, int larghezza, int altezza)
    {
        larghezza = Math.Max(1, larghezza);
        altezza = Math.Max(1, altezza);
        while (b.Width >= larghezza * 2 && b.Height >= altezza * 2)
        {
            var meta = b.Resize(new SKSizeI(b.Width / 2, b.Height / 2), new SKSamplingOptions(SKFilterMode.Linear));
            b.Dispose();
            b = meta;
        }
        if (b.Width != larghezza || b.Height != altezza)
        {
            var giusta = b.Resize(new SKSizeI(larghezza, altezza), new SKSamplingOptions(SKCubicResampler.Mitchell));
            b.Dispose();
            b = giusta;
        }
        using (b) return SKImage.FromBitmap(b);
    }

    public void Dispose()
    {
        foreach (var l in _lettori.Values) l.Lettore.Dispose();
        foreach (var i in _immagini.Values) i.Immagine.Dispose();
        foreach (var clip in _sospesi.Keys.ToList()) Butta(clip);
        foreach (var i in _grafiche.Values) i.Dispose();
        Testi.Dispose();
        Trasparenze.Dispose();
        _lettori.Clear();
        _immagini.Clear();
        _grafiche.Clear();
    }
}
