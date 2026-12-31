using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Motore;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>I miei loghi nel pannello: carica, metti, cambia, predefinito, togli.</summary>
public partial class FinestraProve
{
    [Fact]
    public Task IMieiLoghi() => Fai(f =>
    {
        Pronta(f);
        List<Button> Tutti() => [.. f.Proprieta.GetVisualDescendants().OfType<Button>()];
        Button Vicino(string nome, int quale) => (Button)((Grid)Tutti().First(x => Equals(x.Content, nome)).Parent!).Children[quale];
        void Premuto(Button b) { b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs(); }
        string Usato() => P(f).Materiale(Assert.Single(P(f).Grafica).Materiale).NomeFile;

        f.Tempo.Scegli(null);
        Dispatcher.UIThread.RunJobs();
        var prima = Loghi.Miei.Predefinito()!.Nome;
        try
        {
            f.AggiungiLogo(LoghiProve.Immagine("finestra-prova.png", new SKColor(60, 160, 220)));
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("caricato", f.Stato);
            Assert.Empty(P(f).Grafica); // caricare non cambia il video
            Premuto(Vicino("anello", 1));
            Assert.Equal("anello.png", Usato());
            Premuto(Vicino("finestra prova", 1)); // prende il suo posto
            Assert.Equal("finestra-prova.png", Usato());
            Vicino("finestra prova", 1).BringIntoView();
            Aspetta(() => false, 1);
            Fotografa(f, "loghi.png");
            Premi(f, Avalonia.Input.PhysicalKey.Z, Avalonia.Input.RawInputModifiers.Control);
            Assert.Equal("anello.png", Usato());
            Premuto(Vicino("finestra prova", 2));
            Assert.Equal("finestra prova", Loghi.Miei.Predefinito()!.Nome);
            Assert.Equal("★", Vicino("finestra prova", 2).Content);
            Premuto(Vicino("finestra prova", 3));
            Assert.DoesNotContain(Tutti(), x => Equals(x.Content, "finestra prova"));
        }
        finally
        {
            if (Loghi.Miei.Trova("finestra prova") is not null) Loghi.Miei.Togli("finestra prova");
            Loghi.Miei.ScegliPredefinito(prima);
        }
    }, TreClip("loghi"));
}
