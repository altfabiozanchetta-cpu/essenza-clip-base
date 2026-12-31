using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore.Claude;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Test;

/// <summary>Fase 5: il pannello di Claude, con un finto Claude che lavora sullo stesso banco.</summary>
public partial class FinestraProve
{
    [Fact]
    public Task UtenteChiedeEClaudeCambiaIlMontaggio() => Fai(f =>
    {
        var richieste = new List<RichiestaClaude>();
        f.Pannello.Rispondi = (r, pezzo, _) =>
        {
            richieste.Add(r);
            Dispatcher.UIThread.Post(() => f.Pannello.Attivita("guarda il progetto"));
            pezzo("Ci penso.");
            f.Banco.Montaggio.Esegui(new TogliClip("v6"), "Claude");
            f.Banco.Montaggio.Esegui(new Rinomina("Più corto"), "Claude");
            return Task.FromResult(new RispostaClaude("Ho tolto la clip verde.\nOra il video è più corto.", "s1", false));
        };
        Assert.False(f.Pannello.IsVisible);
        Premi(f, PhysicalKey.K, RawInputModifiers.Control);
        Assert.True(f.Pannello.IsVisible && !f.Proprieta.IsVisible);
        Assert.True(Aspetta(() => f.Pannello.Domanda.IsFocused));
        f.Tempo.Scegli("v6");

        f.KeyTextInput("togli questa clip s"); // la «s» nella casella non divide la clip
        Premi(f, PhysicalKey.Enter);
        Assert.True(Aspetta(() => !f.Pannello.InCorso && richieste.Count == 1));
        Assert.Equal("v5 v7", Ordine(f));
        Assert.Equal("togli questa clip s", richieste[0].Istruzione);
        Assert.Contains("Ha scelto: v6", richieste[0].Finestra);
        Assert.Contains("finestra-rosso.mp4", richieste[0].Finestra); // quello che si vede sotto la riga d'ambra
        Assert.Null(richieste[0].Sessione);
        Assert.Contains("Ho tolto la clip verde.\nOra il video è più corto.", f.Pannello.Scritti);
        Assert.Equal("", f.Pannello.Domanda.Text ?? "");
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.Pannello.SiAnnulla);
        Fotografa(f, "fase5-pannello.png");

        // Tutto indietro in un colpo, poi una seconda richiesta continua la stessa conversazione.
        f.Pannello.GetType().GetMethod("AnnullaTutto", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(f.Pannello, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("v5 v6 v7", "Prova della finestra"), (Ordine(f), P(f).Nome));
        Assert.False(f.Pannello.SiAnnulla);
        _ = f.Pannello.Invia("ancora");
        Assert.True(Aspetta(() => richieste.Count == 2 && !f.Pannello.InCorso));
        Assert.Equal("s1", richieste[1].Sessione);

        Premi(f, PhysicalKey.K, RawInputModifiers.Control);
        Assert.True(f.Proprieta.IsVisible && !f.Pannello.IsVisible);
    }, TreClip("pannello"));

    [Fact]
    public Task ClaudeSiFermaESeSbagliaLoDice() => Fai(f =>
    {
        f.MostraPannello(true);
        f.Pannello.Rispondi = async (_, pezzo, stop) => { pezzo("Comincio"); await Task.Delay(Timeout.Infinite, stop); return null!; };
        _ = f.Pannello.Invia("lavora");
        Assert.True(Aspetta(() => f.Pannello.Scritti.Contains("Comincio")));
        _ = f.Pannello.Invia("un'altra"); // una alla volta
        Assert.Equal(2, f.Pannello.Scritti.Count());
        f.Pannello.Chiudi();
        Assert.True(Aspetta(() => !f.Pannello.InCorso));
        Assert.Equal("Fermato.", f.Pannello.Stato);
        Assert.False(f.Pannello.SiAnnulla); // non ha cambiato niente

        f.Pannello.Rispondi = (_, _, _) => throw new InvalidOperationException("Manca qualcosa");
        _ = f.Pannello.Invia("riprova");
        Assert.True(Aspetta(() => !f.Pannello.InCorso));
        Assert.Contains("Manca qualcosa", f.Pannello.Scritti);

        f.Pannello.Proponi(AzioniClaude.YouTube);
        Assert.Equal(AzioniClaude.YouTube, f.Pannello.Domanda.Text);
        f.Pannello.Ricomincia();
        Assert.Empty(f.Pannello.Scritti);
    }, TreClip("pannello errori"));
}
