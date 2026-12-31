using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Test;

/// <summary>La regola «il video segue la musica» (docs/PIANO.md).</summary>
public class TempiProve
{
    private static Progetto Adatta(Progetto p, SeCorte s = SeCorte.Fermati) => p.Fai(new AdattaAllaMusica(SeCorte: s));
    private static int Durata(Progetto p) => new LineaTempo(p).DurataVideo;

    [Fact]
    public void ClipLungheSiAccorcianoInProporzioneTenendoIlCentro()
    {
        var p = Adatta(ComandiProve.Montato(30, 30, 10, 20, 30));
        Assert.Equal(900, Durata(p));
        Assert.Equal(960, p.Video.Sum(c => c.Durata)); // musica + due dissolvenze
        Assert.Equal([160, 320, 480], p.Video.Select(c => c.Durata));
        Assert.Equal([70, 140, 210], p.Video.Select(c => c.Inizio));
    }

    [Fact]
    public void LaMusicaRestaInteraEIlContoTornaSempre()
    {
        var caso = new Random(7);
        var riuscite = 0;
        for (var giro = 0; giro < 500; giro++)
        {
            var secondi = Enumerable.Range(0, caso.Next(1, 12)).Select(_ => caso.Next(5) == 0 ? 0 : Math.Round(1 + caso.NextDouble() * 20, 2)).ToArray();
            var p = ComandiProve.Montato(Math.Round(10 + caso.NextDouble() * 120, 2), caso.Next(0, 60), secondi);
            Progetto q;
            try { q = Adatta(p, SeCorte.Ripeti); }
            catch (ErroreMontaggio) { continue; } // troppe clip per la musica: giusto fermarsi
            riuscite++;
            Assert.Equal(q.Audio[0].Durata, Durata(q));
            Assert.Equal(p.Audio[0], q.Audio[0]);
            Assert.All(q.Video, c => Assert.True(c.Durata >= 1 && c.Inizio >= 0));
            Assert.Equal(q.Video.Count, q.Video.Select(c => c.Id).Distinct().Count());
        }
        Assert.True(riuscite > 350, $"solo {riuscite} riuscite");
    }

    [Fact]
    public void PrimaSiAdattanoLeImmagini()
    {
        var p = Adatta(ComandiProve.Montato(40, 0, 10, 0, 10, 0));
        Assert.Equal([300, 300, 300, 300], p.Video.Select(c => c.Durata));
        // Immagini al minimo di 2 secondi, poi si tagliano i video.
        p = Adatta(ComandiProve.Montato(14, 0, 10, 0, 10, 0));
        Assert.Equal([150, 60, 150, 60], p.Video.Select(c => c.Durata));
    }

    [Fact]
    public void ClipCorteSiFermaEPropone()
    {
        var p = ComandiProve.Montato(22, 0, 10, 10).Fai(new AudioClip(Muta: true));
        var e = Assert.Throws<ErroreClipCorte>(() => Adatta(p));
        Assert.Equal(60, e.Mancano);
        Assert.Contains("mancano 2 secondi", e.Message);
        Assert.Contains("rallentare", e.Message);

        var lenta = Adatta(p, SeCorte.Rallenta);
        Assert.Equal(660, Durata(lenta));
        Assert.All(lenta.Video, c => Assert.InRange(c.Velocita, 0.85, 0.95));

        var ripetuta = Adatta(p, SeCorte.Ripeti);
        Assert.Equal(3, ripetuta.Video.Count);
        Assert.Equal(660, Durata(ripetuta));

        var sfumata = Adatta(p, SeCorte.SfumaMusica);
        Assert.Equal((600, 90), (sfumata.Audio[0].Durata, sfumata.Audio[0].Uscita));
        Assert.Equal(p.Video, sfumata.Video);

        // Troppo da rallentare: non lo fa, e nemmeno lo propone.
        var corta = ComandiProve.Montato(60, 0, 10, 10).Fai(new AudioClip(Muta: true));
        Assert.DoesNotContain("rallentare", Assert.Throws<ErroreClipCorte>(() => Adatta(corta)).Message);
        Assert.Throws<ErroreMontaggio>(() => Adatta(corta, SeCorte.Rallenta));
    }

    [Fact]
    public void TroppeClipPerLaMusica()
    {
        var p = ComandiProve.Montato(10, 30, [.. Enumerable.Repeat(10.0, 20)]);
        Assert.Contains("troppe", Assert.Throws<ErroreMontaggio>(() => Adatta(p)).Message);
    }

    [Fact]
    public void DueMusicheBisognaScegliere()
    {
        var p = ComandiProve.Montato(30, 0, 40);
        p = p.Fai(new AggiungiAudio("m2", Da: 30, Durata: 300));
        Assert.Throws<ErroreMontaggio>(() => Adatta(p));
        Assert.Equal(900, Durata(p.Fai(new AdattaAllaMusica(p.Audio[0].Id))));
    }
}
