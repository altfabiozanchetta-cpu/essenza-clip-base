using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>I passaggi fra due clip. Riempiono sempre tutto il quadro; logo e scritte si disegnano dopo, e restano fermi.</summary>
internal static class DisegnoPassaggi
{
    /// <param name="quanto">Da 0 a 1, estremi esclusi: a che punto è il passaggio.</param>
    /// <param name="esce">Disegna la clip che esce; <paramref name="entra"/> quella che entra.</param>
    public static void Disegna(SKCanvas tela, int larghezza, int altezza, Transizione tr, float quanto, Action esce, Action entra)
    {
        var quadro = SKRect.Create(larghezza, altezza);
        var forza = (float)tr.Forza;
        var colore = tr.ColoreVero() is { } c ? SKColor.Parse(c) : SKColors.Black;
        switch (tr.Tipo)
        {
            case TipoTransizione.Nero:
                if (quanto < 0.5f) esce(); else entra();
                // A metà resta pieno un istante: altrimenti, con pochi fotogrammi, il colore pieno non si vedrebbe mai.
                Velo(tela, colore, Morbido((1 - Math.Abs(2 * quanto - 1)) * 1.12f), SKBlendMode.SrcOver);
                break;

            case TipoTransizione.Lampo:
                // Si accende in fretta e si spegne piano, come un flash. La luce si somma: bruciano prima i chiari.
                const float acceso = 0.3f;
                if (quanto < acceso) esce(); else entra();
                var lampo = 1.1f * forza * (quanto < acceso ? Morbido(quanto / acceso) : MathF.Pow((1 - quanto) / (1 - acceso), 2));
                Velo(tela, colore, lampo, SKBlendMode.Plus);
                // Al culmine il colore copre tutto: sommarlo e basta lascerebbe vedere lo stacco.
                Velo(tela, colore, Morbido((lampo - 0.6f) / 0.4f), SKBlendMode.SrcOver);
                break;

            case TipoTransizione.Sfocatura:
                var sfuoca = MathF.Sin(MathF.PI * quanto) * altezza * 0.055f * forza;
                Strato(tela, Sfoca(sfuoca, sfuoca, quadro), () =>
                {
                    esce();
                    Sfuma(tela, Morbido((quanto - 0.2f) / 0.6f), entra);
                });
                break;

            case TipoTransizione.Tendina:
                esce();
                Tendina(tela, quadro, tr.Verso, Morbido(quanto), Math.Max(0.004f, 0.3f * forza), entra);
                break;

            case TipoTransizione.Scivola:
                var (vx, vy) = Direzione(tr.Verso);
                var fatto = Morbido(quanto);
                var scia = forza * 6 * quanto * (1 - quanto) / 1.5f; // la velocità: 1 nel mezzo
                Strato(tela, Sfoca(Math.Abs(vx) * scia * larghezza * 0.012f, Math.Abs(vy) * scia * altezza * 0.012f, quadro), () =>
                {
                    Spostata(tela, quadro, vx * fatto * larghezza, vy * fatto * altezza, esce);
                    Spostata(tela, quadro, vx * (fatto - 1) * larghezza, vy * (fatto - 1) * altezza, entra);
                });
                break;

            case TipoTransizione.Luce:
                esce();
                Sfuma(tela, Morbido((quanto - 0.25f) / 0.5f), entra);
                Luce(tela, quadro, tr.Verso, quanto, colore, forza);
                break;

            default:
                esce();
                Sfuma(tela, quanto, entra);
                break;
        }
    }

    private static float Morbido(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    private static (float X, float Y) Direzione(Verso v) => v switch { Verso.Sinistra => (-1, 0), Verso.Alto => (0, -1), Verso.Basso => (0, 1), _ => (1, 0) };

    private static void Velo(SKCanvas tela, SKColor colore, float quanto, SKBlendMode modo) =>
        tela.DrawColor(colore.WithAlpha((byte)Math.Round(Math.Clamp(quanto, 0, 1) * 255)), modo);

    /// <summary>La clip che entra si fonde intera, comprese le bande nere.</summary>
    private static void Sfuma(SKCanvas tela, float quanto, Action disegna)
    {
        if (quanto <= 0) return;
        if (quanto >= 1) { tela.DrawColor(SKColors.Black); disegna(); return; }
        using var velo = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(quanto * 255)) };
        tela.SaveLayer(velo);
        tela.Clear(SKColors.Black);
        disegna();
        tela.Restore();
    }

    /// <summary>I bordi si allungano: senza, la sfocatura porterebbe dentro il nero di fuori.</summary>
    private static SKImageFilter? Sfoca(float x, float y, SKRect quadro) => x < 0.3f && y < 0.3f ? null : SKImageFilter.CreateBlur(x, y, SKShaderTileMode.Clamp, null, quadro);

    private static void Strato(SKCanvas tela, SKImageFilter? filtro, Action disegna)
    {
        if (filtro is null) { disegna(); return; }
        using (filtro)
        using (var pennello = new SKPaint { ImageFilter = filtro })
        {
            tela.SaveLayer(pennello);
            tela.Clear(SKColors.Black);
            disegna();
            tela.Restore();
        }
    }

    private static void Spostata(SKCanvas tela, SKRect quadro, float x, float y, Action disegna)
    {
        tela.Save();
        tela.Translate(x, y);
        tela.ClipRect(quadro); // una clip che riempie il quadro ne esce: coprirebbe l'altra
        disegna();
        tela.Restore();
    }

    private static void Tendina(SKCanvas tela, SKRect quadro, Verso verso, float fatto, float orlo, Action entra)
    {
        var (vx, vy) = Direzione(verso);
        SKPoint Punto(float t) => new(vx == 0 ? 0 : (vx > 0 ? t : 1 - t) * quadro.Width, vy == 0 ? 0 : (vy > 0 ? t : 1 - t) * quadro.Height);
        var inizio = -orlo + fatto * (1 + orlo);
        // Cinque passi invece di due: l'orlo sfuma senza una riga dove comincia e dove finisce.
        float[] passi = [0, 0.25f, 0.5f, 0.75f, 1];
        using var sfuma = SKShader.CreateLinearGradient(Punto(inizio), Punto(inizio + orlo), [.. passi.Select(t => SKColors.Black.WithAlpha((byte)(255 * (1 - Morbido(t)))))], passi, SKShaderTileMode.Clamp);
        using var maschera = new SKPaint { Shader = sfuma, BlendMode = SKBlendMode.DstIn, IsDither = true };
        tela.SaveLayer();
        tela.Clear(SKColors.Black);
        entra();
        tela.DrawRect(quadro, maschera);
        tela.Restore();
    }

    /// <summary>Una luce che attraversa il quadro, come quella che entra in una macchina da presa aperta.</summary>
    private static void Luce(SKCanvas tela, SKRect quadro, Verso verso, float quanto, SKColor colore, float quanta)
    {
        var (vx, vy) = Direzione(verso);
        var onda = MathF.Sin(MathF.PI * quanto);
        Velo(tela, colore, onda * onda * 0.3f * quanta, SKBlendMode.Screen);

        float lungo = vx != 0 ? quadro.Width : quadro.Height, meta = lungo * 0.55f, posto = (quanto - 0.5f) * 1.5f * lungo;
        // Un poco storta: dritta sembrerebbe una tendina.
        var (dx, dy) = (vx + vy * 0.25f, vy + vx * 0.25f);
        var centro = new SKPoint(quadro.MidX + vx * posto, quadro.MidY + vy * posto);
        // Nel cuore quasi bianca, ai lati del suo colore: così sembra luce e non vernice.
        SKColor Tinta(float bianco, float a)
        {
            byte Verso(byte x) => (byte)(x + (255 - x) * bianco);
            return new(Verso(colore.Red), Verso(colore.Green), Verso(colore.Blue), (byte)(255 * Math.Min(1, a * onda * quanta)));
        }
        using var sfuma = SKShader.CreateLinearGradient(new(centro.X - dx * meta, centro.Y - dy * meta), new(centro.X + dx * meta, centro.Y + dy * meta),
            [Tinta(0, 0), Tinta(0, 0.4f), Tinta(0.35f, 0.85f), Tinta(0.8f, 1), Tinta(0.35f, 0.85f), Tinta(0, 0.4f), Tinta(0, 0)],
            [0, 0.22f, 0.4f, 0.5f, 0.6f, 0.78f, 1], SKShaderTileMode.Clamp);
        using var pennello = new SKPaint { Shader = sfuma, BlendMode = SKBlendMode.Screen, IsDither = true };
        tela.DrawRect(quadro, pennello);
    }
}
