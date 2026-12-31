using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>La clip che emerge sopra le scene: dove si vede, quando, e che resta a tempo con la canzone.</summary>
public class TrasparenzaProve
{
    private static readonly SKColor Fondo = new(60, 90, 140), Figura = new(200, 60, 60);

    private static string Tinta(string nome, SKColor colore)
    {
        var file = Campioni.File(nome);
        if (File.Exists(file)) return file;
        using var b = new SKBitmap(640, 360);
        b.Erase(colore);
        Campioni.Salva(b, file);
        return file;
    }

    /// <summary>m1 scena, m2 altra scena, m3 chi canta (120 fotogrammi numerati), m4 la canzone, m5 nero, m6 rosso.</summary>
    private static Progetto Base() => Campioni.Importa(new Progetto { Larghezza = 640, Altezza = 360 },
            Tinta("trasp-a.png", Fondo), Tinta("trasp-b.png", new(140, 90, 60)), Campioni.Video("trasp-canta.mp4", 640, 360, 30, 120, Figura),
            Campioni.Nota("trasp-nota.wav", 10), Tinta("trasp-nero.png", SKColors.Black), Tinta("trasp-rosso.png", Figura))
        .Fai(new AggiungiClip("m1", null, 0, 100), new AggiungiClip("m2", null, 0, 100), new AggiungiAudio("m4", Durata: 200));

    /// <summary>Copre tutto il quadro e non sfuma: così si legge il numero del fotogramma.</summary>
    private static ClipTrasparente Piena(string? materiale, int da, int durata) => new()
    {
        Id = "", Materiale = materiale, Da = da, Durata = durata, Forma = FormaTrasparente.Rettangolo, X = 0.5, Y = 0.5, Larghezza = 1, Altezza = 1,
        Opacita = 1, Bordo = 0, Morbidezza = 0, TogliNero = false, Entrata = 0, Uscita = 0,
    };

    private static int Numero(Progetto p, int n) { using var b = Campioni.Disegna(p, n); return Campioni.LeggiNumero(b); }
    private static SKColor Punto(Progetto p, int n, int x, int y) { using var b = Campioni.Disegna(p, n); return b.GetPixel(x, y); }
    private static bool Uguale(SKColor a, SKColor b, int entro = 3) => Math.Abs(a.Red - b.Red) <= entro && Math.Abs(a.Green - b.Green) <= entro && Math.Abs(a.Blue - b.Blue) <= entro;

    [Fact]
    public void IlLabialeRestaATempoConLaCanzone()
    {
        var p = Base().Fai(new MettiTrasparenza(Piena("m3", 70, 60) with { Inizio = 12 }));
        foreach (var n in (int[])[70, 99, 100, 129]) Assert.Equal(12 + n - 70, Numero(p, n));

        // La scena sotto si accorcia, si scambia o entra con un passaggio: chi canta non se ne accorge.
        foreach (var q in new[]
                 {
                     p.Fai(new TagliaClip(p.Video[0].Id, 0, 85)), p.Fai(new SpostaClip(p.Video[1].Id, 0)),
                     p.Fai(new ImpostaTransizione(p.Video[1].Id, TipoTransizione.Sfocatura, 30)),
                 })
            foreach (var n in (int[])[70, 99, 100, 115, 129]) Assert.Equal(12 + n - 70, Numero(q, n));
    }

    [Fact]
    public void SpostareUnConfineNelloStoryboardNonMuoveIlLabiale()
    {
        var p = Base().Fai(new ProponiCopione());
        var s = p.Copione!.Scene[0].Id;
        p = p.Fai(new MettiRipresa(s, "m1"), new MettiRipresa(s, "m2"), new MettiTrasparenza(Piena("m3", 70, 60) with { Inizio = 12 }));
        var r = p.Copione!.Scene[0].Riprese[1].Id;
        var spostato = p.Fai(new ConfineRipresa(r, 80));
        Assert.NotEqual(Storyboard.Calcola(p).Video[1].Inizio + Storyboard.Calcola(p).Video[0].Durata, Storyboard.Calcola(spostato).Video[0].Durata);
        foreach (var q in new[] { p, spostato })
            foreach (var n in (int[])[70, 85, 100, 129])
            {
                Assert.Equal(12 + n - 70, Numero(Storyboard.Calcola(q, false), n));
                Assert.Equal(12 + n - 70, Numero(q.Fai(new MontaStoryboard(Sostituisci: true)), n));
            }
    }

    [Fact]
    public void FinisceConLaClipENonRestaFerma()
    {
        // Il file ha 120 fotogrammi: dal 100 ne restano venti, lo spazio è di sessanta.
        var p = Base().Fai(new MettiTrasparenza(Piena("m3", 10, 60) with { Inizio = 100 }));
        Assert.Equal(119, Numero(p, 29));
        Assert.True(Uguale(Fondo, Punto(p, 30, 5, 5)));
        Assert.Contains("finisce", Assert.Single(Trasparenze.Avvisi(p)));
        using (var m = new Montaggio(p)) Assert.Contains("attenzione: " + p.Trasparenze[0].Id, EssenzaClip.Motore.Racconto.Stato(m));

        // L'uscita sfumata finisce insieme alla clip, non insieme allo spazio.
        var t = p.Trasparenze[0] with { Entrata = 5, Uscita = 8 };
        var visto = Enumerable.Range(9, 23).Select(n => Trasparenze.Presenza(p, t, n)).ToList();
        Assert.Equal((0, 0), (visto[0], visto[^1]));
        Assert.True(visto[1] is > 0 and < 0.2 && visto[20] is > 0 and < 0.2 && visto.Max() == 1);
    }

    [Fact]
    public void IlSegnapostoSiVedeSoloNelloStoryboard()
    {
        var p = Base();
        p = p.Fai(new MettiTesti([new RigaTesto("Un verso", null, null)]), new ProponiCopione());
        p = p.Fai(new MettiRipresa(p.Copione!.Scene[0].Id, "m1"));
        var con = p.Fai(new MettiTrasparenza(new ClipTrasparente { Id = "", Da = 0, Durata = 150, X = 0.5, Y = 0.4, Entrata = 0 }));
        using (SKBitmap a = Campioni.Disegna(p, 50), b = Campioni.Disegna(con, 50)) Assert.Equal(99, Campioni.Somiglianza(a, b));
        using (SKBitmap a = Campioni.Disegna(Storyboard.Calcola(p, false), 50), b = Campioni.Disegna(Storyboard.Calcola(con, false), 50))
        {
            Assert.True(b.GetPixel(320, 120).Red > a.GetPixel(320, 120).Red + 40);
            Assert.Equal(a.GetPixel(20, 20), b.GetPixel(20, 20)); // fuori dalla forma non cambia niente
        }
        Assert.Contains("segnaposto", Assert.Single(Trasparenze.Avvisi(con)));

        // Arriva la clip: prende il posto del segnaposto e si vede anche nel montaggio.
        var pieno = con.Fai(new ModificaTrasparenza(con.Trasparenze[0] with { Materiale = "m6" }));
        Assert.True(Punto(pieno, 50, 320, 120).Red > Fondo.Red + 40);
        Assert.Empty(Trasparenze.Avvisi(pieno));
    }

    [Theory, InlineData(FormaTrasparente.Ellisse), InlineData(FormaTrasparente.Rettangolo)]
    public void SfumaVersoIBordi(FormaTrasparente forma)
    {
        var p = Base().Fai(new MettiTrasparenza(Piena("m6", 0, 90) with { Forma = forma, Larghezza = 0.5, Altezza = 0.8, Bordo = 1, Opacita = 0.8 }));
        using var b = Campioni.Disegna(p, 10);
        // Dal centro (320) al bordo (480) il rosso cala sempre, senza gradini, e fuori non resta niente.
        var riga = Enumerable.Range(320, 200).Select(x => (int)b.GetPixel(x, 180).Red).ToList();
        Assert.All(riga.Zip(riga.Skip(1)), c => Assert.True(c.Second <= c.First + 1 && c.First - c.Second <= 5, $"{c}"));
        Assert.True(riga[0] > 165 && Math.Abs(riga[80] - (60 + 112 / 2)) < 12, $"{riga[0]} {riga[80]}");
        Assert.True(Uguale(Fondo, b.GetPixel(483, 180), 1) && Uguale(Fondo, b.GetPixel(320, 330), 1));
    }

    [Fact]
    public void IlNeroSparisceELaFiguraResta()
    {
        var scena = Base();
        Assert.True(Uguale(Fondo, Punto(scena.Fai(new MettiTrasparenza(Piena("m5", 0, 90) with { TogliNero = true, Opacita = 0.7 })), 10, 320, 180), 1));
        Assert.True(Punto(scena.Fai(new MettiTrasparenza(Piena("m5", 0, 90) with { Opacita = 0.7 })), 10, 320, 180).Blue < 60);
        Assert.True(Punto(scena.Fai(new MettiTrasparenza(Piena("m6", 0, 90) with { TogliNero = true, Opacita = 0.7 })), 10, 320, 180).Red > 130);
    }

    [Fact]
    public void StaSottoAlleScritteESopraLeScene()
    {
        var p = Base().Fai(new MettiTrasparenza(Piena("m5", 0, 90)), new AggiungiGrafica(new ClipGrafica { Id = "", Materiale = "m6", Posizione = Angolo.Centro, Altezza = 0.3, Ombra = false }));
        Assert.True(Uguale(Figura, Punto(p, 10, 320, 180)) && Uguale(SKColors.Black, Punto(p, 10, 20, 180)));
    }

    [Fact]
    public void IComandiControllanoESiAnnullano()
    {
        using var m = new Montaggio(Base());
        var prima = m.Progetto;
        m.Esegui(new MettiTrasparenza(Piena("m3", 50, 60)));
        var id = Assert.Single(m.Progetto.Trasparenze).Id;
        Assert.StartsWith("f", id);
        m.Esegui(new MettiTrasparenza(Piena(null, 10, 40))); // una finisce dove l'altra comincia: va bene
        Assert.Equal([10, 50], m.Progetto.Trasparenze.Select(t => t.Da));
        var due = m.Progetto;

        void No(Comando c) => Assert.Throws<ErroreMontaggio>(() => m.Esegui(c));
        No(new MettiTrasparenza(Piena("m3", 109, 5)));
        No(new MettiTrasparenza(Piena("m4", 150, 5)));
        No(new MettiTrasparenza(Piena("m3", 150, 5) with { Inizio = 120 }));
        No(new MettiTrasparenza(Piena(null, 150, 5) with { Opacita = 1.1 }));
        No(new MettiTrasparenza(Piena(null, 150, 5) with { X = double.NaN }));
        No(new ModificaTrasparenza(m.Progetto.Trasparenze[0] with { Durata = 41 }));
        No(new TogliTrasparenza("f999"));
        No(new TogliMateriale("m3"));
        Assert.Same(due, m.Progetto);

        m.Esegui(new TogliTrasparenza(id));
        m.Esegui(new TogliMateriale("m3"));
        for (var i = 0; i < 4; i++) m.Annulla();
        Assert.Equal(prima with { Contatore = m.Progetto.Contatore }, m.Progetto); // i numeri usati non tornano indietro
    }

    [Fact]
    public void SiSalvaESiRiapreAncheUnProgettoVecchio()
    {
        var p = Base().Fai(new MettiTrasparenza(new ClipTrasparente { Id = "", Materiale = "m3", Da = 5, Durata = 50, Forma = FormaTrasparente.Rettangolo, Inquadratura = new() { Zoom = 1.5, CentroX = 0.3 } }));
        var file = Campioni.File("trasparenza.eclip");
        FileProgetto.Scrivi(file, p with { Segnaposti = true });
        var letto = FileProgetto.Leggi(file);
        Assert.Equal(p.Trasparenze, letto.Trasparenze);
        Assert.False(letto.Segnaposti);

        var nodo = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        nodo.Remove("Trasparenze");
        nodo["Versione"] = 8;
        var vecchio = Campioni.File("trasparenza-8.eclip");
        File.WriteAllText(vecchio, nodo.ToJsonString());
        Assert.Empty(FileProgetto.Leggi(vecchio).Trasparenze);
        Assert.Equal(p.Video, FileProgetto.Leggi(vecchio).Video);
    }

    [Fact]
    public void InVerticaleUnCerchioRestaUnCerchio()
    {
        var p = (Base() with { Larghezza = 1920, Altezza = 1080 }).Fai(new MettiTrasparenza(new ClipTrasparente { Id = "", Durata = 50, Larghezza = 0.28125, Altezza = 0.5 }),
            ImpostaFormato.DaNome("9:16"));
        var t = p.Trasparenze[0];
        Assert.Equal(t.Larghezza * 1080, t.Altezza * 1920, 3);
        Assert.InRange(t.Larghezza, 0.5, 1);
    }

    [Fact]
    public async Task LAnteprimaELEsportazioneSonoUguali()
    {
        var p = Base();
        p = p.Fai(new ImpostaTransizione(p.Video[1].Id, TipoTransizione.Sfocatura, 30), new MettiTrasparenza(new ClipTrasparente { Id = "", Materiale = "m3", Da = 60, Durata = 90 }));
        await Campioni.Copie.Video(p.Materiale("m3"), 30, TestContext.Current.CancellationToken);
        var file = await Esportatore.Esporta(p, Campioni.File("trasp-esportato.mp4"), Campioni.Copie, stop: TestContext.Current.CancellationToken);
        using var lettore = new LettoreVideo(file);
        foreach (var n in (int[])[62, 90, 110, 125, 148])
        {
            using var esportato = Campioni.Copia(lettore.Leggi(n / 30.0));
            using var anteprima = Campioni.Disegna(p, n, copie: Campioni.Copie);
            Assert.True(Campioni.Somiglianza(esportato, anteprima) > 33, $"{n}: {Campioni.Somiglianza(esportato, anteprima):0.0}");
        }
    }

    [Fact]
    public void TirandoIBordiLaClipRestaATempo()
    {
        // La canzone dura 200, la clip 120 fotogrammi. Due vicine: 60-120 e 150-180.
        var p = Base().Fai(new MettiTrasparenza(Piena("m3", 60, 60) with { Inizio = 20 }), new MettiTrasparenza(Piena(null, 150, 30)));
        var (id, altra) = (p.Trasparenze[0].Id, p.Trasparenze[1].Id);
        ClipTrasparente Dopo(ModificaTrasparenza c) => c.Applica(p).Trasparenze.Find(t => t.Id == c.Clip.Id)!;

        // A sinistra si scopre il file: lo stesso fotogramma della canzone mostra sempre la stessa immagine.
        var prima = Dopo(RitoccoTrasparenza.Sinistra(p, id, -10));
        Assert.Equal((50, 70, 10), (prima.Da, prima.Durata, prima.Inizio));
        Assert.Equal(Numero(p, 80), Numero(p.Fai(new ModificaTrasparenza(prima)), 80));
        Assert.Equal((40, 0), (Dopo(RitoccoTrasparenza.Sinistra(p, id, -500)) is var s ? (s.Da, s.Inizio) : default)); // prima del suo inizio il file non ha niente
        Assert.Equal(114, Dopo(RitoccoTrasparenza.Sinistra(p, id, 500)).Da);

        // A destra si ferma contro la vicina; il file basterebbe fino a 160.
        Assert.Equal(90, Dopo(RitoccoTrasparenza.Destra(p, id, 500)).Durata);
        Assert.Equal(6, Dopo(RitoccoTrasparenza.Destra(p, id, -500)).Durata);
        var sola = p.Fai(new TogliTrasparenza(altra));
        Assert.Equal(100, RitoccoTrasparenza.Destra(sola, id, 500).Clip.Durata);

        // Spostata, porta con sé la sua immagine e non passa sopra la vicina.
        Assert.Equal((90, 20), Dopo(RitoccoTrasparenza.Sposta(p, id, 500)) is var x ? (x.Da, x.Inizio) : default);
        Assert.Equal(0, Dopo(RitoccoTrasparenza.Sposta(p, id, -500)).Da);
        Assert.Equal(120, Dopo(RitoccoTrasparenza.Sposta(p, altra, -500)).Da);
        Assert.Equal(194, Dopo(RitoccoTrasparenza.Sposta(p, altra, 500)).Da);
    }

    [Fact]
    public void NuovaRiempitaEProporzioni()
    {
        var p = Base().Fai(new NuovaTrasparenza(20, 50));
        var t = Assert.Single(p.Trasparenze);
        Assert.Equal((20, 50, null), (t.Da, t.Durata, t.Materiale));
        Assert.False(t.TogliNero);
        // Dove c'è già, comincia appena c'è posto; se non ce n'è lo dice.
        Assert.Equal((70, 30), p.Fai(new NuovaTrasparenza(40, 60)).Trasparenze[1] is var n ? (n.Da, n.Durata) : default);
        Assert.Throws<ErroreMontaggio>(() => new NuovaTrasparenza(30, 40).Applica(p));

        // La clip prende il posto del segnaposto: tutto il resto non cambia.
        var regolata = t with { X = 0.3, Opacita = 0.8, Inquadratura = new() { Zoom = 1.5 } };
        var piena = p.Fai(new ModificaTrasparenza(regolata), new RiempiTrasparenza(t.Id, "m3")).Trasparenze[0];
        Assert.Equal(regolata with { Materiale = "m3" }, piena);
        Assert.Throws<ErroreMontaggio>(() => new RiempiTrasparenza(t.Id, "m4").Applica(p));

        foreach (var r in (double[])[0.7, 1, 1.5]) Assert.Equal(r, RitoccoTrasparenza.Rapporto(p, RitoccoTrasparenza.ConRapporto(p, piena, r)), 3);
        var enorme = RitoccoTrasparenza.Ingrandisci(piena, 50, 50);
        Assert.Equal(2, Math.Max(enorme.Larghezza, enorme.Altezza), 6);
        Assert.Equal(RitoccoTrasparenza.Rapporto(p, piena), RitoccoTrasparenza.Rapporto(p, enorme), 3);
        Assert.Equal(0.5, RitoccoTrasparenza.Muovi(piena, 0.195, 0, 0.014).GuidaX);
    }
}
