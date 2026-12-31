using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Test;

/// <summary>Fase 1: linea del tempo, comandi, annulla e ripeti, file del progetto.</summary>
public class ComandiProve
{
    /// <summary>Materiali finti: m1…mN video con queste durate in secondi (0 = immagine), poi una musica.</summary>
    internal static Progetto Finto(double musica, params double[] secondi)
    {
        var materiali = secondi.Select((s, i) => new Materiale
        {
            Id = "", Tipo = s == 0 ? TipoMateriale.Immagine : TipoMateriale.Video, Percorso = $@"C:\finto\{i + 1}.mp4",
            Durata = s, Larghezza = 1920, Altezza = 1080, HaAudio = s > 0,
        }).Append(new Materiale { Id = "", Tipo = TipoMateriale.Audio, Percorso = @"C:\finto\musica.mp3", Durata = musica, HaAudio = true });
        return new ImportaMateriali([.. materiali]).Applica(new Progetto());
    }

    internal static Progetto Montato(double musica, int dissolvenza, params double[] secondi)
    {
        var p = Finto(musica, secondi).Fai(new ImpostaDissolvenza(dissolvenza));
        p = p.Fai([.. secondi.Select((_, i) => new AggiungiClip($"m{i + 1}"))]);
        return p.Fai(new AggiungiAudio($"m{secondi.Length + 1}"));
    }

    [Fact]
    public void LineaDelTempoConDissolvenze()
    {
        var l = new LineaTempo(Montato(60, 30, 5, 4, 3));
        Assert.Equal([(0, 150), (120, 240), (210, 300)], l.Tratti.Select(t => (t.Da, t.A)));
        Assert.Equal(300, l.Durata);
        Assert.Single(l.Visibili(119));
        Assert.Equal(2, l.Visibili(120).Count());
        Assert.Equal(2, l.Visibili(149).Count());
        Assert.Single(l.Visibili(150));
    }

    [Fact]
    public void MaiTreClipInsieme()
    {
        // Una dissolvenza più lunga delle clip si accorcia da sola.
        var l = new LineaTempo(Montato(60, 300, 5, 1, 5, 0.1, 5));
        for (var n = 0; n < l.Durata; n++) Assert.InRange(l.Visibili(n).Count(), 1, 2);
    }

    [Fact]
    public void SpostaTagliaDividiTogli()
    {
        var p = Montato(60, 30, 5, 4, 3);
        string[] Ordine(Progetto q) => [.. q.Video.Select(c => c.Materiale)];
        Assert.Equal(["m2", "m3", "m1"], Ordine(p.Fai(new SpostaClip(p.Video[0].Id, 2))));
        // Spostata la prima, le dissolvenze restano fra tutte.
        Assert.Equal([0, 30, 30], new LineaTempo(p.Fai(new SpostaClip(p.Video[0].Id, 2))).Tratti.Select(t => t.Dissolvenza));
        Assert.Equal(["m1", "m3"], Ordine(p.Fai(new TogliClip(p.Video[1].Id))));

        var tagliata = p.Fai(new TagliaClip(p.Video[0].Id, 30, 60));
        Assert.Equal((30, 60), (tagliata.Video[0].Inizio, tagliata.Video[0].Durata));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new TagliaClip(p.Video[0].Id, 30, 150)));
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new TagliaClip("v99", 0, 10)));

        var divisa = p.Fai(new DividiClip(p.Video[0].Id, 60));
        Assert.Equal([(0, 60, 0), (60, 90, 0)], divisa.Video.Take(2).Select(c => (c.Inizio, c.Durata, c.Inizio + c.Durata > 150 ? 1 : 0)));
        Assert.Equal(new LineaTempo(p).Durata, new LineaTempo(divisa).Durata);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new DividiClip(p.Video[0].Id, 130))); // dentro la dissolvenza
        Assert.Equal(divisa.Video.Count, divisa.Video.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void AnnullaERipetiTornanoUguali()
    {
        using var m = new Montaggio(Finto(60, 5, 4, 3));
        var storia = new List<string> { Stampa(m.Progetto) };
        Comando[] comandi =
        [
            new AggiungiClip("m1"), new AggiungiClip("m2"), new AggiungiClip("m3", 0), new ImpostaDissolvenza(20), new AudioClip(Muta: true),
            new AggiungiAudio("m4"), new AdattaAllaMusica(SeCorte: SeCorte.Ripeti), ImpostaFormato.DaNome("1:1"), new ImpostaNero(10, 20),
            new Gruppo("Due cose", [new Rinomina("Prova"), new InquadraClip(new Inquadratura { Zoom = 2 })]),
        ];
        foreach (var c in comandi) { m.Esegui(c, "Claude"); storia.Add(Stampa(m.Progetto)); }
        for (var i = comandi.Length - 1; i >= 0; i--)
        {
            Assert.Equal(comandi[i].Descrizione, m.Annulla());
            Assert.Equal(storia[i], Stampa(m.Progetto));
        }
        Assert.Null(m.Annulla());
        for (var i = 1; i < storia.Count; i++) { m.Ripeti(); Assert.Equal(storia[i], Stampa(m.Progetto)); }
        Assert.Null(m.Ripeti());

        m.Annulla();
        m.Esegui(new Rinomina("Altro"));
        Assert.Null(m.CosaRipeti);

        // Il contatore degli identificativi va solo avanti: non conta nel confronto.
        static string Stampa(Progetto p) => System.Text.Json.JsonSerializer.Serialize(p with { Contatore = 0 }, Motore.Json.Opzioni);
    }

    [Fact]
    public void UnComandoSbagliatoNonCambiaNulla()
    {
        using var m = new Montaggio(Finto(60, 5));
        m.Esegui(new AggiungiClip("m1"));
        var prima = m.Progetto;
        Assert.Throws<ErroreMontaggio>(() => m.Esegui(new Gruppo("Mezzo giusto", [new Rinomina("Nuovo"), new TogliClip("v99")])));
        Assert.Same(prima, m.Progetto);
        Assert.Equal("Aggiungi una clip", m.CosaAnnulla);
    }

    [Fact]
    public void GliIdentificativiNonSiRiusano()
    {
        using var m = new Montaggio(Finto(60, 5));
        var primo = m.Esegui(new AggiungiClip("m1")).Video[0].Id;
        m.Annulla();
        Assert.NotEqual(primo, m.Esegui(new AggiungiClip("m1")).Video[0].Id);
    }

    [Fact]
    public void RegoleDeiMateriali()
    {
        var p = Montato(60, 0, 5, 0);
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new AggiungiClip("m3")));      // una musica non è una clip video
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new AggiungiAudio("m2")));     // un'immagine non suona
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new TogliMateriale("m1")));    // è usato
        Assert.True(p.Fai(new ImpostaAndatura(p.Video[0].Id, 0.9)).Video[0].Muta); // rallentata, il suo audio si spegne
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaAndatura(p.Video[1].Id, 0.9))); // un'immagine non ha velocità
        Assert.Throws<ErroreMontaggio>(() => p.Fai(new ImpostaFormato(1921, 1080)));
        Assert.Equal(150, p.Video[1].Durata); // immagine: 5 secondi
        Assert.Equal(p.Materiali.Count, p.Fai(new ImportaMateriali(p.Materiali)).Materiali.Count); // niente doppioni
    }

    [Fact]
    public void SalvaERileggiUguale()
    {
        _ = Campioni.Cartella;
        var p = Montato(60, 30, 5, 4, 0).Fai(new ImpostaNero(5, 10), new InquadraClip(new Inquadratura { Modo = ModoInquadratura.Adatta }));
        var file = Campioni.File("salvato.eclip");
        FileProgetto.Scrivi(file, p);
        var r = FileProgetto.Leggi(file);
        Assert.Equal(p.Video, r.Video);
        Assert.Equal(p.Audio, r.Audio);
        Assert.Equal((p.DalNero, p.AlNero, p.Contatore), (r.DalNero, r.AlNero, r.Contatore));
        Assert.Contains("\"Adatta\"", File.ReadAllText(file)); // leggibile
        Assert.Equal(4, FileProgetto.Mancanti(r).Count);

        File.WriteAllText(file, "{ rotto");
        Assert.Throws<ErroreMontaggio>(() => FileProgetto.Leggi(file));
        File.WriteAllText(file, "{ \"Versione\": 99 }");
        Assert.Throws<ErroreMontaggio>(() => FileProgetto.Leggi(file));
    }

    [Fact]
    public void CartellaSpostataTuttaInsieme()
    {
        var qui = Directory.CreateDirectory(Campioni.File("lavoro")).FullName;
        File.Copy(Campioni.Nota("nota.wav", 12), Path.Combine(qui, "musica.wav"));
        FileProgetto.Scrivi(Path.Combine(qui, "x.eclip"), Campioni.Importa(new Progetto(), Path.Combine(qui, "musica.wav")));
        var la = Campioni.File("spostato");
        Directory.Move(qui, la);
        var p = FileProgetto.Leggi(Path.Combine(la, "x.eclip"));
        Assert.Empty(FileProgetto.Mancanti(p));
        Assert.Equal(Path.Combine(la, "musica.wav"), p.Materiali[0].Percorso);
    }

    [Fact]
    public async Task SalvataggioAutomaticoEMaiSopraAltri()
    {
        _ = Campioni.Cartella;
        using var m = new Montaggio(Finto(60, 5));
        m.Esegui(new AggiungiClip("m1"));
        Assert.True(m.DaSalvare);
        for (var i = 0; i < 50 && m.DaSalvare; i++) await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(m.DaSalvare);
        Assert.Single(FileProgetto.Leggi(m.Percorso).Video);

        var altro = Campioni.File("di-altri.eclip");
        File.WriteAllText(altro, "prezioso");
        Assert.Throws<ErroreMontaggio>(() => m.SalvaCome(altro));
        Assert.Equal("prezioso", File.ReadAllText(altro));
        m.SalvaCome(Campioni.File("mio.eclip"));
        using var riaperto = Montaggio.Apri(Campioni.File("mio.eclip"));
        Assert.Equal(m.Progetto.Video, riaperto.Progetto.Video);
        Assert.False(riaperto.DaSalvare);
    }

    [Fact]
    public void OrdineDeiFileComeInEsploraRisorse()
    {
        var c = Directory.CreateDirectory(Campioni.File("ordine")).FullName;
        foreach (var n in (string[])["clip 10.mp4", "clip 2.mp4", "Clip 1.mp4", "nota.txt", "musica.mp3"]) File.WriteAllText(Path.Combine(c, n), "");
        Assert.Equal(["Clip 1.mp4", "clip 2.mp4", "clip 10.mp4"], InfoMedia.Cartella(c, TipoMateriale.Video).Select(Path.GetFileName));
    }
}
