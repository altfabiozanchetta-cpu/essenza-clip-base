using System.Text.Json;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using SkiaSharp;

namespace EssenzaClip.Test;

/// <summary>Fase 4: scritte, stili, righe a tempo e movimento di camera.</summary>
public class TestiProve
{
    private static Progetto Base(int l = 640, int a = 360, int fotogrammi = 300, SKColor? fondo = null) =>
        Campioni.Importa(new Progetto { Larghezza = l, Altezza = a }, Campioni.Video($"testi-{l}x{a}-{fotogrammi}-{fondo}.mp4", l, a, 30, fotogrammi, fondo ?? new SKColor(70, 110, 90))).Fai(new AggiungiClip("m1"));

    private static Aspetto Fermo(Aspetto? a = null) => (a ?? new Aspetto()) with { Comparsa = Comparsa.Niente };

    private static double Diversi(SKBitmap a, SKBitmap b) => Campioni.Somiglianza(a, b);

    [Fact]
    public void ACapoUgualeInPiccoloEInGrande()
    {
        const string frase = "Quando la sera scende piano sul lago, le luci delle case si accendono una per una";
        var p = Base(1920, 1080, 30).Fai(new AggiungiTesto(frase, Aspetto: Fermo(new Aspetto { Larghezza = 0.5 }), Durata: 30));
        var c = TestoComposto.Componi(p.Testi[0].Testo, p.Testi[0].Aspetto, p.Larghezza, p.Altezza);
        Assert.InRange(c.Righe.Count, 2, 6);
        Assert.Equal(frase, string.Join(' ', c.Righe.Select(r => frase.Substring(r.Primo, r.Lunghezza))));
        // Righe di lunghezza simile: niente parola sola in fondo.
        Assert.True(c.Righe.Min(r => r.Larga) > c.Righe.Max(r => r.Larga) * 0.5);
        Assert.All(c.Righe, r => Assert.True(r.Larga <= 0.5f * 1920 + 1));

        using var grande = Campioni.Disegna(p, 5);
        using var piccola = Campioni.Disegna(p, 5, 960);
        using var ridotta = grande.Resize(new SKSizeI(960, 540), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        Assert.InRange(Diversi(piccola, ridotta), 27, 99);
    }

    [Fact]
    public void OgniLetteraHaUnPostoAncheInCinese()
    {
        foreach (var testo in new[] { "Affinità fiorita", "夜雨寄北，君问归期未有期", "Ciao 你好 — fine", "さくら", "Á 👍 fine", "Riga uno\n\nRiga tre" })
            foreach (var nome in new[] { "Georgia", "Segoe UI", "Bahnschrift", "Gabriola" })
            {
                var c = TestoComposto.Componi(testo, new Aspetto { Carattere = nome, Spaziatura = 0.05 }, 1920, 1080);
                Assert.All(c.Righe, r =>
                {
                    Assert.Equal(r.Lunghezza + 1, r.Punti.Length);
                    Assert.DoesNotContain(r.Punti, float.IsNaN);
                    Assert.True(r.Punti.Zip(r.Punti.Skip(1)).All(x => x.Second >= x.First - 0.01f), testo + " " + nome);
                    Assert.DoesNotContain(r.Pezzi, z => z.Segni.Contains((ushort)0)); // 0 = il quadratino della lettera che manca
                });
                // Cliccando dove sta il cursore si torna alla stessa lettera.
                foreach (var i in System.Globalization.StringInfo.ParseCombiningCharacters(testo))
                {
                    var (x, alto, basso) = c.Cursore(i);
                    Assert.Equal(x, c.Cursore(c.Lettera(x, (alto + basso) / 2)).X, 0.5f);
                }
            }
    }

    [Fact]
    public void IlCineseVaACapoSenzaSpazi()
    {
        var c = TestoComposto.Componi("君问归期未有期，巴山夜雨涨秋池。何当共剪西窗烛，却话巴山夜雨时。", new Aspetto { Larghezza = 0.4 }, 1920, 1080);
        Assert.True(c.Righe.Count > 1);
        Assert.All(c.Righe, r => Assert.DoesNotContain(c.Testo[r.Primo], "，。"));
    }

    [Fact]
    public void ComparsaEScomparsa()
    {
        static ClipTesto T(Comparsa c, int durata = 90) => new() { Id = "t1", Testo = "Dodici lettere\nseconda riga", Durata = durata, Stile = "Titolo", Aspetto = new Aspetto { Comparsa = c, Entrata = 15, Uscita = 15 } };
        double V(ClipTesto t, int n) => DisegnoTesti.Adesso(t, 1000, n, 2)?.Opacita ?? -1;

        Assert.Null(DisegnoTesti.Adesso(T(Comparsa.Niente), 1000, 90, 2));
        Assert.Equal(1, V(T(Comparsa.Niente), 0));
        foreach (var c in new[] { Comparsa.Dissolvenza, Comparsa.Salita })
        {
            Assert.InRange(V(T(c), 0), 0.0001, 0.1);
            Assert.True(V(T(c), 7) > V(T(c), 3));
            Assert.Equal(1, V(T(c), 45));
            Assert.InRange(V(T(c), 89), 0.0001, 0.1);
        }
        var salita = DisegnoTesti.Adesso(T(Comparsa.Salita), 1000, 0, 2)!.Value;
        Assert.True(salita.Scende > 0.2);
        var righe = DisegnoTesti.Adesso(T(Comparsa.RigaPerRiga), 1000, 8, 2)!.Value.Righe!;
        Assert.True(righe[0] > righe[1]);
        var lettere = Enumerable.Range(0, 40).Select(n => DisegnoTesti.Adesso(T(Comparsa.Macchina), 1000, n, 2)!.Value.Lettere).ToList();
        Assert.Equal(lettere.Order(), lettere);
        Assert.Equal(1, lettere[0]);
        // Un testo brevissimo arriva comunque a vedersi tutto.
        Assert.Contains(Enumerable.Range(0, 12), n => DisegnoTesti.Adesso(T(Comparsa.Dissolvenza, 12), 1000, n, 2) is { Intero: true, Opacita: 1 });
        // Finisce col video, se il video è più corto: sfuma lì.
        Assert.InRange(DisegnoTesti.Adesso(T(Comparsa.Dissolvenza), 60, 59, 2)!.Value.Opacita, 0.0001, 0.1);
    }

    [Fact]
    public void LoStileCambiaTuttiITestiMaNonIRitocchi()
    {
        var p = Base().Fai(new AggiungiTesto("uno", Stile: "canzone"), new AggiungiTesto("due", Stile: "Canzone"), new AggiungiTesto("tre", Stile: "Titolo"));
        Assert.All(p.Testi.Take(2), t => Assert.Equal("Canzone", t.Stile));
        p = p.Fai(new ModificaTesto(p.Testi[1].Id, Aspetto: p.Testi[1].Aspetto with { Colore = "#FF0000" }));
        var stile = StiliTesto.Trova(p, "Canzone").Aspetto;
        p = p.Fai(new ImpostaStile("Canzone", stile with { Colore = "#00FF00", Grandezza = 0.09 }));
        Assert.Equal(("#00FF00", 0.09), (p.Testi[0].Aspetto.Colore, p.Testi[0].Aspetto.Grandezza));
        Assert.Equal(("#FF0000", 0.09), (p.Testi[1].Aspetto.Colore, p.Testi[1].Aspetto.Grandezza));
        Assert.NotEqual(0.09, p.Testi[2].Aspetto.Grandezza);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new AggiungiTesto("x", Stile: "inventato")));

        // Salvato nel file, si ritrova uguale.
        var file = Campioni.File("stili prova.eclip");
        FileProgetto.Scrivi(file, p);
        var q = FileProgetto.Leggi(file);
        Assert.Equal(p.Testi, q.Testi);
        Assert.Equal(p.Stili, q.Stili);
    }

    [Fact]
    public void UnProgettoDellaFase3SiApreAncora()
    {
        var file = Campioni.File("vecchio.eclip");
        File.WriteAllText(file, """{ "Versione": 1, "Nome": "Vecchio", "Video": [ { "Id": "v1", "Materiale": "m1", "Durata": 10 } ], "Materiali": [ { "Id": "m1", "Tipo": "Immagine", "Percorso": "x.png" } ] }""");
        var p = FileProgetto.Leggi(file);
        Assert.Empty(p.Testi);
        Assert.Equal(TipoMovimento.Fermo, p.Video[0].Movimento.Tipo);
    }

    [Fact]
    public void RigheSempliciLrcESrt()
    {
        var semplici = RigheTesto.Leggi("[Verse 1]\r\nPrima riga\r\n\r\n  Seconda riga \r\n[Chorus]\nTerza");
        Assert.Equal(["Prima riga", "Seconda riga", "Terza"], semplici.Select(r => r.Testo));
        Assert.Equal(["a\nb", "c"], RigheTesto.Leggi("a\nb\n\nc", aStrofe: true).Select(r => r.Testo));

        var lrc = RigheTesto.Leggi("[ti:Titolo]\n[00:10.50]Uno\n[00:12.00]Due\n[00:14.00]\n[00:30.00]Tre");
        Assert.Equal([new RigaTesto("Uno", 10.5, 12), new RigaTesto("Due", 12, 14), new RigaTesto("Tre", 30, 34)], lrc);
        Assert.Equal(2, RigheTesto.Leggi("[00:01.00][00:05.00]Ritornello").Count);

        var srt = RigheTesto.Leggi("1\n00:00:01,500 --> 00:00:03,000\n<i>Ciao</i>\nmondo\n\n2\n00:01:00,000 --> 00:01:02,000\nFine\n");
        Assert.Equal([new RigaTesto("Ciao\nmondo", 1.5, 3), new RigaTesto("Fine", 60, 62)], srt);
    }

    [Fact]
    public void TanteRigheInFila()
    {
        var p = Base().Fai(new MettiTesti(RigheTesto.Leggi("breve\nuna riga molto più lunga delle altre\nfine")));
        Assert.Equal([0, 300], new[] { p.Testi[0].Da, p.Testi[^1].A });
        Assert.All(p.Testi.Zip(p.Testi.Skip(1)), x => Assert.Equal(x.First.A, x.Second.Da));
        Assert.True(p.Testi[1].Durata > p.Testi[0].Durata);

        // I tempi del file partono da dove comincia la canzone, anche se se ne usa un pezzo.
        var nota = Campioni.Importa(p, Campioni.Nota("nota-testi.wav", 12));
        nota = nota.Fai(new AggiungiAudio(nota.Materiali[^1].Id, Da: 60, Inizio: 30, Durata: 200));
        var quando = MettiTesti.InizioCanzone(nota);
        Assert.Equal(30, quando);
        var q = nota.Fai(new TogliTesti([.. p.Testi.Select(t => t.Id)]), new MettiTesti(RigheTesto.Leggi("[00:02.00]Uno\n[00:04.00]Due"), quando));
        Assert.Equal([(90, 60), (150, 120)], q.Testi.Select(t => (t.Da, t.Durata)));

        q = q.Fai(new MettiTraduzione(["One", "Two"]));
        Assert.Equal((90, 60, "Traduzione"), (q.Testi[2].Da, q.Testi[2].Durata, q.Testi[2].Stile));
        Assert.Contains("stesso numero", Assert.Throws<ErroreMontaggio>(() => q.Fai(new MettiTraduzione(["One"]))).Message);
        Assert.Equal([0, 60], q.Fai(TempiTesti.Sposta(q, [q.Testi[0].Id, q.Testi[1].Id], -500)).Testi.Take(2).Select(t => t.Da));
    }

    [Fact]
    public void SullImmagineSiAttaccaAlCentroEAiMargini()
    {
        var p = Base(1920, 1080, 30).Fai(new AggiungiTesto("Titolo", Aspetto: new Aspetto { X = 0.4, Y = 0.3 }));
        var t = p.Testi[0];
        var (a, gx, gy) = RitoccoTesto.Muovi(p, t, 0.098, 0.05);
        Assert.Equal((0.5, 0.5), (Math.Round(a.X, 4), gx));
        Assert.Null(gy);
        var r = RitoccoTesto.Riquadro(p, t);
        (a, gx, _) = RitoccoTesto.Muovi(p, t, 0.05 * 1080 / 1920 - r.Left + 0.002, 0);
        Assert.Equal(0.05 * 1080 / 1920, gx!.Value, 4);
        Assert.Equal(0.05 * 1080 / 1920, RitoccoTesto.Riquadro(p, t with { Aspetto = a }).Left, 3);
        // Cambiare allineamento non sposta niente.
        var d = RitoccoTesto.Riquadro(p, t with { Aspetto = RitoccoTesto.Allineato(p, t, Allinea.Destra) });
        Assert.Equal(r.Left, d.Left, 3);
        Assert.Equal(0.3, RitoccoTesto.Allarga(t.Aspetto with { X = 0.5 }, 0.65).Larghezza, 3);
    }

    [Fact]
    public void AvvisaSeNonSiFaInTempoALeggere()
    {
        var p = Base().Fai(new AggiungiTesto("Una frase abbastanza lunga da non poter essere letta in mezzo secondo", Durata: 15),
            new AggiungiTesto("Va bene", Durata: 90), new AggiungiTesto("Fuori", Da: 400));
        Assert.Contains("per leggerlo", Assert.Single(ControlloTesti.Avvisi(p, p.Testi[0])));
        Assert.Empty(ControlloTesti.Avvisi(p, p.Testi[1]));
        Assert.Contains("dopo la fine", Assert.Single(ControlloTesti.Avvisi(p, p.Testi[2])));
    }

    [Fact]
    public void GliErroriNonCambianoNiente()
    {
        var p = Base().Fai(new AggiungiTesto("x"));
        var id = p.Testi[0].Id;
        Comando[] sbagliati =
        [
            new AggiungiTesto("  "), new AggiungiTesto("x", Da: -1), new ModificaTesto("t99", "y"), new TogliTesti([id, "t99"]),
            new ModificaTesto(id, Aspetto: new Aspetto { Colore = "rosso" }), new ModificaTesto(id, Aspetto: new Aspetto { Grandezza = double.NaN }),
            new ImpostaStile(" ", new Aspetto()), new MettiTesti([]), new MuoviClip(new Movimento { Tipo = TipoMovimento.Libero }),
            new MuoviClip(new Movimento { Tipo = TipoMovimento.Avvicina, Quanto = 5 }),
        ];
        Assert.All(sbagliati, c => Assert.Throws<ErroreMontaggio>(() => c.Applica(p)));
    }

    [Fact]
    public void LaCameraSiMuoveSenzaScatti()
    {
        var p = Base().Fai(new MuoviClip(new Movimento { Tipo = TipoMovimento.Avvicina, Quanto = 0.2 }));
        var c = p.Video[0];
        double Largo(int n) => Compositore.Posa(p, c, 640, 360, c.Movimento.Punto(c.Inquadratura, n / 299.0)).Larghezza;
        Assert.Equal(640, Largo(0), 3);
        Assert.Equal(768, Largo(299), 3);
        Assert.All(Enumerable.Range(1, 299), n => Assert.InRange(Largo(n) - Largo(n - 1), 0, 1));
        // Nessun bordo vuoto in nessun momento, in nessuna direzione.
        foreach (var tipo in Enum.GetValues<TipoMovimento>().Where(x => x != TipoMovimento.Libero))
            foreach (var n in new[] { 0.0, 0.3, 0.7, 1 })
            {
                var m = new Movimento { Tipo = tipo, Quanto = 0.3 };
                var r = Compositore.Posa(p, c, 640, 360, m.Punto(c.Inquadratura, n));
                Assert.True(r.X <= 0.001 && r.Y <= 0.001 && r.X + r.Larghezza >= 639.999 && r.Y + r.Altezza >= 359.999, tipo.ToString());
            }
        // Divisa in due, la camera continua da dov'era.
        var q = p.Fai(new DividiClip(c.Id, 120));
        var prima = q.Video[0].Movimento.Punto(q.Video[0].Inquadratura, 1);
        Assert.Equal(prima.Zoom, q.Video[1].Movimento.Punto(q.Video[1].Inquadratura, 0).Zoom, 6);
        Assert.Equal(1.2, q.Video[1].Movimento.Punto(q.Video[1].Inquadratura, 1).Zoom, 6);

        var tre = p.Fai(new AggiungiClip("m1"), new AggiungiClip("m1"), new MuoviClip(new Movimento { Tipo = TipoMovimento.Avvicina }, Alterna: true));
        Assert.Equal([TipoMovimento.Avvicina, TipoMovimento.Allontana, TipoMovimento.Avvicina], tre.Video.Select(v => v.Movimento.Tipo));
    }

    [Fact]
    public void SiVedeEFinisceDavveroNelVideo()
    {
        var p = Base().Fai(new AggiungiTesto("CIAO", Da: 30, Durata: 60, Aspetto: Fermo(new Aspetto { Y = 0.2, Colore = "#FF0000", Sostegno = Sostegno.Niente, Grandezza = 0.2 })));
        static int Rossi(SKBitmap b) => b.Pixels.Count(x => x is { Red: > 200, Green: < 60, Blue: < 60 });
        foreach (var (n, si) in new[] { (29, false), (30, true), (89, true), (90, false) })
        {
            using var b = Campioni.Disegna(p, n);
            Assert.Equal(si, Rossi(b) > 300);
            Assert.Equal(n, Campioni.LeggiNumero(b));
        }
    }

    [Fact]
    public void FotoDeiTesti()
    {
        // Da guardare: gli stili pronti su un fondo chiaro e su uno scuro.
        var foglio = new SKBitmap(1920, 1620);
        using var tela = new SKCanvas(foglio);
        (string Stile, string Testo)[] prove = [("Titolo", "Luce e acqua"), ("Frase", "Quando la sera scende sul lago, le luci si accendono una per una"), ("Canzone", "Io sono amore, nemico di ogni cosa"),
            ("Sottotitoli", "君问归期未有期，巴山夜雨涨秋池。\nMi chiedi quando torno"), ("Nome", "Anna Bianchi"), ("Traduzione", "I am love, enemy of everything")];
        for (var i = 0; i < prove.Length; i++)
        {
            var p = Base(1280, 720, 30, i % 2 == 0 ? new SKColor(235, 232, 225) : new SKColor(40, 50, 70)).Fai(new AggiungiTesto(prove[i].Testo, Stile: prove[i].Stile, Durata: 30));
            if (i == 2) p = p.Fai(new AggiungiTesto("I am love, enemy of everything", Stile: "Traduzione", Durata: 30));
            if (i == 5) p = p.Fai(new AggiungiTesto("Contorno à è ì", Aspetto: Fermo(new Aspetto { Carattere = "Gabriola", Grandezza = 0.16, Y = 0.2, Sostegno = Sostegno.Contorno })));
            p = p with { Testi = [.. p.Testi.Select(t => t with { Aspetto = Fermo(t.Aspetto) })] };
            using var b = Campioni.Disegna(p, 15, 960);
            tela.DrawBitmap(b, i % 2 * 960, i / 2 * 540);
        }
        Campioni.Salva(foglio, Campioni.Foto("fase4-testi.png"));
        foglio.Dispose();
    }
}
