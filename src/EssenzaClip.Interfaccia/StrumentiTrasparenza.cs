using System.ComponentModel;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using ModelContextProtocol.Server;

namespace EssenzaClip.Interfaccia;

/// <summary>La clip che emerge, sfumata, sopra le scene.</summary>
[McpServerToolType]
public sealed class StrumentiTrasparenza(Ponte ponte)
{
    private const string Misure = "in frazioni del quadro";

    [McpServerTool(Name = "trasparenza_metti"),
     Description("Fa emergere una clip o un'immagine già importata, sfumata, sopra le scene: per esempio chi canta. L'audio della clip non si sente. " +
                 "Senza materiale mette un segnaposto: si vede solo nello storyboard, e l'utente lo sposta con il mouse. Se ne vede una sola per volta.")]
    public Task<string> Metti(
        [Description("Da che secondo della canzone. Con il labiale: il secondo da cui è stato tagliato l'audio, più «inizio»")] double da,
        [Description("L'id del materiale (m1…); vuoto = solo il segnaposto")] string? materiale = null,
        [Description("Per quanti secondi; vuoto = fino alla fine della clip, o 5 secondi")] double? durata = null,
        [Description("Da che secondo del file")] double inizio = 0,
        [Description("ellisse o rettangolo")] string? forma = null,
        [Description("Il centro della forma, " + Misure + ": 0 = sinistra, 1 = destra")] double? x = null,
        [Description("Il centro della forma, " + Misure + ": 0 = alto, 1 = basso")] double? y = null,
        [Description("Larghezza della forma, " + Misure + ", da 0,03 a 2")] double? larghezza = null,
        [Description("Altezza della forma, " + Misure + ", da 0,03 a 2")] double? altezza = null,
        [Description("Quanto si vede, da 0 a 1")] double? opacita = null,
        [Description("Quanta parte sfuma verso il bordo: 0 = bordo netto, 1 = sfuma dal centro")] double? bordo = null,
        [Description("Quanto è sfocata la figura, da 0 a 1. Per un volto fermo e nitido: 0,05")] double? morbidezza = null,
        [Description("Il nero sparisce e la figura diventa luce. Solo su scene scure: su quelle chiare il volto si perde")] bool? togli_nero = null,
        [Description("Quanto è grande la clip dentro la forma, da 1 a 8")] double? zoom = null,
        [Description("Quale punto della clip sta al centro: 0 = sinistra, 1 = destra")] double? centro_x = null,
        [Description("Quale punto della clip sta al centro: 0 = alto, 1 = basso")] double? centro_y = null,
        [Description("Secondi per apparire")] double? entrata = null,
        [Description("Secondi per sparire")] double? uscita = null) => ponte.Comando(p =>
        {
            var m = Vuoto(materiale) is { } id ? p.Materiale(id) : null;
            var parte = p.Fotogrammi(inizio);
            var lunga = durata is { } d ? p.Fotogrammi(d) : m is { Tipo: TipoMateriale.Video } ? m.Fotogrammi(p.Fps) - parte : p.Fotogrammi(AggiungiClip.SecondiImmagine);
            return new MettiTrasparenza(Regola(p, NuovaTrasparenza.Base(p) with { Materiale = m?.Id, Da = p.Fotogrammi(da), Durata = lunga, Inizio = parte },
                forma, x, y, larghezza, altezza, opacita, bordo, morbidezza, togli_nero, zoom, centro_x, centro_y, entrata, uscita));
        });

    [McpServerTool(Name = "trasparenza_modifica"),
     Description("Cambia una clip in trasparenza, o mette la clip al posto del segnaposto. Solo i valori indicati: gli altri restano come li ha regolati l'utente.")]
    public Task<string> Modifica(
        [Description("L'id (f1…)")] string id,
        [Description("L'id del materiale (m1…) da mettere al suo posto. Riparte dall'inizio del file, se non si indica «inizio»")] string? materiale = null,
        [Description("Da che secondo della canzone")] double? da = null,
        [Description("Per quanti secondi")] double? durata = null,
        [Description("Da che secondo del file")] double? inizio = null,
        [Description("vero = con «da» la clip resta a tempo con la canzone: cambia solo da dove si comincia a vederla, la fine non si muove")] bool a_tempo = false,
        [Description("ellisse o rettangolo")] string? forma = null,
        [Description("Il centro della forma, " + Misure + ": 0 = sinistra, 1 = destra")] double? x = null,
        [Description("Il centro della forma, " + Misure + ": 0 = alto, 1 = basso")] double? y = null,
        [Description("Larghezza della forma, " + Misure + ", da 0,03 a 2")] double? larghezza = null,
        [Description("Altezza della forma, " + Misure + ", da 0,03 a 2")] double? altezza = null,
        [Description("Quanto si vede, da 0 a 1")] double? opacita = null,
        [Description("Quanta parte sfuma verso il bordo: 0 = bordo netto, 1 = sfuma dal centro")] double? bordo = null,
        [Description("Quanto è sfocata la figura, da 0 a 1")] double? morbidezza = null,
        [Description("Il nero sparisce e la figura diventa luce. Solo su scene scure")] bool? togli_nero = null,
        [Description("Quanto è grande la clip dentro la forma, da 1 a 8")] double? zoom = null,
        [Description("Quale punto della clip sta al centro: 0 = sinistra, 1 = destra")] double? centro_x = null,
        [Description("Quale punto della clip sta al centro: 0 = alto, 1 = basso")] double? centro_y = null,
        [Description("Secondi per apparire")] double? entrata = null,
        [Description("Secondi per sparire")] double? uscita = null) => ponte.Comando(p =>
        {
            var t = p.Trasparenze.Find(q => q.Id == id.Trim()) ?? throw new ErroreMontaggio($"La clip in trasparenza «{id}» non c'è.");
            if (a_tempo && (da is null || inizio is not null || Vuoto(materiale) is not null)) throw new ErroreMontaggio("«a_tempo» si usa con «da», senza «inizio» né «materiale».");
            if (Vuoto(materiale) is { } nuovo) t = t with { Materiale = p.Materiale(nuovo).Id, Inizio = 0 };
            if (da is { } s)
            {
                var sposta = p.Fotogrammi(s) - t.Da;
                t = t with { Da = t.Da + sposta };
                if (a_tempo)
                {
                    if (t.Inizio + sposta < 0) throw new ErroreMontaggio($"La clip non ha immagini così presto: a tempo può cominciare al più presto al secondo {p.Secondi(t.Da - sposta - t.Inizio):0.##}.");
                    if (sposta >= t.Durata) throw new ErroreMontaggio("Così comincerebbe dopo la sua fine.");
                    t = t with { Inizio = t.Inizio + sposta, Durata = t.Durata - sposta };
                }
            }
            if (inizio is { } i) t = t with { Inizio = p.Fotogrammi(i) };
            if (durata is { } d) t = t with { Durata = p.Fotogrammi(d) };
            return new ModificaTrasparenza(Regola(p, t, forma, x, y, larghezza, altezza, opacita, bordo, morbidezza, togli_nero, zoom, centro_x, centro_y, entrata, uscita));
        });

    [McpServerTool(Name = "trasparenza_togli"), Description("Toglie una clip in trasparenza, o il segnaposto. Il file resta nei materiali.")]
    public Task<string> Togli([Description("L'id (f1…)")] string id) => ponte.Comando(_ => new TogliTrasparenza(id.Trim()));

    private static ClipTrasparente Regola(Progetto p, ClipTrasparente t, string? forma, double? x, double? y, double? larghezza, double? altezza, double? opacita, double? bordo,
        double? morbidezza, bool? togliNero, double? zoom, double? centroX, double? centroY, double? entrata, double? uscita) => t with
        {
            Forma = Vuoto(forma) is { } f ? Ponte.Scegli(f, "forma", ("ellisse", FormaTrasparente.Ellisse), ("rettangolo", FormaTrasparente.Rettangolo)) : t.Forma,
            X = x ?? t.X, Y = y ?? t.Y, Larghezza = larghezza ?? t.Larghezza, Altezza = altezza ?? t.Altezza,
            Opacita = opacita ?? t.Opacita, Bordo = bordo ?? t.Bordo, Morbidezza = morbidezza ?? t.Morbidezza, TogliNero = togliNero ?? t.TogliNero,
            Inquadratura = t.Inquadratura with { Zoom = zoom ?? t.Inquadratura.Zoom, CentroX = centroX ?? t.Inquadratura.CentroX, CentroY = centroY ?? t.Inquadratura.CentroY },
            Entrata = entrata is { } e ? p.Fotogrammi(e) : t.Entrata, Uscita = uscita is { } u ? p.Fotogrammi(u) : t.Uscita,
        };

    private static string? Vuoto(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
