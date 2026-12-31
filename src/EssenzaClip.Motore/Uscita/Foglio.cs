using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>Fotogrammi da guardare, in JPEG: uno solo, oppure tanti insieme con il loro tempo scritto sopra.</summary>
public static class Foglio
{
    public const int LarghezzaMassima = 1560;

    /// <summary>Il montaggio, con lo stesso compositore dell'anteprima e dell'esportazione.</summary>
    public static byte[] Montaggio(Progetto p, IReadOnlyList<int> fotogrammi, CopieLeggere? copie, Func<int, string>? nome = null)
    {
        using var sorgenti = new Sorgenti(copie);
        var compositore = new Compositore(p, sorgenti);
        return Crea(p.Larghezza, p.Altezza, fotogrammi.Count, (tela, l, a, i) =>
        {
            compositore.Disegna(tela, l, a, fotogrammi[i]);
            var ora = Ora(p.Secondi(fotogrammi[i]));
            return nome is null ? ora : $"{nome(fotogrammi[i])}  ·  {ora}";
        });
    }

    /// <summary>Il contenuto di un file, prima di montarlo.</summary>
    public static byte[] Materiale(Materiale m, int quanti)
    {
        if (m.Tipo == TipoMateriale.Audio) throw new ErroreMontaggio($"«{m.NomeFile}» è un audio: non c'è niente da guardare.");
        if (m.Tipo == TipoMateriale.Immagine) quanti = 1;
        var p = new Progetto { Larghezza = m.Larghezza, Altezza = m.Altezza, Materiali = [m with { Id = "m1" }] };
        p = p with { Video = [new ClipVideo { Id = "v1", Materiale = "m1", Durata = m.Tipo == TipoMateriale.Immagine ? 1 : Math.Max(1, m.Fotogrammi(p.Fps)) }] };
        return Montaggio(p, Sparsi(new LineaTempo(p).Durata, quanti), null);
    }

    /// <summary>Punti alla stessa distanza, ognuno nel mezzo del suo pezzo.</summary>
    public static IReadOnlyList<int> Sparsi(int durata, int quanti, int da = 0)
    {
        quanti = Math.Clamp(quanti, 1, Math.Max(1, Math.Min(60, durata)));
        return Enumerable.Range(0, quanti).Select(i => da + (int)((i + 0.5) * durata / quanti)).ToList();
    }

    /// <summary>Minuti:secondi,decimi.</summary>
    public static string Ora(double secondi)
    {
        var decimi = (long)Math.Round(secondi * 10);
        return $"{decimi / 600}:{decimi / 10 % 60:00},{decimi % 10}";
    }

    private static byte[] Crea(int larghezza, int altezza, int quanti, Func<SKCanvas, int, int, int, string> disegna)
    {
        if (quanti == 0) throw new ErroreMontaggio("Non c'è niente da guardare.");
        // Le colonne che danno un foglio circa largo quanto alto, un poco orizzontale.
        var colonne = quanti == 1 ? 1 : Math.Clamp((int)Math.Round(Math.Sqrt(quanti * 1.4 * altezza / larghezza)), 1, quanti);
        var righe = (quanti + colonne - 1) / colonne;
        const int spazio = 6;
        var scala = Math.Min(1, Math.Min((LarghezzaMassima - (colonne - 1.0) * spazio) / (colonne * larghezza), (LarghezzaMassima - (righe - 1.0) * spazio) / (righe * altezza)));
        int l = Math.Max(2, (int)(larghezza * scala)), a = Math.Max(2, (int)(altezza * scala));

        using var foglio = new SKBitmap(new SKImageInfo(colonne * l + (colonne - 1) * spazio, righe * a + (righe - 1) * spazio, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var tutto = new SKCanvas(foglio);
        tutto.Clear(new SKColor(60, 60, 60));
        using var cella = new SKBitmap(new SKImageInfo(l, a, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var carattere = new SKFont(SKTypeface.FromFamilyName("Segoe UI"), Math.Clamp(a / 12f, 12, 22));
        using var testo = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var fondo = new SKPaint { Color = new SKColor(0, 0, 0, 170) };
        for (var i = 0; i < quanti; i++)
        {
            string ora;
            using (var tela = new SKCanvas(cella)) ora = disegna(tela, l, a, i);
            float x = i % colonne * (l + spazio), y = i / colonne * (a + spazio);
            tutto.DrawBitmap(cella, x, y);
            if (quanti == 1) break;
            // In alto a sinistra: il logo sta di solito in basso.
            tutto.DrawRect(x, y, carattere.MeasureText(ora) + 10, carattere.Size * 1.35f, fondo);
            tutto.DrawText(ora, x + 5, y + carattere.Size, carattere, testo);
        }
        using var dati = foglio.Encode(SKEncodedImageFormat.Jpeg, 86);
        return dati.ToArray();
    }
}
