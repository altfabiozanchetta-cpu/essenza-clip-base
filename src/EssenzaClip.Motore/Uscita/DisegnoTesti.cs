using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>Disegna i testi, con ombra, contorno o fascia e il loro modo di comparire. Ogni lavoro (anteprima, esportazione) ha il suo.</summary>
public sealed class DisegnoTesti : IDisposable
{
    /// <summary>Quanto si vede di un testo in un momento. Lettere = quante (solo macchina da scrivere). Scende = di quanto è ancora sotto, in righe.</summary>
    public readonly record struct Momento(double Opacita, double[]? Righe, int Lettere, double Scende)
    {
        public bool Intero => Righe is null && Lettere == int.MaxValue;
    }

    /// <summary>I testi già disegnati: uno fermo si disegna una volta sola.</summary>
    private readonly Dictionary<(string, Aspetto, int, int), (SKImage Immagine, int X, int Y)> _pronti = [];

    /// <summary>Com'è il testo in questo fotogramma. Null = non si vede. Fine = la fine del video.</summary>
    public static Momento? Adesso(ClipTesto t, int fine, int fotogramma, int righe)
    {
        fine = Math.Min(fine, t.A);
        if (fotogramma < t.Da || fotogramma >= fine) return null;
        var a = t.Aspetto;
        int durata = fine - t.Da, passati = fotogramma - t.Da;
        if (a.Comparsa == Comparsa.Niente) return new Momento(1, null, int.MaxValue, 0);

        // In un testo breve entrata e uscita si accorciano: in mezzo deve restare il tempo di leggere.
        var uscita = Math.Min(a.Uscita, durata * 0.3);
        var opacita = uscita > 0 ? Morbido(Math.Clamp((fine - fotogramma) / (uscita + 1), 0, 1)) : 1;
        var entrata = DurataEntrata(t, durata, righe);
        if (entrata <= 0 || passati >= entrata) return new Momento(opacita, null, int.MaxValue, 0);

        var q = (passati + 1) / (entrata + 1);
        switch (a.Comparsa)
        {
            case Comparsa.Salita:
                return new Momento(Morbido(q) * opacita, null, int.MaxValue, 0.45 * Math.Pow(1 - q, 3));
            case Comparsa.RigaPerRiga:
                // Ogni riga comincia quando quella prima è a poco più di metà.
                var una = 1 / (1 + (righe - 1) * 0.6);
                return new Momento(opacita, [.. Enumerable.Range(0, righe).Select(i => Morbido(Math.Clamp((q - i * 0.6 * una) / una, 0, 1)))], int.MaxValue, 0);
            case Comparsa.Macchina:
                return new Momento(opacita, null, (int)Math.Ceiling(q * t.Testo.Length), 0);
            default:
                return new Momento(Morbido(q) * opacita, null, int.MaxValue, 0);
        }
    }

    private static double Morbido(double x) => x * x * (3 - 2 * x);

    /// <summary>Dopo quanti fotogrammi il testo si vede tutto.</summary>
    public static double DurataEntrata(ClipTesto t, int durata, int righe)
    {
        var e = t.Aspetto.Comparsa switch
        {
            Comparsa.Niente => 0,
            Comparsa.RigaPerRiga => t.Aspetto.Entrata * (1 + (righe - 1) * 0.6),
            Comparsa.Macchina => t.Aspetto.Entrata * Math.Max(1, t.Testo.Length / 8.0),
            _ => t.Aspetto.Entrata,
        };
        return Math.Min(e, durata * 0.5);
    }

    public void Disegna(SKCanvas tela, int larghezza, int altezza, Progetto p, ClipTesto t, int fine, int fotogramma)
    {
        if (fotogramma < t.Da || fotogramma >= t.A || string.IsNullOrWhiteSpace(t.Testo)) return;
        var c = TestoComposto.Componi(t.Testo, t.Aspetto, p.Larghezza, p.Altezza);
        if (Adesso(t, fine, fotogramma, c.Righe.Count) is not { } m) return;
        var scala = Math.Min(larghezza, altezza) / TestoComposto.LatoCorto;

        if (!m.Intero)
        {
            using var velo = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(m.Opacita * 255)) };
            if (m.Opacita < 1) tela.SaveLayer(velo); else tela.Save();
            tela.Scale(scala);
            Blocco(tela, c, t.Aspetto, m.Righe, m.Lettere);
            tela.Restore();
            return;
        }

        var (immagine, x, y) = Pronto(t, c, larghezza, altezza, scala);
        var giu = (float)(m.Scende * c.AltezzaRiga * scala);
        using var pennello = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(m.Opacita * 255)) };
        tela.DrawImage(immagine, x, y + giu, new SKSamplingOptions(giu == 0 ? SKFilterMode.Nearest : SKFilterMode.Linear), pennello);
    }

    private (SKImage, int, int) Pronto(ClipTesto t, TestoComposto c, int larghezza, int altezza, float scala)
    {
        var chiave = (t.Testo, t.Aspetto with { Comparsa = 0, Entrata = 0, Uscita = 0 }, larghezza, altezza);
        if (_pronti.TryGetValue(chiave, out var pronto)) return pronto;
        if (_pronti.Count >= 12) Svuota();

        var r = c.Riquadro;
        r.Inflate(c.Grandezza, c.Grandezza);
        int x = (int)Math.Floor(r.Left * scala), y = (int)Math.Floor(r.Top * scala);
        int destra = (int)Math.Ceiling(r.Right * scala), basso = (int)Math.Ceiling(r.Bottom * scala);
        // Lontano dal quadro non serve disegnare: un testo enorme non deve riempire la memoria.
        (x, y) = (Math.Clamp(x, -larghezza, larghezza), Math.Clamp(y, -altezza, altezza));
        int l = Math.Clamp(destra - x, 1, 3 * larghezza), a = Math.Clamp(basso - y, 1, 3 * altezza);
        using var s = SKSurface.Create(new SKImageInfo(l, a, SKColorType.Bgra8888, SKAlphaType.Premul));
        s.Canvas.Clear(SKColors.Transparent);
        s.Canvas.Translate(-x, -y);
        s.Canvas.Scale(scala);
        Blocco(s.Canvas, c, t.Aspetto, null, int.MaxValue);
        return _pronti[chiave] = (s.Snapshot(), x, y);
    }

    /// <summary>Il disegno vero, nel quadro da 1080. Prima tutto quello che sta sotto, poi le lettere: l'ombra di una riga non sporca quella prima.</summary>
    private static void Blocco(SKCanvas tela, TestoComposto c, Aspetto a, double[]? opacita, int lettere)
    {
        var colore = SKColor.Parse(a.Colore);
        // Sotto un testo scuro serve chiaro.
        var chiaro = 0.299 * colore.Red + 0.587 * colore.Green + 0.114 * colore.Blue > 110;
        var fondo = chiaro ? SKColors.Black : SKColors.White;
        var g = c.Grandezza;

        if (a.Sostegno == Sostegno.Fascia)
        {
            var r = c.Riquadro;
            r.Inflate(g * 0.42f, g * 0.12f);
            using var p = new SKPaint { Color = Con(fondo, 165, opacita?[0] ?? 1), IsAntialias = true };
            tela.DrawRoundRect(r, g * 0.16f, g * 0.16f, p);
        }
        else if (a.Sostegno == Sostegno.Ombra)
        {
            // Un alone largo che abbassa lo sfondo e un'ombra stretta che stacca il bordo. Le lettere sotto sono più grosse:
            // sfocando quelle vere, sottili, sul chiaro non resterebbe quasi niente.
            Strato(g * 0.26f, g * 0.30f, g * 0.02f, 125);
            Strato(g * 0.07f, g * 0.11f, g * 0.015f, 190);
        }
        else if (a.Sostegno == Sostegno.Contorno)
            PerRiga((r, forza) =>
            {
                using var p = new SKPaint { Color = Con(fondo, 235, forza), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = g * 0.11f, StrokeJoin = SKStrokeJoin.Round };
                Lettere(r, p, 0);
            });

        PerRiga((r, forza) =>
        {
            using var p = new SKPaint { Color = Con(colore, 255, forza), IsAntialias = true };
            Lettere(r, p, 0);
        });

        void Strato(float sfoca, float grosse, float giu, byte quanto) => PerRiga((r, forza) =>
        {
            using var filtro = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sfoca);
            using var p = new SKPaint { Color = Con(fondo, quanto, forza), IsAntialias = true, MaskFilter = filtro, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = grosse, StrokeJoin = SKStrokeJoin.Round };
            Lettere(r, p, giu);
        });

        void PerRiga(Action<RigaComposta, double> cosa)
        {
            for (var i = 0; i < c.Righe.Count; i++)
            {
                var forza = opacita?[i] ?? 1;
                if (forza > 0) cosa(c.Righe[i], forza);
            }
        }

        void Lettere(RigaComposta r, SKPaint p, float giu)
        {
            foreach (var pezzo in r.Pezzi)
            {
                var (segni, punti) = (pezzo.Segni, pezzo.Punti);
                if (lettere < r.Primo + r.Lunghezza)
                {
                    var visti = Enumerable.Range(0, segni.Length).Where(i => r.Primo + pezzo.Lettere[i] < lettere).ToList();
                    (segni, punti) = ([.. visti.Select(i => pezzo.Segni[i])], [.. visti.Select(i => pezzo.Punti[i])]);
                }
                if (segni.Length == 0) continue;
                using var b = new SKTextBlobBuilder();
                b.AddPositionedRun(segni, pezzo.Font, punti);
                using var blob = b.Build();
                if (blob is not null) tela.DrawText(blob, r.X, r.Base + giu, p);
            }
        }
    }

    private static SKColor Con(SKColor c, byte alfa, double forza) => c.WithAlpha((byte)Math.Round(alfa * forza));

    private void Svuota()
    {
        foreach (var (i, _, _) in _pronti.Values) i.Dispose();
        _pronti.Clear();
    }

    public void Dispose() => Svuota();
}

/// <summary>Le cose da dire a chi ha scritto un testo: se non si fa in tempo a leggerlo, se esce dal video.</summary>
public static class ControlloTesti
{
    /// <summary>Lettere al secondo: oltre, chi guarda non finisce di leggere (i sottotitoli dei film stanno sotto 17-20). Con le lingue orientali molte meno.</summary>
    public const double LettereAlSecondo = 20, OrientaliAlSecondo = 9;

    public static IReadOnlyList<string> Installati => Caratteri.Installati;

    public static IReadOnlyList<string> Avvisi(Progetto p, ClipTesto t)
    {
        var avvisi = new List<string>();
        var linea = new LineaTempo(p).Durata;
        var fine = linea > 0 ? Math.Min(t.A, linea) : t.A;
        if (fine <= t.Da) return ["Comincia dopo la fine del video: non si vede."];
        var serve = t.Testo.Where(c => !char.IsWhiteSpace(c)).Sum(c => c is >= '⺀' and <= '鿿' ? 1 / OrientaliAlSecondo : 1 / LettereAlSecondo);
        var durata = p.Secondi(fine - t.Da);
        if (durata < serve) avvisi.Add($"Resta {durata:0.0} secondi: per leggerlo con calma ne servono {Math.Ceiling(serve * 10) / 10:0.0}.");

        var c = TestoComposto.Componi(t.Testo, t.Aspetto, p.Larghezza, p.Altezza);
        var (l, a) = TestoComposto.Quadro(p.Larghezza, p.Altezza);
        if (c.Riquadro.Left < -1 || c.Riquadro.Top < -1 || c.Riquadro.Right > l + 1 || c.Riquadro.Bottom > a + 1) avvisi.Add("Esce dal bordo del video.");
        return avvisi;
    }
}
