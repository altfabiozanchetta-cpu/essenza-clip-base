using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// Le clip in trasparenza: si preparano su una tela a parte, grande come la forma, poi si posano sul quadro.
/// La tela si riusa: con due video insieme ogni millesimo conta.
/// </summary>
internal sealed class DisegnoTrasparenze : IDisposable
{
    /// <summary>La sfocatura più forte, in frazioni dell'altezza del quadro.</summary>
    private const double SfocaturaMassima = 0.02;

    private SKSurface? _tela;
    private SKSizeI _misura;

    public void Disegna(SKCanvas quadro, int larghezza, int altezza, Progetto p, Sorgenti sorgenti, ClipTrasparente t, int fotogramma)
    {
        var presenza = Trasparenze.Presenza(p, t, fotogramma);
        if (presenza <= 0 || (t.Materiale is null && !p.Segnaposti)) return;

        double l = t.Larghezza * larghezza, a = t.Altezza * altezza;
        var dove = SKRect.Create((float)(t.X * larghezza - l / 2), (float)(t.Y * altezza - a / 2), (float)l, (float)a);
        var sfoca = t.Materiale is null ? 0 : t.Morbidezza * SfocaturaMassima * altezza;
        // Una figura sfocata non ha dettagli da perdere: si lavora in piccolo e si risparmia tempo.
        var scala = Math.Min(1, 3 / Math.Max(3, sfoca));
        int tl = Math.Max(1, (int)Math.Ceiling(l * scala)), ta = Math.Max(1, (int)Math.Ceiling(a * scala));

        var tela = Tela(tl, ta).Canvas;
        tela.Clear(SKColors.Transparent);
        var intera = SKRect.Create(tl, ta);
        if (t.Materiale is { } id) Clip(tela, p, sorgenti, t, p.Materiale(id), fotogramma, tl, ta, (float)(sfoca * scala));
        else using (var velo = new SKPaint { Color = SKColor.Parse("#F0EBE0") }) tela.DrawRect(intera, velo);
        Maschera(tela, intera, t);
        if (t.Materiale is null) Contorno(tela, intera, t.Forma);

        using var posa = new SKPaint
        {
            Color = SKColors.White.WithAlpha((byte)Math.Round(presenza * 255)),
            BlendMode = t.TogliNero && t.Materiale is not null ? SKBlendMode.Screen : SKBlendMode.SrcOver,
        };
        // Senza copia: la tela si riscrive solo al prossimo fotogramma.
        quadro.Save();
        quadro.Translate(dove.Left, dove.Top);
        quadro.Scale(dove.Width / tl, dove.Height / ta);
        using (var pronta = _tela!.Snapshot(new SKRectI(0, 0, tl, ta))) quadro.DrawImage(pronta, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), posa);
        quadro.Restore();
    }

    private SKSurface Tela(int larghezza, int altezza)
    {
        if (_tela is not null && _misura.Width == larghezza && _misura.Height == altezza) return _tela;
        _tela?.Dispose();
        _misura = new SKSizeI(larghezza, altezza);
        return _tela = SKSurface.Create(new SKImageInfo(larghezza, altezza, SKColorType.Bgra8888, SKAlphaType.Premul));
    }

    private static void Clip(SKCanvas tela, Progetto p, Sorgenti sorgenti, ClipTrasparente t, Materiale m, int fotogramma, int larghezza, int altezza, float sfoca)
    {
        var (x, y, l, a) = Compositore.Posa(m, t.Inquadratura, larghezza, altezza, false);
        var immagine = sorgenti.Clip(t.Id, m, (double)(t.Inizio + fotogramma - t.Da) / p.Fps, p.Fps, (int)Math.Ceiling(l - 0.01), (int)Math.Ceiling(a - 0.01), out var buttare);
        try
        {
            using var filtro = sfoca < 0.3f ? null : SKImageFilter.CreateBlur(sfoca, sfoca, SKShaderTileMode.Clamp, null, SKRect.Create(larghezza, altezza));
            using var pennello = new SKPaint { ImageFilter = filtro };
            tela.DrawImage(immagine, SKRect.Create((float)x, (float)y, (float)l, (float)a),
                immagine.Width > l * 1.6 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKFilterMode.Linear), pennello);
        }
        finally { if (buttare) immagine.Dispose(); }
    }

    private static void Maschera(SKCanvas tela, SKRect r, ClipTrasparente t)
    {
        // Almeno un filo di sfumatura, se no il bordo è a scalini. Più passi: con due soli si vede dove comincia.
        var bordo = (float)Math.Max(0.01, t.Bordo);
        float[] passi = [0, 0.25f, 0.5f, 0.75f, 1];
        SKColor[] tinte = [.. passi.Select(q => SKColors.Black.WithAlpha((byte)Math.Round(255 * (1 - q * q * (3 - 2 * q)))))];
        if (t.Forma == FormaTrasparente.Ellisse)
        {
            using var cerchio = SKShader.CreateRadialGradient(new SKPoint(0, 0), 1, tinte, [.. passi.Select(q => 1 - bordo + bordo * q)], SKShaderTileMode.Clamp,
                SKMatrix.CreateScaleTranslation(r.Width / 2, r.Height / 2, r.MidX, r.MidY));
            Taglia(cerchio);
            return;
        }
        // Il rettangolo sfuma prima in un verso e poi nell'altro. Il bordo è largo uguale sui quattro lati.
        var orlo = bordo * Math.Min(r.Width, r.Height) / 2;
        foreach (var (fine, lungo) in ((SKPoint, float)[])[(new SKPoint(r.Width, 0), r.Width), (new SKPoint(0, r.Height), r.Height)])
        {
            var q = orlo / lungo;
            using var riga = SKShader.CreateLinearGradient(new SKPoint(0, 0), fine, [.. tinte.Reverse(), .. tinte],
                [.. passi.Select(x => x * q), .. passi.Select(x => 1 - q + x * q)], SKShaderTileMode.Clamp);
            Taglia(riga);
        }

        void Taglia(SKShader sfuma)
        {
            using var maschera = new SKPaint { Shader = sfuma, BlendMode = SKBlendMode.DstIn, IsDither = true };
            tela.DrawRect(r, maschera);
        }
    }

    /// <summary>Il segnaposto si riconosce: una linea d'ambra tutta intorno.</summary>
    private static void Contorno(SKCanvas tela, SKRect r, FormaTrasparente forma)
    {
        var spesso = Math.Max(1.5f, r.Height / 250);
        using var linea = new SKPaint { Color = SKColor.Parse("#E0A83A"), IsStroke = true, StrokeWidth = spesso, IsAntialias = true };
        r.Inflate(-spesso, -spesso);
        if (forma == FormaTrasparente.Ellisse) tela.DrawOval(r, linea); else tela.DrawRect(r, linea);
    }

    public void Dispose() => _tela?.Dispose();
}
