using Avalonia.Platform.Storage;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;

namespace EssenzaClip.Interfaccia;

/// <summary>La clip in trasparenza: metterne una, sceglierla, darle il file.</summary>
public sealed partial class FinestraPrincipale
{
    private readonly VistaTrasparenza _trasparenza;
    internal VistaTrasparenza Trasparenza => _trasparenza;

    private void CollegaTrasparenza()
    {
        _trasparenza.Scelto += id => { FineScrittura(); _tempo.Scegli(id); };
        _trasparenza.InProva += c => ProvaComando(c, null);
        _trasparenza.Fatto += c => Esegui(c, _inProva ? Riproduttore?.Posizione : null);
        _trasparenza.ProvaFinita += FineProva;
        _proprieta.AggiungiTrasparenza += (da, durata) => MettiInTrasparenza(new NuovaTrasparenza(da, durata));
        _proprieta.VediTrasparenza += VediTrasparenza;
        _proprieta.ClipTrasparente += async id => await ScegliTrasparente(id);
    }

    /// <summary>Mette o riempie, poi la sceglie e la fa vedere.</summary>
    internal void MettiInTrasparenza(Comando c)
    {
        FineScrittura();
        var prima = _progetto;
        Esegui(c);
        if (ReferenceEquals(prima, _progetto)) return; // non riuscito: il perché è già scritto
        if (_progetto.Trasparenze.FirstOrDefault(t => !prima.Trasparenze.Contains(t)) is not { } t) return;
        // Il segnaposto vuoto si vede solo nello storyboard.
        if (t.Materiale is null) MostraStoryboard(true);
        VediTrasparenza(t.Id);
        if (t.Materiale is null) Dici("Ecco il segnaposto: spostalo e ingrandiscilo, poi trascinaci sopra la clip.");
    }

    private void VediTrasparenza(string id)
    {
        if (_progetto.Trasparenze.Find(t => t.Id == id) is not { } t) return;
        if (_pannello.IsVisible) MostraPannello(false);
        _tempo.Scegli(id);
        if (DoveSiVede(_progetto, t, _tempo.Testina) is var f && f == _tempo.Testina) return;
        _giro = null;
        Riproduttore?.Vai(f);
        AggiornaTempi();
    }

    /// <summary>Il punto di adesso se lì si vede bene; altrimenti il primo in cui è comparsa del tutto: all'inizio della dissolvenza non c'è ancora niente da regolare.</summary>
    internal static int DoveSiVede(Progetto p, ClipTrasparente t, int adesso)
    {
        var bene = Math.Clamp(t.Da + t.Entrata, t.Da, Math.Max(t.Da, (t.Da + Trasparenze.Fine(p, t)) / 2));
        var piena = t with { Opacita = 1 };
        return Trasparenze.Presenza(p, piena, adesso) >= 0.95 * Trasparenze.Presenza(p, piena, bene) ? adesso : bene;
    }

    private async Task ScegliTrasparente(string id)
    {
        var scelti = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Scegli la clip da far emergere", FileTypeFilter = [TipoRiprese] });
        if (scelti.Count == 0) return;
        try { MettiInTrasparenza(new ImportaInTrasparenza([InfoMedia.Leggi(scelti[0].Path.LocalPath)], id)); }
        catch (ErroreMontaggio e) { Dici(e.Message); }
    }
}
