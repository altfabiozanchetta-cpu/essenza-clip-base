using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Test;

/// <summary>
/// Le foto del manuale e dei tutorial, facendo davvero i passi scritti lì: ESSENZA_CLIP_TUTORIAL è una cartella
/// con «materiale» (foto e una canzone) e, se c'è, «copione.eclip» (sempre una copia). Le foto vanno in «foto».
/// </summary>
public partial class FinestraProve
{
    private static readonly string? CartellaTutorial = Environment.GetEnvironmentVariable("ESSENZA_CLIP_TUTORIAL");

    private static readonly string Titolo = Environment.GetEnvironmentVariable("ESSENZA_CLIP_TITOLO") ?? "Il mio video";

    private static void Scatta(FinestraPrincipale f, string nome, double secondi = 1.5)
    {
        Aspetta(() => false, 1);
        Thread.Sleep((int)(secondi * 1000));
        f.MouseMove(new Point(f.Bounds.Width / 2, 20)); // via dai pulsanti: niente suggerimenti nella foto
        Aspetta(() => false, 1);
        Fotografa(f, nome);
        var dove = Path.Combine(CartellaTutorial!, "foto");
        Directory.CreateDirectory(dove);
        File.Copy(Campioni.Foto(nome), Path.Combine(dove, nome), true);
    }

    private static void PremiBottone(FinestraPrincipale f, string testo)
    {
        Button? b = null;
        Assert.True(Aspetta(() => (b = f.GetVisualDescendants().OfType<Button>().FirstOrDefault(x => Equals(x.Content, testo) && x.IsEffectivelyVisible)) is not null), $"Non trovo «{testo}»");
        b!.BringIntoView();
        Aspetta(() => false, 1);
        Clic(f, b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), f)!.Value);
        Aspetta(() => false, 1);
    }

    [Fact]
    public Task IlPrimoVideoConFotoECanzone()
    {
        Assert.SkipUnless(CartellaTutorial is not null, "Foto del manuale: ESSENZA_CLIP_TUTORIAL");
        return Fai(f =>
        {
            f.Muto = true;
            Scatta(f, "t2-1-vuota.png");
            var ricevi = f.Ricevi([Path.Combine(CartellaTutorial!, "materiale")]);
            Assert.True(Aspetta(() => ricevi.IsCompleted, 60));
            Assert.True(P(f).Materiali.Count > 3);
            f.Banco.Montaggio.SalvaCome(Path.Combine(CartellaTutorial!, Titolo + ".eclip"));
            Scatta(f, "t2-2-materiali.png", 4);

            PremiBottone(f, "Metti tutto in fila");
            Assert.Single(P(f).Audio);
            Assert.Equal(P(f).Materiali.Count - 1, P(f).Video.Count);
            Scatta(f, "t2-3-in-fila.png", 4);

            // Come nel manuale: clic in un punto vuoto della linea del tempo.
            Clic(f, f.Tempo.TranslatePoint(new Point(f.Tempo.Bounds.Width / 2, f.Tempo.Riga(VistaTempo.Corsia.Testi).Y + 8), f)!.Value);
            Assert.Null(f.Tempo.Scelto);
            // Prima il passaggio, poi i tempi: così il conto torna.
            PremiBottone(f, "Dissolvenza");
            Assert.All(P(f).Video.Skip(1), c => Assert.True(c.Dissolvenza > 0));
            PremiBottone(f, "Adatta il video alla musica");
            var linea = new LineaTempo(P(f));
            Assert.Equal(P(f).Audio[0].Durata, linea.DurataVideo);
            PremiBottone(f, "Movimento lento in tutte le clip");
            Premi(f, PhysicalKey.Digit0, RawInputModifiers.Control);
            f.Riproduttore!.Vai(linea.DurataVideo / 2);
            Scatta(f, "t2-4-adatta.png", 3);

            f.Riproduttore!.Vai(60);
            Aspetta(() => f.Vista.Fotogramma == 60);
            f.NuovoTesto(0.5, 0.8);
            Aspetta(() => f.StoScrivendo);
            f.Casella.Text = Titolo;
            f.Casella.SelectionStart = f.Casella.SelectionEnd = f.Casella.CaretIndex = Titolo.Length;
            Dispatcher.UIThread.RunJobs();
            Scatta(f, "t2-5-titolo.png");
            f.FineScrittura();
            Assert.Single(P(f).Testi);

            // Una clip scelta: le sue regolazioni.
            var clip = linea.Tratti[P(f).Video.Count / 3];
            f.Riproduttore!.Vai((clip.Da + clip.A) / 2);
            Clic(f, Punto(f, (clip.Da + clip.A) / 2));
            Assert.Equal(clip.Clip.Id, f.Tempo.Scelto);
            Scatta(f, "t2-6-clip.png", 2);

            var video = Path.Combine(CartellaTutorial!, Titolo + ".mp4");
            Assert.False(File.Exists(video));
            f.Esporta(video, Qualita.Veloce);
            Assert.True(Aspetta(() => f.Banco.Esportazione is { Frazione: > 0.3 } , 200));
            Scatta(f, "t2-7-esporta.png", 0);
            Assert.True(Aspetta(() => f.Banco.Esportazione!.Stato != StatoEsportazione.InCorso, 500));
            Assert.True(File.Exists(video));
            f.Banco.Montaggio.Salva();
        });
    }

    [Fact]
    public Task FotoDelCopioneVero()
    {
        Assert.SkipUnless(CartellaTutorial is not null, "Foto del manuale: ESSENZA_CLIP_TUTORIAL");
        return Fai(f =>
        {
            if (!f.StoryboardAcceso) f.MostraStoryboard(true);
            var scene = P(f).Copione!.Scene;
            var s = scene[scene.Count / 3];
            f.Riproduttore!.Vai(s.Da + 60);
            f.Tempo.Scegli(s.Id);
            Scatta(f, "copione.png", 5);
        }, Path.Combine(CartellaTutorial!, "copione.eclip"));
    }
}
