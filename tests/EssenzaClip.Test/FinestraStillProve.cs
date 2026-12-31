using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace EssenzaClip.Test;

/// <summary>Super still nella finestra: la sagoma si disegna con i clic e poi si ritocca.</summary>
public partial class FinestraProve
{
    [Fact]
    public Task IlSuperStillConIlMouse() => Fai(f =>
    {
        Pronta(f);
        Point In(double x, double y) { var q = f.Vista.Quadro; return f.Still.TranslatePoint(new Point(q.X + x * q.Width, q.Y + y * q.Height), f)!.Value; }
        void Clic(double x, double y) { var p = In(x, y); f.MouseMove(p); f.MouseDown(p, MouseButton.Left); f.MouseUp(p, MouseButton.Left); Dispatcher.UIThread.RunJobs(); }
        void Premuto(string nome) { f.Proprieta.GetVisualDescendants().OfType<Button>().First(x => Equals(x.Content, nome)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Dispatcher.UIThread.RunJobs(); }

        f.Tempo.Scegli("v5");
        Dispatcher.UIThread.RunJobs();
        var prima = P(f);
        Premuto("Super still…");
        Assert.True(f.Still.Disegna);
        Clic(0.3, 0.3);
        Clic(0.6, 0.3);
        Clic(0.9, 0.9);
        Premi(f, PhysicalKey.Backspace); // l'ultimo era sbagliato
        Assert.Equal(2, f.Still.Punti.Count);
        // Esc lascia tutto com'era.
        Premi(f, PhysicalKey.Escape);
        Assert.False(f.Still.Disegna);
        Assert.Same(prima, P(f));

        Premuto("Super still…");
        Clic(0.3, 0.3);
        Clic(0.6, 0.25);
        Clic(0.7, 0.6);
        Clic(0.35, 0.998); // sul bordo: il punto va fuori
        Aspetta(() => false, 1);
        Fotografa(f, "super-still-disegno.png");
        Clic(0.3, 0.3); // chiude
        var s = P(f).Video[0].Still!;
        Assert.Equal(4, s.Sagoma.Count);
        Assert.InRange(s.Sagoma[1].X, 0.59, 0.61);
        Assert.True(s.Sagoma[3].Y > 1.05);
        Assert.False(f.Still.Disegna);

        // Un punto si trascina: un solo Annulla.
        var (da, a) = (In(0.6, 0.25), In(0.65, 0.2));
        f.MouseMove(da);
        f.MouseDown(da, MouseButton.Left);
        f.MouseMove(new Point((da.X + a.X) / 2, (da.Y + a.Y) / 2));
        f.MouseMove(a);
        f.MouseUp(a, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(P(f).Video[0].Still!.Sagoma[1].X, 0.64, 0.66);
        Aspetta(() => false, 1);
        Fotografa(f, "super-still.png");
        Premuto("Sfondo");
        Assert.True(P(f).Video[0].Still!.SfondoFermo);
        for (var i = 0; i < 3; i++) Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Null(P(f).Video[0].Still);
    }, TreClip("still"));

    [Fact]
    public Task IlSuperStillSuUnaRipresa() => Fai(f =>
    {
        Pronta(f);
        f.Esegui(new EssenzaClip.Motore.Comandi.ProponiCopione());
        var s = P(f).Copione!.Scene[0].Id;
        f.Esegui(new EssenzaClip.Motore.Comandi.MettiRipresa(s, "m1"));
        var r = P(f).Copione!.Scene[0].Riprese[0].Id;
        f.MostraStoryboard(false);
        f.Tempo.Scegli(s);
        Dispatcher.UIThread.RunJobs();
        f.DisegnaSagoma(r); // dal montaggio passa da solo allo storyboard
        Assert.True(f.Still.Disegna);
        foreach (var (x, y) in new[] { (0.3, 0.3), (0.6, 0.3), (0.5, 0.7) })
        {
            var q = f.Vista.Quadro;
            var p = f.Still.TranslatePoint(new Point(q.X + x * q.Width, q.Y + y * q.Height), f)!.Value;
            f.MouseMove(p);
            f.MouseDown(p, MouseButton.Left);
            f.MouseUp(p, MouseButton.Left);
        }
        Premi(f, PhysicalKey.Enter);
        Assert.Equal(3, P(f).Copione!.Scene[0].Riprese[0].Still!.Sagoma.Count);
        Assert.Equal(3, f.Still.Punti.Count); // il contorno resta, da ritoccare
        Premi(f, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Null(P(f).Copione!.Scene[0].Riprese[0].Still);
    }, TreClip("still-ripresa"));
}
