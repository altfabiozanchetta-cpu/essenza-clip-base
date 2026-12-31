using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Motore.Comandi;

namespace EssenzaClip.Test;

/// <summary>Velocità, al contrario e cambio di passo nel pannello.</summary>
public partial class FinestraProve
{
    [Fact]
    public Task LaVelocitaDalPannello() => Fai(f =>
    {
        Pronta(f);
        void Premuto(string nome)
        {
            var b = f.Proprieta.GetVisualDescendants().OfType<ToggleButton>().First(x => Equals(x.Content, nome));
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
        f.Tempo.Scegli("v5");
        Dispatcher.UIThread.RunJobs();
        Premuto("Al contrario");
        Assert.True(P(f).Video[0].AlContrario);
        Assert.True(P(f).Video[0].Muta || !P(f).Materiale(P(f).Video[0].Materiale).HaAudio);
        Premuto("Piano, poi veloce");
        Assert.True(P(f).Video[0].Accelerazione > 0);
        Premuto("Lenta");
        Assert.Equal((0.5, true), (P(f).Video[0].Velocita, P(f).Video[0].AlContrario));
        f.Proprieta.GetVisualDescendants().OfType<ToggleButton>().First(x => Equals(x.Content, "Veloce, poi piano")).BringIntoView();
        Aspetta(() => false, 2);
        Fotografa(f, "velocita.png");
        // Suona e va avanti anche al contrario.
        f.Muto = true;
        f.Riproduttore!.Vai(0);
        Assert.True(f.Riproduttore.Mostrati > 0);
        for (var i = 0; i < 3; i++) Premi(f, Avalonia.Input.PhysicalKey.Z, Avalonia.Input.RawInputModifiers.Control);
        Assert.True(P(f).Video[0].Andatura.Normale);
    }, TreClip("velocita"));
}
