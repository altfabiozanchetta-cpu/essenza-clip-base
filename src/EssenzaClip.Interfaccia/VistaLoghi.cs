using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>«I miei loghi»: un clic lo mette nel video, la stella dice qual è il predefinito.</summary>
internal sealed partial class VistaProprieta
{
    private readonly Dictionary<string, Bitmap?> _loghi = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>L'elenco dei loghi è cambiato.</summary>
    public void AggiornaLoghi() => Ridisegna();

    private void MieiLoghi(Progetto p)
    {
        Etichetta("I miei loghi");
        var (elenco, primo) = (Loghi.Miei.Elenco(), Loghi.Miei.Predefinito()?.Nome);
        var gia = p.Grafica.Exists(g => Loghi.Miei.Riconosce(p.Materiale(g.Materiale).Percorso));
        foreach (var l in elenco)
        {
            var figura = new Image { Source = Figura(l.File), Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center };
            var metti = Bottone(l.Nome, gia ? "Prende il posto del logo che c'è" : "Lo mette in basso a sinistra", () => MettiLogo?.Invoke(l));
            metti.HorizontalAlignment = HorizontalAlignment.Stretch;
            var stella = Bottone(l.Nome == primo ? "★" : "☆", l.Nome == primo ? "È il predefinito: Claude usa questo" : "Fallo diventare il predefinito", () => { Loghi.Miei.ScegliPredefinito(l.Nome); Ridisegna(); });
            var via = Bottone("×", "Toglilo dall'elenco. I video già fatti non cambiano", () => TogliLogo?.Invoke(l));
            var riga = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 6 };
            Control[] pezzi = [figura, metti, stella, via];
            for (var i = 0; i < pezzi.Length; i++) { Grid.SetColumn(pezzi[i], i); riga.Children.Add(pezzi[i]); }
            _corpo.Children.Add(riga);
        }
        Pulsante("Carica un logo…", () => CaricaLogo?.Invoke(), "Un'immagine dal disco, meglio un PNG con lo sfondo trasparente");
    }

    private static Button Bottone(string nome, string spiegazione, Action cosa)
    {
        var b = new Button { Content = nome, Focusable = false };
        ToolTip.SetTip(b, spiegazione);
        b.Click += (_, _) => cosa();
        return b;
    }

    private Bitmap? Figura(string file)
    {
        if (_loghi.TryGetValue(file, out var pronta)) return pronta;
        try { using var f = File.OpenRead(file); pronta = Bitmap.DecodeToHeight(f, 52); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { pronta = null; }
        return _loghi[file] = pronta;
    }
}
