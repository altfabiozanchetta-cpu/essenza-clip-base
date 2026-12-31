using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using EssenzaClip.Motore.Media;

namespace EssenzaClip.Interfaccia;

/// <summary>I colori di Essenza per quello che si disegna a mano (gli stessi di Stili/Colori.axaml).</summary>
internal static class Tinte
{
    private static ImmutableSolidColorBrush P(uint c) => new(Color.FromUInt32(c));
    public static readonly IImmutableBrush Fondo = P(0xFF111214), Superficie = P(0xFF1A1B1E), Linea = P(0xFF26272B), Testo = P(0xFFC9C3B8),
        Chiaro = P(0xFFF0EBE0), Secondario = P(0xFF9A948A), Ambra = P(0xFFE0A83A), Errore = P(0xFFE0533A),
        Velo = P(0xB0111214), AmbraVelo = P(0x40E0A83A), Nero = P(0xFF000000), Onda = P(0xFF8A7444), Clip = P(0xFF2E3036);
    private static readonly Typeface Carattere = new("Segoe UI");

    public static FormattedText Scritta(string s, double misura, IBrush colore, double massimo = double.PositiveInfinity)
    {
        var t = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Carattere, misura, colore) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (!double.IsInfinity(massimo)) t.MaxTextWidth = Math.Max(1, massimo);
        return t;
    }

    /// <summary>La miniatura nel formato di Avalonia. Solo dal thread della finestra.</summary>
    public static unsafe Bitmap Immagine(Miniatura m)
    {
        if (m.PerLaFinestra is Bitmap pronta) return pronta;
        fixed (byte* d = m.Dati)
        {
            var b = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque, (nint)d, new PixelSize(m.Larghezza, m.Altezza), new Vector(96, 96), m.Larghezza * 4);
            m.PerLaFinestra = b;
            return b;
        }
    }
}
