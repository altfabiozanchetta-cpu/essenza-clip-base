using System.ComponentModel;
using System.Text.Json.Serialization;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using ModelContextProtocol.Server;

namespace EssenzaClip.Interfaccia;

public sealed class ScenaDetta
{
    [JsonPropertyName("id"), Description("L'id della scena (s1…)")] public string Id { get; set; } = "";
    [JsonPropertyName("titolo"), Description("Breve: Strofa 1, Ritornello…; vuoto = com'è")] public string? Titolo { get; set; }
    [JsonPropertyName("cosa_si_vede"), Description("Il copione: luogo, azione, luce, emozione; vuoto = com'è")] public string? CosaSiVede { get; set; }
}

/// <summary>Il copione: scene, key frame e storyboard.</summary>
[McpServerToolType]
public sealed class StrumentiCopione(Ponte ponte)
{
    [McpServerTool(Name = "copione_leggi", ReadOnly = true), Description("Il copione intero: scheda del video e scene, con tempi, versi cantati, cosa si vede e key frame mancanti.")]
    public Task<string> Leggi() => ponte.Fai("legge il copione", () => Racconto.Copione(ponte.Progetto));

    [McpServerTool(Name = "copione_proponi"),
     Description("Divide la canzone in scene. Prima servono la musica (audio_aggiungi) e i testi con i tempi (testi_incolla). " +
                 "Senza testo segue le pause del canto: è una prima idea, da correggere leggendo i versi. Con il testo a strofe segue quelle.")]
    public Task<string> Proponi(
        [Description("Il testo con una riga vuota fra le strofe; le indicazioni come [Chorus] diventano titoli. Vuoto = segue le pause.")] string? testo = null,
        [Description("vero = butta le scene che ci sono già e ricomincia. Solo dopo il sì dell'utente.")] bool rifai = false) => ponte.Fai("propone le scene", async () =>
        {
            var r = await ponte.Comando(_ => new ProponiCopione(testo, rifai));
            return r.StartsWith("ERRORE") ? r : Racconto.Copione(ponte.Progetto);
        });

    [McpServerTool(Name = "copione_scheda"), Description("Scrive la scheda che vale per tutto il video: personaggi, stile, luci, colori. Va in ogni prompt dei key frame. Sostituisce quella di prima.")]
    public Task<string> Scheda([Description("Il testo intero della scheda")] string testo) => ponte.Comando(_ => new ScriviScheda(testo));

    [McpServerTool(Name = "copione_togli"), Description("Toglie tutto il copione. Immagini, musica e linea Video restano. Solo se l'utente lo chiede.")]
    public Task<string> Togli() => ponte.Comando(_ => new TogliCopione());

    [McpServerTool(Name = "scena_modifica"), Description("Scrive titolo e copione di una o più scene, in un passo solo. Cambia solo quello che si indica.")]
    public Task<string> Modifica([Description("Le scene da scrivere")] ScenaDetta[] scene) => ponte.Comando(_ =>
        scene.Length == 0 ? throw new ErroreMontaggio("Quale scena? Indica almeno un id.")
            : new Gruppo(scene.Length == 1 ? "Scrivi una scena" : $"Scrivi {scene.Length} scene", [.. scene.Select(s => new ModificaScena(s.Id, s.Titolo, s.CosaSiVede))]));

    [McpServerTool(Name = "scena_dividi"), Description("Da quel secondo comincia una scena nuova.")]
    public Task<string> Dividi([Description("Il secondo della linea del tempo")] double secondo) => ponte.Comando(p => new DividiScena(p.Fotogrammi(secondo)));

    [McpServerTool(Name = "scena_unisci"), Description("Unisce una scena con quella dopo. Testi e riprese si sommano.")]
    public Task<string> Unisci([Description("L'id della prima delle due")] string id) => ponte.Comando(_ => new UnisciScena(id));

    [McpServerTool(Name = "scena_confine"), Description("Sposta il punto in cui una scena comincia. Cambiano solo lei e quella prima.")]
    public Task<string> Confine([Description("L'id della scena")] string id, [Description("Il secondo in cui comincia")] double secondo) =>
        ponte.Comando(p => new ConfineScena(id, p.Fotogrammi(secondo)));

    [McpServerTool(Name = "scena_scambia"), Description("Scambia il contenuto di due scene. I tempi restano legati alla musica.")]
    public Task<string> Scambia([Description("L'id di una scena")] string id, [Description("L'id dell'altra")] string altra) => ponte.Comando(_ => new ScambiaScene(id, altra));

    [McpServerTool(Name = "ripresa_metti"),
     Description("Mette un key frame o una clip video in una scena, oppure cambia una ripresa che c'è già. Più riprese si dividono il tempo della scena in parti uguali, finché non si usa ripresa_confine. " +
                 "Una clip più lunga si taglia in fondo; una più corta resta ferma sull'ultimo fotogramma, e la risposta lo dice. Il suo audio resta spento.")]
    public Task<string> Metti(
        [Description("L'id della scena (s1…) per aggiungere, o della ripresa (r1…) per cambiarla")] string id,
        [Description("Immagine o clip video: id del materiale (m1…) o percorso intero del file. Vuoto = ripresa ancora da fare")] string? immagine = null,
        [Description("Che inquadratura è, cosa cambia rispetto alla scena")] string? nota = null,
        [Description("avvicina, allontana, destra, sinistra, alto, basso, fermo")] string? movimento = null,
        [Description("Quanto si muove: 0,15 = normale")] double quanto = 0.15,
        [Description("Solo per le clip: da che secondo del file si comincia. Vuoto = com'è, o dall'inizio se la clip è nuova")] double? inizio = null) => ponte.Comando(p =>
            ConMateriale(p, immagine, (q, materiale) =>
            {
                var m = LeggiMovimento(movimento, quanto);
                int? da = inizio is { } sec ? q.Fotogrammi(sec) : null;
                return id.Trim().StartsWith('r') ? new ModificaRipresa(id.Trim(), materiale, nota, m, da) : new MettiRipresa(id.Trim(), materiale, nota, m, da);
            }));

    [McpServerTool(Name = "ripresa_confine"),
     Description("Sposta il secondo della canzone in cui comincia una ripresa, dentro la sua scena. Cambiano solo lei e quella prima. " +
                 "Per il labiale: la ripresa deve cominciare dove comincia l'audio con cui è stata generata la clip.")]
    public Task<string> RipresaConfine(
        [Description("L'id della ripresa (r1…), non la prima della scena")] string id,
        [Description("Il secondo della canzone in cui comincia")] double secondo,
        [Description("falso = la clip parte da lì; vero = la clip resta a tempo con la musica e cambia solo dove si comincia a vederla")] bool a_tempo = false) =>
        ponte.Comando(p => new ConfineRipresa(id.Trim(), p.Fotogrammi(secondo), a_tempo));

    [McpServerTool(Name = "riprese_uguali"), Description("Le riprese di una scena tornano a durare tutte uguali.")]
    public Task<string> Uguali([Description("L'id della scena (s1…)")] string scena) => ponte.Comando(_ => new RipreseUguali(scena.Trim()));

    [McpServerTool(Name = "ripresa_togli"), Description("Toglie una ripresa dalla sua scena, con le sue alternative; o una sola alternativa, con il suo id. L'immagine resta nei materiali.")]
    public Task<string> RipresaTogli([Description("L'id della ripresa (r1…)")] string id) => ponte.Comando(_ => new TogliRipresa(id));

    [McpServerTool(Name = "alternativa_metti"),
     Description("Mette un'altra versione di una ripresa, da confrontare nello storyboard: fino a tre per ripresa, con lo stesso tempo. La principale non cambia. " +
                 "Per cambiarla dopo: ripresa_metti con il suo id; per toglierla: ripresa_togli.")]
    public Task<string> Alternativa(
        [Description("L'id della ripresa principale (r1…)")] string ripresa,
        [Description("Immagine o clip video: id del materiale (m1…) o percorso intero del file. Vuoto = solo la nota, si vede un cartello")] string? immagine = null,
        [Description("Traccia 1, 2 o 3. Vuoto = la prima libera; se è occupata, cambia quella che c'è")] int? traccia = null,
        [Description("Cosa cambia rispetto alla principale")] string? nota = null,
        [Description("avvicina, allontana, destra, sinistra, alto, basso, fermo")] string? movimento = null,
        [Description("Quanto si muove: 0,15 = normale")] double quanto = 0.15,
        [Description("Solo per le clip: da che secondo del file si comincia")] double? inizio = null) => ponte.Comando(p =>
            ConMateriale(p, immagine, (q, m) => new MettiAlternativa(ripresa.Trim(), m, traccia, nota, LeggiMovimento(movimento, quanto), inizio is { } s ? q.Fotogrammi(s) : null)));

    [McpServerTool(Name = "alternativa_accendi"),
     Description("La casella: nello storyboard si vede l'alternativa al posto della principale. Una sola accesa per ripresa. Il montaggio non cambia.")]
    public Task<string> Accendi([Description("L'id dell'alternativa (r1…)")] string id, [Description("falso = si torna a vedere la principale")] bool accesa = true) =>
        ponte.Comando(_ => new AccendiAlternativa(id.Trim(), accesa));

    [McpServerTool(Name = "alternativa_scambia"),
     Description("L'alternativa diventa la principale e la principale prende il suo posto. Non si perde niente. La scelta è dell'utente: solo se lo chiede.")]
    public Task<string> ScambiaAlternativa([Description("L'id dell'alternativa (r1…)")] string id) => ponte.Comando(_ => new ScambiaAlternativa(id.Trim()));

    private static Movimento? LeggiMovimento(string? movimento, double quanto) =>
        string.IsNullOrWhiteSpace(movimento) ? null : new Movimento { Tipo = Ponte.LeggiMovimento(movimento), Quanto = quanto };

    /// <summary>Il materiale si indica con l'id o con il file: un file nuovo si importa nello stesso passo.</summary>
    private static Comando ConMateriale(Progetto p, string? immagine, Func<Progetto, string?, Comando> crea)
    {
        var materiale = string.IsNullOrWhiteSpace(immagine) ? null : immagine.Trim();
        if (materiale is null || !Path.IsPathFullyQualified(materiale)) return crea(p, materiale);
        var importa = new ImportaMateriali([InfoMedia.Leggi(materiale)]);
        p = importa.Applica(p);
        var c = crea(p, ImportaMateriali.Trova(p, importa.Nuovi[0].Percorso)!.Id);
        return new Gruppo(c.Descrizione, [importa, c]);
    }

    [McpServerTool(Name = "testi_guida"), Description("I testi servono solo al copione: nel video non si vedono.")]
    public Task<string> Guida([Description("vero = solo guida, falso = si vedono nel video")] bool guida) => ponte.Comando(_ => new TestiSoloGuida(guida));

    [McpServerTool(Name = "storyboard_monta"),
     Description("Porta immagini e clip del copione nella linea Video, ognuno al suo tempo, con gli stessi passaggi dello storyboard. Si ferma se manca un key frame, se la linea Video è già piena o se è accesa un'alternativa.")]
    public Task<string> Monta(
        [Description("Quanto durano i passaggi delle riprese che non ne hanno uno loro, in secondi; 0 = stacco. Vuoto = come tutto il video")] double? dissolvenza = null,
        [Description("vero = sostituisce le clip che ci sono. Solo dopo il sì dell'utente.")] bool sostituisci = false,
        [Description("Con le alternative accese: fermati, scambia (diventano le principali) o principali (si ignorano). Lo decide l'utente.")] string alternative = "fermati") =>
        ponte.Comando(p => new MontaStoryboard(dissolvenza is { } d ? p.Fotogrammi(d) : null, sostituisci, Ponte.LeggiAccese(alternative)));
}
