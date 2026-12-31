using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// L'unica strada per disegnare il montaggio: la usano l'anteprima e l'esportazione, così quello che si vede è quello che esce.
/// Cambia solo la misura della tela.
/// </summary>
public sealed class Compositore(Progetto progetto, Sorgenti sorgenti)
{
    private readonly LineaTempo _linea = new(progetto);

    public LineaTempo Linea => _linea;

    /// <param name="intero">Il testo da far vedere tutto intero, senza comparsa: quello che l'utente sta scrivendo o spostando.</param>
    public void Disegna(SKCanvas tela, int larghezza, int altezza, int fotogramma, string? intero = null)
    {
        tela.Clear(SKColors.Black);

        var visibili = _linea.Visibili(fotogramma).ToList();
        if (visibili is [var esce, var entra])
            DisegnoPassaggi.Disegna(tela, larghezza, altezza, entra.Clip.Transizione, LineaTempo.Presenza(entra, fotogramma),
                () => DisegnaClip(tela, larghezza, altezza, esce, fotogramma), () => DisegnaClip(tela, larghezza, altezza, entra, fotogramma));
        else foreach (var t in visibili) DisegnaClip(tela, larghezza, altezza, t, fotogramma);

        foreach (var t in progetto.Trasparenze) sorgenti.Trasparenze.Disegna(tela, larghezza, altezza, progetto, sorgenti, t, fotogramma);
        foreach (var g in progetto.Grafica) DisegnaGrafica(tela, larghezza, altezza, g, fotogramma);
        foreach (var t in progetto.Testi.Where(t => !progetto.TestiGuida || t.Id == intero))
            sorgenti.Testi.Disegna(tela, larghezza, altezza, progetto, t.Id == intero ? t with { Aspetto = t.Aspetto with { Comparsa = Comparsa.Niente } } : t, _linea.Durata, fotogramma);

        var buio = Buio(fotogramma);
        if (buio > 0) tela.DrawColor(SKColors.Black.WithAlpha((byte)Math.Round(buio * 255)), SKBlendMode.SrcOver);
    }

    /// <summary>Quanto è coperto dal nero: 1 = tutto. Il primo e l'ultimo fotogramma sono neri del tutto.</summary>
    private double Buio(int n)
    {
        var buio = 0.0;
        if (progetto.DalNero > 0 && n < progetto.DalNero) buio = 1 - (double)n / progetto.DalNero;
        var mancano = _linea.Durata - 1 - n;
        if (progetto.AlNero > 0 && mancano < progetto.AlNero) buio = Math.Max(buio, 1 - (double)mancano / progetto.AlNero);
        return Math.Clamp(buio, 0, 1);
    }

    private void DisegnaClip(SKCanvas tela, int larghezza, int altezza, Tratto t, int fotogramma)
    {
        var c = t.Clip;
        var m = progetto.Materiale(c.Materiale);
        var muove = c.Movimento.Tipo != TipoMovimento.Fermo;
        var (x, y, l, a) = Dove(progetto, t, larghezza, altezza, fotogramma);
        var (grandeL, grandeA) = (l, a);
        if (muove)
        {
            // Si legge sempre alla misura più grande che servirà: cambiarla a ogni fotogramma vorrebbe dire riaprire il video.
            var (da, fino) = c.Movimento.Estremi(c.Inquadratura);
            (_, _, grandeL, grandeA) = Posa(progetto, c, larghezza, altezza, da.Zoom > fino.Zoom ? da : fino);
        }

        var secondi = c.Andatura.NelFile(c.Inizio, c.Durata, m.Fotogrammi(progetto.Fps), fotogramma - t.Da) / progetto.Fps;
        var immagine = sorgenti.Clip(c.Id, m, secondi, progetto.Fps, (int)Math.Ceiling(grandeL - 0.01), (int)Math.Ceiling(grandeA - 0.01), out var buttare, c.AlContrario);
        try
        {
            var dove = SKRect.Create((float)x, (float)y, (float)l, (float)a);
            // Se la misura è già quella giusta i punti si copiano; altrimenti si interpola.
            var esatta = Math.Abs(immagine.Width - l) < 0.5 && Math.Abs(immagine.Height - a) < 0.5;
            var come = esatta && !muove ? new SKSamplingOptions(SKFilterMode.Nearest)
                : immagine.Width > l * 1.6 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKFilterMode.Linear);
            tela.DrawImage(immagine, dove, come);
            // La parte sospesa ha la stessa misura e lo stesso posto di quella che si muove: combaciano sempre.
            if (c.Still is { } s) tela.DrawImage(sorgenti.Fermo(c.Id, m, s, progetto.Fps, (int)Math.Ceiling(grandeL - 0.01), (int)Math.Ceiling(grandeA - 0.01)), dove, come);
        }
        finally { if (buttare) immagine.Dispose(); }
    }

    /// <summary>Dove sta l'immagine di una clip in questo fotogramma, contando il movimento di camera.</summary>
    public static (double X, double Y, double Larghezza, double Altezza) Dove(Progetto p, Tratto t, int larghezza, int altezza, int fotogramma)
    {
        var c = t.Clip;
        return Posa(p, c, larghezza, altezza, c.Movimento.Tipo != TipoMovimento.Fermo ? c.Movimento.Punto(c.Inquadratura, (fotogramma - t.Da) / Math.Max(1.0, c.Durata - 1)) : null);
    }

    /// <summary>Dove sta e quanto è grande il materiale di una clip, in un quadro di queste misure.</summary>
    /// <param name="adesso">L'inquadratura di questo momento, se la camera si muove.</param>
    public static (double X, double Y, double Larghezza, double Altezza) Posa(Progetto p, ClipVideo c, int larghezza, int altezza, Inquadratura? adesso = null)
    {
        // In movimento niente arrotondamenti: un'immagine lenta andrebbe a scatti, un punto alla volta.
        return Posa(p.Materiale(c.Materiale), adesso ?? c.Inquadratura, larghezza, altezza, adesso is null);
    }

    internal static (double X, double Y, double Larghezza, double Altezza) Posa(Materiale m, Inquadratura q, int larghezza, int altezza, bool intero)
    {
        double sx = (double)larghezza / m.Larghezza, sy = (double)altezza / m.Altezza;
        var scala = (q.Modo == ModoInquadratura.Riempi ? Math.Max(sx, sy) : Math.Min(sx, sy)) * q.Zoom;
        double l = m.Larghezza * scala, a = m.Altezza * scala;
        return (Posto(larghezza, l, q.CentroX, intero), Posto(altezza, a, q.CentroY, intero), l, a);
    }

    /// <summary>Dove comincia il materiale, perché il centro scelto stia in mezzo al quadro. Se è più grande del quadro non lascia mai bordi vuoti.</summary>
    private static double Posto(double quadro, double materiale, double centro, bool intero)
    {
        if (materiale <= quadro) return (quadro - materiale) / 2;
        var posto = Math.Clamp(quadro / 2 - centro * materiale, quadro - materiale, 0);
        return intero ? Math.Round(posto) : posto;
    }

    private void DisegnaGrafica(SKCanvas tela, int larghezza, int altezza, ClipGrafica g, int fotogramma)
    {
        var fine = Math.Min(_linea.Durata, g.Durata is { } d ? g.Da + d : int.MaxValue);
        if (fotogramma < g.Da || fotogramma >= fine) return;
        var m = progetto.Materiale(g.Materiale);

        var a = Math.Max(1, (int)Math.Round(altezza * g.Altezza));
        var l = Math.Max(1, (int)Math.Round((double)a * m.Larghezza / m.Altezza));
        var margine = (float)Math.Round(altezza * g.Margine);
        var (x, y) = g.Posizione switch
        {
            Angolo.BassoSinistra => (margine, altezza - margine - a),
            Angolo.BassoDestra => (larghezza - margine - l, altezza - margine - a),
            Angolo.AltoSinistra => (margine, margine),
            Angolo.AltoDestra => (larghezza - margine - l, margine),
            _ => ((float)Math.Round((larghezza - l) / 2.0), (float)Math.Round((altezza - a) / 2.0)),
        };

        var opacita = g.Opacita;
        if (g.Entrata > 0) opacita *= Math.Clamp((fotogramma - g.Da + 1.0) / (g.Entrata + 1), 0, 1);
        if (g.Uscita > 0) opacita *= Math.Clamp((fine - fotogramma) / (g.Uscita + 1.0), 0, 1);

        var bordo = g.Ombra ? Math.Max(2, a / 8) : 0;
        var immagine = sorgenti.Grafica(g, m, l, a, bordo);
        using var pennello = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(opacita * 255)) };
        tela.DrawImage(immagine, x - bordo, y - bordo, new SKSamplingOptions(SKFilterMode.Nearest), pennello);
    }
}
