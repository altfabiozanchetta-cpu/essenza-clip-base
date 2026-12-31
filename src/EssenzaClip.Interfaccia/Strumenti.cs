using System.ComponentModel;
using System.Text;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// Il ponte tra Claude e il banco: gli errori tornano come testo leggibile e la finestra mostra cosa sta facendo Claude.
/// Il banco si usa da qualsiasi thread: qui non serve quello della finestra.
/// </summary>
public sealed class Ponte(Banco banco, Action<string>? claudeAttivo = null)
{
    public const string Chi = "Claude";
    public Banco Banco => banco;
    public Montaggio Montaggio => banco.Montaggio;
    public Progetto Progetto => banco.Montaggio.Progetto;

    public Task<string> Fai(string cosa, Func<string> lavoro) => Fai(cosa, () => Task.FromResult(lavoro()));

    public async Task<string> Fai(string cosa, Func<Task<string>> lavoro)
    {
        claudeAttivo?.Invoke(cosa);
        try { return await Task.Run(lavoro); }
        catch (ErroreClipCorte e)
        {
            return "FERMO, serve una scelta dell'utente. " + e.Message +
                   " Dopo la sua risposta richiama lo strumento con se_corte = rallenta, ripeti o sfuma_musica (oppure aggiungi altre clip).";
        }
        catch (Exception e) when (e is ErroreMontaggio or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "ERRORE: " + e.Message;
        }
    }

    /// <summary>Esegue un comando e risponde con il montaggio aggiornato in breve.</summary>
    public Task<string> Comando(Func<Progetto, Comando> crea) => Fai("modifica il montaggio", () =>
    {
        var m = Montaggio;
        var prima = m.Progetto;
        var c = crea(prima);
        var dopo = m.Esegui(c, Chi);
        var nuovi = dopo.Video.Select(x => x.Id).Except(prima.Video.Select(x => x.Id))
            .Concat(dopo.Audio.Select(x => x.Id).Except(prima.Audio.Select(x => x.Id)))
            .Concat(dopo.Grafica.Select(x => x.Id).Except(prima.Grafica.Select(x => x.Id)))
            .Concat(dopo.Trasparenze.Select(x => x.Id).Except(prima.Trasparenze.Select(x => x.Id)))
            .Concat(dopo.Testi.Select(x => x.Id).Except(prima.Testi.Select(x => x.Id)))
            .Concat(DelCopione(dopo).Except(DelCopione(prima))).ToList();
        // Solo gli avvisi nuovi: quelli di prima Claude li ha già letti.
        var avvisi = Racconto.Avvisi(dopo).Except(Racconto.Avvisi(prima)).Take(8).ToList();
        return $"Fatto: {c.Descrizione}.{(nuovi.Count > 0 ? $" Nuovi id: {string.Join(", ", nuovi)}." : "")} Ora: {Racconto.Breve(dopo)}.{string.Concat(avvisi.Select(a => "\nAttenzione: " + a))}";
    });

    private static IEnumerable<string> DelCopione(Progetto p) => p.Copione?.Scene.Select(s => s.Id).Concat(Scene.Riprese(p).Select(r => r.Id)) ?? [];

    public async Task<CallToolResult> Immagine(string cosa, Func<(byte[] Jpeg, string Testo)> lavoro)
    {
        byte[]? jpeg = null;
        var testo = await Fai(cosa, () => { (jpeg, var t) = lavoro(); return t; });
        return jpeg is null
            ? new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = testo }] }
            : new CallToolResult { Content = [new TextContentBlock { Text = testo }, ImageContentBlock.FromBytes(jpeg, "image/jpeg")] };
    }

    // ───────────── Le parole di Claude ─────────────

    public static SeCorte LeggiSeCorte(string s) => Scegli(s, "se_corte", ("fermati", SeCorte.Fermati), ("rallenta", SeCorte.Rallenta), ("ripeti", SeCorte.Ripeti), ("sfuma_musica", SeCorte.SfumaMusica));
    public static ConAccese LeggiAccese(string s) => Scegli(s, "alternative", ("fermati", ConAccese.Fermati), ("scambia", ConAccese.Scambia), ("principali", ConAccese.Principali));
    /// <summary>Nullo = stacco.</summary>
    public static TipoTransizione? LeggiTransizione(string s) => Scegli<TipoTransizione?>(s, "tipo", ("stacco", null), ("dissolvenza", TipoTransizione.Dissolvenza), ("nero", TipoTransizione.Nero),
        ("lampo", TipoTransizione.Lampo), ("sfocatura", TipoTransizione.Sfocatura), ("tendina", TipoTransizione.Tendina), ("scivola", TipoTransizione.Scivola), ("luce", TipoTransizione.Luce));
    public static Verso LeggiVerso(string s) => Scegli(s, "verso", ("destra", Verso.Destra), ("sinistra", Verso.Sinistra), ("alto", Verso.Alto), ("basso", Verso.Basso));
    public static ModoInquadratura LeggiModo(string s) => Scegli(s, "modo", ("riempi", ModoInquadratura.Riempi), ("adatta", ModoInquadratura.Adatta));
    public static Qualita LeggiQualita(string s) => Scegli(s, "qualita", ("buona", Qualita.Buona), ("veloce", Qualita.Veloce));
    public static TipoMovimento LeggiMovimento(string s) => Scegli(s, "movimento", ("avvicina", TipoMovimento.Avvicina), ("allontana", TipoMovimento.Allontana), ("destra", TipoMovimento.VersoDestra),
        ("sinistra", TipoMovimento.VersoSinistra), ("alto", TipoMovimento.VersoAlto), ("basso", TipoMovimento.VersoBasso), ("fermo", TipoMovimento.Fermo));
    public static Angolo LeggiAngolo(string s) => Scegli(s, "posizione", ("basso_sinistra", Angolo.BassoSinistra), ("basso_destra", Angolo.BassoDestra),
        ("alto_sinistra", Angolo.AltoSinistra), ("alto_destra", Angolo.AltoDestra), ("centro", Angolo.Centro));

    internal static T Scegli<T>(string s, string nome, params (string Nome, T Valore)[] scelte)
    {
        var pulito = s.Trim().ToLowerInvariant().Replace(' ', '_');
        foreach (var (n, v) in scelte) if (n == pulito) return v;
        throw new ErroreMontaggio($"«{s}» non va bene per {nome}: scegli fra {string.Join(", ", scelte.Select(x => x.Nome))}.");
    }

    /// <summary>File e cartelle insieme, nell'ordine ricevuto; dentro una cartella, in ordine di nome.</summary>
    public static List<string> Espandi(string[] percorsi, params TipoMateriale[] tipi)
    {
        var file = new List<string>();
        foreach (var x in percorsi)
        {
            if (!Path.IsPathFullyQualified(x)) throw new ErroreMontaggio($"«{x}»: scrivi il percorso intero, con il disco.");
            if (Directory.Exists(x)) file.AddRange(InfoMedia.Cartella(x, tipi)); else file.Add(x);
        }
        return file;
    }

    /// <summary>Il file del logo: vuoto = il predefinito, un nome dell'elenco «I miei loghi», oppure un percorso intero.</summary>
    public static string LeggiLogo(string? nome)
    {
        var loghi = Loghi.Miei;
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Equals("predefinito", StringComparison.OrdinalIgnoreCase))
            return loghi.Predefinito()?.File ?? throw new ErroreMontaggio("L'elenco dei loghi è vuoto: caricane uno con logo_carica.");
        if (loghi.Trova(nome) is { } l) return l.File;
        if (Path.IsPathFullyQualified(nome.Trim())) return nome.Trim();
        var nomi = loghi.Elenco();
        throw new ErroreMontaggio($"Il logo «{nome.Trim()}» non c'è. " + (nomi.Count == 0 ? "L'elenco è vuoto: caricane uno con logo_carica." : $"Ci sono: {string.Join(", ", nomi.Select(x => $"«{x.Nome}»"))}. Oppure scrivi il percorso intero."));
    }
}

/// <summary>Progetto, materiali, storia.</summary>
[McpServerToolType]
public sealed class StrumentiProgetto(Ponte ponte)
{
    [McpServerTool(Name = "progetto_stato", ReadOnly = true),
     Description("Il montaggio aperto: clip con i loro tempi, testi, audio, grafica, materiali, file. Comincia da qui per avere gli id.")]
    public Task<string> Stato() => ponte.Fai("guarda il progetto", () => Racconto.Stato(ponte.Montaggio));

    [McpServerTool(Name = "progetto_crea"), Description("Comincia un progetto vuoto. Quello aperto prima resta salvato.")]
    public Task<string> Crea(
        [Description("Il nome del progetto")] string nome,
        [Description("16:9, 9:16 oppure 1:1")] string formato = "16:9") => ponte.Fai("crea un progetto", () =>
        {
            var p = ImpostaFormato.DaNome(formato).Applica(new Rinomina(nome).Applica(new Progetto()));
            var prima = ponte.Banco.Usa(new Montaggio(p));
            return $"Progetto nuovo «{p.Nome}», {p.Larghezza}×{p.Altezza}." + (prima is null ? "" : $" Quello di prima è salvato in {prima}.");
        });

    [McpServerTool(Name = "progetto_apri"), Description("Apre un progetto .eclip. Quello aperto prima resta salvato.")]
    public Task<string> Apri([Description("Percorso intero del file .eclip")] string file) => ponte.Fai("apre un progetto", () =>
    {
        ponte.Banco.Apri(file);
        return Racconto.Stato(ponte.Montaggio);
    });

    [McpServerTool(Name = "progetto_salva"),
     Description("Salva il progetto. Con un file nuovo lo salva lì (mai sopra un altro file). Senza file salva dov'è già; comunque si salva da solo.")]
    public Task<string> Salva([Description("Percorso intero del nuovo file .eclip; vuoto = quello di adesso")] string? file = null) => ponte.Fai("salva il progetto", () =>
    {
        var m = ponte.Montaggio;
        if (string.IsNullOrWhiteSpace(file)) m.Salva();
        else if (!Path.IsPathFullyQualified(file)) throw new ErroreMontaggio("Scrivi il percorso intero, con il disco.");
        else m.SalvaCome(file, Ponte.Chi);
        return $"Salvato in {m.Percorso}";
    });

    [McpServerTool(Name = "annulla"), Description("Annulla le ultime modifiche, di Claude o dell'utente.")]
    public Task<string> Annulla([Description("Quante")] int volte = 1) => ponte.Fai("annulla", () => Storia(volte, m => m.Annulla(Ponte.Chi), "Annullato", "Non c'è niente da annullare."));

    [McpServerTool(Name = "ripeti"), Description("Rifà le modifiche annullate.")]
    public Task<string> Ripeti([Description("Quante")] int volte = 1) => ponte.Fai("ripete", () => Storia(volte, m => m.Ripeti(Ponte.Chi), "Rifatto", "Non c'è niente da ripetere."));

    private string Storia(int volte, Func<Montaggio, string?> passo, string fatto, string niente)
    {
        var m = ponte.Montaggio;
        var cose = new List<string>();
        for (var i = 0; i < volte && passo(m) is { } cosa; i++) cose.Add(cosa);
        return cose.Count == 0 ? niente : $"{fatto}: {string.Join("; ", cose)}. Ora: {Racconto.Breve(m.Progetto)}.";
    }

    [McpServerTool(Name = "registro_leggi", ReadOnly = true), Description("Le ultime azioni: quando, chi (l'utente o Claude) e cosa.")]
    public Task<string> RegistroLeggi([Description("Quante righe")] int righe = 30) => ponte.Fai("legge il registro", () =>
        Registro.Ultime(Math.Clamp(righe, 1, 500)) is { Count: > 0 } r ? string.Join('\n', r) : "Il registro è vuoto.");

    [McpServerTool(Name = "materiali_importa"),
     Description("Importa file video, immagini e audio nel progetto, senza metterli nel montaggio. Di una cartella prende tutti i file adatti, in ordine di nome.")]
    public Task<string> Importa([Description("Percorsi interi di file o cartelle")] string[] percorsi) => ponte.Fai("importa dei file", () =>
    {
        var file = Ponte.Espandi(percorsi);
        if (file.Count == 0) return "Non ho trovato file video, immagini o audio.";
        var letti = new List<Materiale>();
        var saltati = new List<string>();
        foreach (var f in file)
        {
            try { letti.Add(InfoMedia.Leggi(f)); }
            catch (ErroreMontaggio e) { saltati.Add(e.Message); }
        }
        if (letti.Count == 0) return "ERRORE: nessun file leggibile. " + string.Join(" ", saltati);
        var p = ponte.Montaggio.Esegui(new ImportaMateriali(letti), Ponte.Chi);
        var sb = new StringBuilder();
        foreach (var m in letti.Select(m => ImportaMateriali.Trova(p, m.Percorso)!).Distinct()) sb.AppendLine(Racconto.Materiale(m));
        foreach (var s in saltati) sb.AppendLine("Saltato: " + s);
        return sb.ToString().TrimEnd();
    });

    [McpServerTool(Name = "materiale_info", ReadOnly = true), Description("Cosa c'è in un file (tipo, durata, misure, audio), anche se non è nel progetto.")]
    public Task<string> Info([Description("L'id di un materiale (m1…) oppure il percorso intero di un file")] string materiale) =>
        ponte.Fai("guarda un file", () => { var m = Trova(materiale); return $"{Racconto.Materiale(m).Trim()}\n{m.Percorso}"; });

    [McpServerTool(Name = "materiale_fotogrammi", ReadOnly = true),
     Description("Guarda cosa c'è in un video o in un'immagine: fotogrammi presi a distanze uguali, con il loro tempo. Serve per scegliere i pezzi.")]
    public Task<CallToolResult> Fotogrammi(
        [Description("L'id di un materiale (m1…) oppure il percorso intero di un file")] string materiale,
        [Description("Quanti fotogrammi, da 1 a 30")] int quanti = 9) => ponte.Immagine("guarda un file", () =>
        {
            var m = Trova(materiale);
            return (Foglio.Materiale(m, Math.Clamp(quanti, 1, 30)), Racconto.Materiale(m).Trim());
        });

    private Materiale Trova(string s) => Path.IsPathFullyQualified(s) ? InfoMedia.Leggi(s) : ponte.Progetto.Materiale(s);

    [McpServerTool(Name = "materiale_ricollega"), Description("Un file è stato spostato: indica dov'è adesso.")]
    public Task<string> Ricollega([Description("L'id del materiale")] string id, [Description("Percorso intero del file")] string file) =>
        ponte.Comando(_ => new RicollegaMateriale(id, InfoMedia.Leggi(file)));

    [McpServerTool(Name = "materiale_togli"), Description("Toglie dal progetto un materiale non usato. Il file resta dov'è.")]
    public Task<string> Togli([Description("L'id del materiale")] string id) => ponte.Comando(_ => new TogliMateriale(id));
}

/// <summary>Clip, dissolvenze, audio, grafica.</summary>
[McpServerToolType]
public sealed class StrumentiMontaggio(Ponte ponte)
{
    [McpServerTool(Name = "montaggio_assembla"),
     Description("Fa un montaggio intero in un colpo solo: clip in ordine, dissolvenza incrociata, musica, tempi adattati alla musica, formato e logo. " +
                 "Comincia un progetto nuovo (quello aperto resta salvato). Se le clip sono più corte della musica si ferma e propone cosa fare. " +
                 "Dopo: guarda con anteprima_foglio, poi esporta.")]
    public Task<string> Assembla(
        [Description("Percorsi interi di cartelle o di file video e immagini, nell'ordine voluto. In una cartella l'ordine è quello dei nomi e l'audio si ignora.")] string[] clip,
        [Description("Percorso intero della musica; vuoto = niente musica")] string? musica = null,
        [Description("Dissolvenza incrociata in secondi; 0 = stacco netto")] double dissolvenza = 1,
        [Description("Toglie l'audio delle clip; vuoto = lo toglie solo se c'è una musica")] bool? togli_audio = null,
        [Description("«predefinito», un nome di loghi_elenco oppure il percorso intero di un'immagine; vuoto = niente logo. Va in basso a sinistra.")] string? logo = null,
        [Description("16:9, 9:16 o 1:1; vuoto = la forma della maggior parte delle clip")] string? formato = null,
        [Description("Clip di forma diversa dal video: riempi (ritaglia) o adatta (bande nere)")] string inquadratura = "riempi",
        [Description("Se le clip sono più corte della musica: fermati, rallenta (massimo 15%), ripeti, sfuma_musica. Lascia «fermati» finché l'utente non ha scelto.")] string se_corte = "fermati",
        [Description("Usa solo i primi N secondi della musica, sfumando la fine; vuoto = canzone intera")] double? durata_musica = null,
        [Description("Nome del progetto; vuoto = quello della cartella")] string? nome = null,
        [Description("Secondi di entrata dal nero")] double dal_nero = 0,
        [Description("Secondi di uscita al nero")] double al_nero = 0) => ponte.Fai("assembla un montaggio", () =>
        {
            var file = Ponte.Espandi(clip, TipoMateriale.Video, TipoMateriale.Immagine);
            if (file.Count == 0) throw new ErroreMontaggio("Non ho trovato video o immagini.");
            var letti = new List<Materiale>();
            var saltati = new List<string>();
            foreach (var f in file)
            {
                try { letti.Add(InfoMedia.Leggi(f)); }
                catch (ErroreMontaggio e) { saltati.Add(e.Message); }
            }
            if (letti.Count == 0) throw new ErroreMontaggio("Nessun file leggibile. " + string.Join(" ", saltati));

            var comando = new Assembla(letti)
            {
                Musica = string.IsNullOrWhiteSpace(musica) ? null : InfoMedia.Leggi(musica),
                Logo = string.IsNullOrWhiteSpace(logo) ? null : InfoMedia.Leggi(Ponte.LeggiLogo(logo)),
                Dissolvenza = dissolvenza, TogliAudio = togli_audio,
                Formato = string.IsNullOrWhiteSpace(formato) ? null : ImpostaFormato.DaNome(formato),
                Inquadratura = Ponte.LeggiModo(inquadratura), SeCorte = Ponte.LeggiSeCorte(se_corte),
                DurataMusica = durata_musica, DalNero = dal_nero, AlNero = al_nero,
            };
            var titolo = !string.IsNullOrWhiteSpace(nome) ? nome
                : Path.GetFileName(Directory.Exists(clip[0]) ? Path.TrimEndingDirectorySeparator(clip[0]) : Path.GetDirectoryName(clip[0])!);
            var vuoto = new Progetto();
            if (!string.IsNullOrWhiteSpace(titolo)) vuoto = new Rinomina(titolo).Applica(vuoto);

            // Prima si prova da parte: se qualcosa non va, il montaggio aperto resta dov'è.
            comando.Applica(vuoto);
            var nuovo = new Montaggio(vuoto);
            nuovo.Esegui(comando, Ponte.Chi);
            var prima = ponte.Banco.Usa(nuovo);
            return Racconto.Stato(nuovo)
                + (saltati.Count > 0 ? "\nFile saltati: " + string.Join(" ", saltati) : "")
                + (prima is null ? "" : $"\nIl progetto di prima è salvato in {prima}.")
                + "\nAdesso guarda il risultato con anteprima_foglio.";
        });

    [McpServerTool(Name = "clip_aggiungi"), Description("Mette un materiale nella traccia video.")]
    public Task<string> Aggiungi(
        [Description("L'id del materiale (m1…)")] string materiale,
        [Description("La posizione, da 0; vuoto = in fondo")] int? posizione = null,
        [Description("Da che secondo del file")] double inizio = 0,
        [Description("Quanti secondi; vuoto = fino alla fine del file (5 per le immagini)")] double? durata = null) =>
        ponte.Comando(p => new AggiungiClip(materiale, posizione, p.Fotogrammi(inizio), durata is { } d ? p.Fotogrammi(d) : null));

    [McpServerTool(Name = "clip_sposta"), Description("Cambia l'ordine: porta una clip in un'altra posizione.")]
    public Task<string> Sposta([Description("L'id della clip (v1…)")] string id, [Description("La nuova posizione, da 0")] int posizione) =>
        ponte.Comando(_ => new SpostaClip(id, posizione));

    [McpServerTool(Name = "clip_taglia"), Description("Sceglie quale pezzo del file usare in una clip.")]
    public Task<string> Taglia(
        [Description("L'id della clip")] string id,
        [Description("Da che secondo del file; vuoto = com'è")] double? inizio = null,
        [Description("Quanti secondi dura nel montaggio; vuoto = com'è")] double? durata = null) =>
        ponte.Comando(p =>
        {
            var c = p.Video[p.IndiceClip(id)];
            return new TagliaClip(id, inizio is { } i ? p.Fotogrammi(i) : c.Inizio, durata is { } d ? p.Fotogrammi(d) : c.Durata);
        });

    [McpServerTool(Name = "clip_dividi"), Description("Divide una clip in due, in un punto della linea del tempo.")]
    public Task<string> Dividi([Description("L'id della clip")] string id, [Description("Il secondo della linea del tempo")] double secondo) =>
        ponte.Comando(p => new DividiClip(id, p.Fotogrammi(secondo)));

    [McpServerTool(Name = "clip_togli"), Description("Toglie clip dal montaggio; le altre si avvicinano. I file restano.")]
    public Task<string> Togli([Description("Gli id delle clip")] string[] id) =>
        ponte.Comando(_ => new Gruppo(id.Length == 1 ? "Togli una clip" : $"Togli {id.Length} clip", id.Select(x => (Comando)new TogliClip(x)).ToList()));

    [McpServerTool(Name = "clip_inquadra"), Description("Come una clip sta nel quadro: riempi (ritaglia) o adatta (bande nere), zoom e punto al centro.")]
    public Task<string> Inquadra(
        [Description("L'id della clip; vuoto = tutte")] string? id = null,
        [Description("riempi o adatta")] string modo = "riempi",
        [Description("1 = normale, 2 = il doppio")] double zoom = 1,
        [Description("Punto da tenere al centro, 0 = sinistra, 1 = destra")] double centro_x = 0.5,
        [Description("0 = alto, 1 = basso")] double centro_y = 0.5) =>
        ponte.Comando(_ => new InquadraClip(new Inquadratura { Modo = Ponte.LeggiModo(modo), Zoom = zoom, CentroX = centro_x, CentroY = centro_y }, Vuoto(id)));

    [McpServerTool(Name = "clip_velocita"), 
     Description("Velocità, verso e accelerazione di una clip del video (v…) o di una ripresa del copione (r…). Quello che non si scrive resta com'è. " +
                 "La durata nel montaggio resta uguale; se il file non basta la clip resta ferma in fondo (o si accorcia, se non c'è musica) e la risposta lo dice. L'audio della clip si spegne.")]
    public Task<string> Velocita(
        [Description("L'id della clip (v1…) o della ripresa (r1…)")] string id,
        [Description("Velocità media, da 0,1 a 10: 1 = normale, 0,5 = metà, 2 = il doppio")] double? velocita = null,
        [Description("vero = va al contrario: si vede lo stesso pezzo, girato")] bool? al_contrario = null,
        [Description("Da −0,9 a 0,9. 0 = costante; 0,65 = parte piano e finisce veloce; −0,65 = parte veloce e finisce piano")] double? accelerazione = null) =>
        ponte.Comando(_ => new ImpostaAndatura(id.Trim(), velocita, al_contrario, accelerazione));

    [McpServerTool(Name = "super_still"),
     Description("Una parte della clip resta sospesa in un istante, il resto si muove con la sua velocità (clip_velocita). Vale per una clip del video (v…) o una ripresa (r…). " +
                 "La prima volta serve la sagoma; poi quello che non si scrive resta com'è. Prima guarda la clip con materiale_fotogrammi, dopo controlla con anteprima_foglio. " +
                 "La camera deve essere ferma. Sagoma LARGA, non precisa: deve contenere la figura per tutta la clip, se no dietro a quella ferma spunta quella che si muove.")]
    public Task<string> SuperStill(
        [Description("L'id della clip (v1…) o della ripresa (r1…)")] string id,
        [Description("I punti intorno alla figura, in ordine: [[x,y],…], in frazioni dell'immagine della clip intera (0 = sinistra/alto, 1 = destra/basso). Da 8 a 30 punti; fra uno e l'altro la linea è morbida. Se la figura esce dall'immagine usa 0 o 1")] double[][]? sagoma = null,
        [Description("Il secondo del FILE da fermare. Vuoto la prima volta = l'inizio della clip")] double? istante = null,
        [Description("Chi resta fermo: soggetto (dentro la sagoma) o sfondo (tutto il resto)")] string? fermo = null,
        [Description("Quanto è sfumato il bordo, da 0 a 0,1. Di solito 0,012")] double? bordo = null,
        [Description("vero = toglie il super still")] bool togli = false) => ponte.Comando(p =>
        {
            id = id.Trim();
            if (togli) return new ImpostaSuperStill(id, null);
            var clip = p.Video.Find(c => c.Id == id);
            var ripresa = Scene.Riprese(p).FirstOrDefault(r => r.Id == id);
            var s = clip?.Still ?? ripresa?.Still;
            if (sagoma is null && s is null) throw new ErroreMontaggio("Per il super still serve la sagoma: i punti intorno alla figura.");
            if (sagoma is not null && (sagoma.Length < 3 || sagoma.Any(x => x is not { Length: 2 }))) throw new ErroreMontaggio("La sagoma è un elenco di almeno tre punti [x, y].");
            s ??= new SuperStill { Istante = clip?.Inizio ?? ripresa?.Inizio ?? 0 };
            return new ImpostaSuperStill(id, s with
            {
                Istante = istante is { } i ? p.Fotogrammi(i) : s.Istante,
                Sagoma = sagoma is null ? s.Sagoma : [.. sagoma.Select(x => Motore.Modello.SuperStill.AlBordo(x[0], x[1]))],
                SfondoFermo = fermo?.Trim().ToLowerInvariant() switch { null or "" => s.SfondoFermo, "soggetto" => false, "sfondo" => true, _ => throw new ErroreMontaggio("«fermo» può essere soggetto o sfondo.") },
                Bordo = bordo ?? s.Bordo,
            });
        });

    [McpServerTool(Name = "transizione_imposta"),
     Description("Come si passa da una clip all'altra, nel montaggio (id v1…) o nello storyboard (id r1…). Se c'è la musica le clip restano al loro posto: si allunga solo quella che esce. " +
                 "Mai più di metà della clip che entra. Sobrietà: poche transizioni diverse nello stesso video, il lampo raro. Le scelte sono dell'utente.")]
    public Task<string> Transizione(
        [Description("stacco, dissolvenza, nero (si passa dal nero, o dal colore scelto), lampo, sfocatura, tendina (morbida), scivola, luce (attraversa il quadro)")] string tipo,
        [Description("L'id di chi entra; vuoto = tutto il video, storyboard compreso")] string? id = null,
        [Description("Secondi; vuoto = la durata solita di quel tipo")] double? secondi = null,
        [Description("Per tendina, scivola e luce: destra, sinistra, alto, basso")] string? verso = null,
        [Description("Con id vuoto: vero = cambia anche le riprese dello storyboard che hanno un passaggio loro")] bool anche_le_riprese = false,
        [Description("#RRGGBB, per nero (che nero, o che bianco), lampo e luce. Vuoto = com'è. Per intonarlo guarda prima il video")] string? colore = null,
        [Description("Da 0 a 2, 1 = normale: quanto sfoca, quanto è morbido il bordo della tendina, quanta scia nello scivola, quanta luce in lampo e luce")] double? forza = null) => ponte.Comando(p =>
    {
        var t = Ponte.LeggiTransizione(tipo);
        return new ImpostaTransizione(Vuoto(id), t, t is null ? 0 : secondi is { } s ? p.Fotogrammi(s) : null, string.IsNullOrWhiteSpace(verso) ? null : Ponte.LeggiVerso(verso), anche_le_riprese, Colore: Vuoto(colore), Forza: forza);
    });

    [McpServerTool(Name = "dissolvenza_imposta"), Description("Solo quanto dura il passaggio fra una clip e quella prima, senza cambiarne il tipo (transizione_imposta). Se c'è la musica le clip restano al loro posto.")]
    public Task<string> Dissolvenza([Description("Secondi; 0 = stacco netto")] double secondi, [Description("L'id della clip che entra; vuoto = tutte")] string? id = null) =>
        ponte.Comando(p => new ImpostaTransizione(Vuoto(id), Durata: p.Fotogrammi(secondi)));

    [McpServerTool(Name = "nero_imposta"), Description("Il video comincia dal nero e finisce al nero.")]
    public Task<string> Nero([Description("Secondi all'inizio; 0 = no")] double dal_nero, [Description("Secondi alla fine; 0 = no")] double al_nero) =>
        ponte.Comando(p => new ImpostaNero(p.Fotogrammi(dal_nero), p.Fotogrammi(al_nero)));

    [McpServerTool(Name = "formato_imposta"), Description("Cambia la forma del video.")]
    public Task<string> Formato([Description("16:9, 9:16 o 1:1")] string formato) => ponte.Comando(_ => ImpostaFormato.DaNome(formato));

    // ───────────── Audio ─────────────

    [McpServerTool(Name = "audio_aggiungi"), Description("Mette una musica o una voce nella traccia audio. Non adatta i tempi: per quello c'è tempi_adatta.")]
    public Task<string> AudioAggiungi(
        [Description("L'id del materiale (m1…)")] string materiale,
        [Description("Da che secondo del video")] double da = 0,
        [Description("Da che secondo del file")] double inizio = 0,
        [Description("Quanti secondi; vuoto = fino alla fine del file")] double? durata = null,
        [Description("1 = normale")] double volume = 1,
        [Description("Secondi di entrata graduale")] double entrata = 0,
        [Description("Secondi di uscita graduale")] double uscita = 0) =>
        ponte.Comando(p => new AggiungiAudio(materiale, p.Fotogrammi(da), p.Fotogrammi(inizio), durata is { } d ? p.Fotogrammi(d) : null, volume, p.Fotogrammi(entrata), p.Fotogrammi(uscita)));

    [McpServerTool(Name = "audio_modifica"), Description("Cambia un audio della traccia audio. Solo i valori indicati.")]
    public Task<string> AudioModifica(
        [Description("L'id dell'audio (a1…)")] string id,
        [Description("Da che secondo del video")] double? da = null,
        [Description("Da che secondo del file")] double? inizio = null,
        [Description("Quanti secondi")] double? durata = null,
        [Description("1 = normale")] double? volume = null,
        [Description("Secondi di entrata graduale")] double? entrata = null,
        [Description("Secondi di uscita graduale")] double? uscita = null) =>
        ponte.Comando(p =>
        {
            int? F(double? s) => s is { } x ? p.Fotogrammi(x) : null;
            return new ModificaAudio(id, F(da), F(inizio), F(durata), volume, F(entrata), F(uscita));
        });

    [McpServerTool(Name = "audio_togli"), Description("Toglie un audio dalla traccia audio.")]
    public Task<string> AudioTogli([Description("L'id dell'audio (a1…)")] string id) => ponte.Comando(_ => new TogliAudio(id));

    [McpServerTool(Name = "audio_clip"), Description("L'audio registrato dentro i video: toglierlo, rimetterlo o cambiarne il volume.")]
    public Task<string> AudioClip(
        [Description("vero = senza audio, falso = con audio; vuoto = com'è")] bool? muta = null,
        [Description("1 = normale; vuoto = com'è")] double? volume = null,
        [Description("L'id della clip; vuoto = tutte")] string? id = null) =>
        ponte.Comando(_ => new AudioClip(volume, muta, Vuoto(id)));

    [McpServerTool(Name = "tempi_adatta"), Description("Fa durare il video come la musica: accorcia le clip in proporzione tenendo la parte centrale. Se sono troppo corte si ferma e propone.")]
    public Task<string> Tempi(
        [Description("L'id dell'audio da seguire; vuoto = l'unico che c'è")] string? audio = null,
        [Description("fermati, rallenta, ripeti o sfuma_musica: lascia «fermati» finché l'utente non ha scelto")] string se_corte = "fermati") =>
        ponte.Comando(p => new AdattaAllaMusica(Vuoto(audio), Ponte.LeggiSeCorte(se_corte), p.Fotogrammi(Motore.Comandi.Assembla.UscitaMusicaAccorciata)));

    // ───────────── Grafica ─────────────

    [McpServerTool(Name = "logo_metti"), Description("Mette il logo sopra tutto il video. Senza file usa il logo predefinito, in basso a sinistra. Gli altri si vedono con loghi_elenco.")]
    public Task<string> Logo(
        [Description("Un nome di loghi_elenco oppure il percorso intero di un'immagine; vuoto = il predefinito")] string? file = null,
        [Description("basso_sinistra, basso_destra, alto_sinistra, alto_destra, centro")] string posizione = "basso_sinistra",
        [Description("1 = misura normale, 2 = il doppio")] double grandezza = 1,
        [Description("Da 0 a 1")] double opacita = 1) => ponte.Comando(p =>
        {
            var m = InfoMedia.Leggi(Ponte.LeggiLogo(file));
            return new MettiLogo(m, Ponte.LeggiAngolo(posizione), grandezza, opacita);
        });

    [McpServerTool(Name = "loghi_elenco", ReadOnly = true), Description("I loghi caricati da chi usa il programma, e qual è il predefinito.")]
    public Task<string> LoghiElenco() => ponte.Fai("guarda i loghi", ElencoLoghi);

    [McpServerTool(Name = "logo_carica"), Description("Aggiunge un'immagine all'elenco dei loghi: il programma ne tiene una copia. Non la mette nel video: per quello c'è logo_metti.")]
    public Task<string> LogoCarica(
        [Description("Percorso intero dell'immagine, meglio un PNG con lo sfondo trasparente")] string file,
        [Description("Come chiamarlo; vuoto = il nome del file")] string? nome = null,
        [Description("vero = diventa il predefinito")] bool predefinito = false) => ponte.Fai("carica un logo", () =>
        {
            if (!Path.IsPathFullyQualified(file)) throw new ErroreMontaggio($"«{file}»: scrivi il percorso intero, con il disco.");
            var l = Loghi.Miei.Aggiungi(file, nome);
            if (predefinito) Loghi.Miei.ScegliPredefinito(l.Nome);
            Registro.Scrivi(Ponte.Chi, $"carica il logo «{l.Nome}»");
            return $"Fatto: logo «{l.Nome}».{(Loghi.HaTrasparenza(l.File) ? "" : " Attenzione: lo sfondo non è trasparente, sul video si vedrà il rettangolo.")}\n{ElencoLoghi()}";
        });

    [McpServerTool(Name = "logo_cambia"), Description("Cambia l'elenco dei loghi: sceglie il predefinito o ne toglie uno. I montaggi già fatti non cambiano.")]
    public Task<string> LogoCambia(
        [Description("Il nome del logo, da loghi_elenco")] string nome,
        [Description("predefinito oppure togli")] string azione) => ponte.Fai("cambia i loghi", () =>
        {
            var togli = Ponte.Scegli(azione, "azione", ("predefinito", false), ("togli", true));
            if (togli) Loghi.Miei.Togli(nome); else Loghi.Miei.ScegliPredefinito(nome);
            Registro.Scrivi(Ponte.Chi, togli ? $"toglie il logo «{nome}» dall'elenco" : $"logo predefinito: «{nome}»");
            return "Fatto. " + ElencoLoghi();
        });

    private static string ElencoLoghi()
    {
        var (elenco, primo) = (Loghi.Miei.Elenco(), Loghi.Miei.Predefinito()?.Nome);
        return elenco.Count == 0 ? "L'elenco dei loghi è vuoto." : "Loghi: " + string.Join(", ", elenco.Select(l => $"«{l.Nome}»{(l.Nome == primo ? " (predefinito)" : "")}")) + ".";
    }

    [McpServerTool(Name = "grafica_aggiungi"), Description("Mette un'immagine già importata sopra il video, per un certo tempo.")]
    public Task<string> Grafica(
        [Description("L'id del materiale (m1…), un'immagine")] string materiale,
        [Description("basso_sinistra, basso_destra, alto_sinistra, alto_destra, centro")] string posizione = "centro",
        [Description("Altezza rispetto al video: 0,5 = metà")] double altezza = 0.3,
        [Description("Da che secondo")] double da = 0,
        [Description("Per quanti secondi; vuoto = fino alla fine")] double? durata = null,
        [Description("Da 0 a 1")] double opacita = 1,
        [Description("Secondi per comparire")] double entrata = 0,
        [Description("Secondi per sparire")] double uscita = 0,
        [Description("Ombra leggera intorno")] bool ombra = false) =>
        ponte.Comando(p => new AggiungiGrafica(new ClipGrafica
        {
            Id = "", Materiale = materiale, Posizione = Ponte.LeggiAngolo(posizione), Altezza = altezza, Da = p.Fotogrammi(da),
            Durata = durata is { } d ? p.Fotogrammi(d) : null, Opacita = opacita, Entrata = p.Fotogrammi(entrata), Uscita = p.Fotogrammi(uscita), Ombra = ombra,
        }));

    [McpServerTool(Name = "grafica_togli"), Description("Toglie una grafica o il logo.")]
    public Task<string> GraficaTogli([Description("L'id (g1…)")] string id) => ponte.Comando(_ => new TogliGrafica(id));

    private static string? Vuoto(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Guardare ed esportare.</summary>
[McpServerToolType]
public sealed class StrumentiUscita(Ponte ponte)
{
    [McpServerTool(Name = "anteprima_foglio", ReadOnly = true),
     Description("Tanti fotogrammi del montaggio in una sola immagine, ognuno con il suo tempo: serve per controllare il lavoro prima di dire che è pronto. " +
                 "Sono disegnati come nel video finale.")]
    public Task<CallToolResult> AnteprimaFoglio(
        [Description("Quanti fotogrammi, da 1 a 40")] int quanti = 16,
        [Description("uniforme = a distanze uguali; dissolvenze = il mezzo di ogni passaggio, di qualunque tipo; clip = il mezzo di ogni clip; testi = il mezzo di ogni scritta; trasparenze = il mezzo di ogni clip in trasparenza; scene = il mezzo di ogni ripresa del copione")] string punti = "uniforme",
        [Description("Da che secondo")] double da = 0,
        [Description("A che secondo; vuoto = la fine")] double? a = null,
        [Description("vero = lo storyboard del copione (immagini, clip e cartelli) al posto del montaggio")] bool storyboard = false) => ponte.Immagine("guarda il montaggio", () =>
        {
            storyboard |= punti.Trim().Equals("scene", StringComparison.OrdinalIgnoreCase);
            var intero = ponte.Progetto;
            // Nel foglio il numero sta già accanto al tempo: niente etichetta anche nell'immagine.
            var p = storyboard ? Storyboard.Calcola(intero, etichette: false) : intero;
            var linea = new LineaTempo(p);
            if (linea.DurataVideo == 0) throw new ErroreMontaggio("Il montaggio è vuoto.");
            quanti = Math.Clamp(quanti, 1, 40);
            int primo = Math.Clamp(p.Fotogrammi(da), 0, linea.DurataVideo - 1), ultimo = a is { } x ? Math.Clamp(p.Fotogrammi(x), primo + 1, linea.DurataVideo) : linea.DurataVideo;
            var scelti = punti.Trim().ToLowerInvariant() switch
            {
                "uniforme" => Foglio.Sparsi(ultimo - primo, quanti, primo),
                "dissolvenze" => linea.Tratti.Where(t => t.Dissolvenza > 0).Select(t => t.Da + t.Dissolvenza / 2).ToList(),
                "clip" or "scene" => linea.Tratti.Select(t => (t.Da + t.A) / 2).ToList(),
                "testi" => p.Testi.Select(t => (t.Da + t.A) / 2).Distinct().Order().ToList(),
                "trasparenze" => p.Trasparenze.Select(t => (t.Da + Trasparenze.Fine(p, t)) / 2).ToList(),
                _ => throw new ErroreMontaggio("«punti» può essere uniforme, dissolvenze, clip, testi, trasparenze o scene."),
            };
            var dentro = scelti.Where(n => n >= primo && n < ultimo).ToList();
            if (dentro.Count == 0) throw new ErroreMontaggio(punti == "dissolvenze" ? "Non ci sono passaggi in questo pezzo." : "Non c'è niente in questo pezzo.");
            var mostrati = dentro.Take(quanti).ToList();
            var resto = dentro.Count - mostrati.Count;
            return (Foglio.Montaggio(p, mostrati, ponte.Banco.Copie, storyboard ? n => Storyboard.NomeA(intero, n) : null),
                $"«{p.Nome}»{(storyboard ? ", storyboard" : "")}: {mostrati.Count} fotogrammi." + (resto > 0 ? $" Altri {resto} non mostrati: continua con da = {p.Secondi(dentro[mostrati.Count]):0.##}." : ""));
        });

    [McpServerTool(Name = "anteprima_fotogramma", ReadOnly = true), Description("Un fotogramma del montaggio, grande, per i dettagli.")]
    public Task<CallToolResult> AnteprimaFotogramma(
        [Description("Il secondo della linea del tempo")] double secondo,
        [Description("vero = dallo storyboard del copione")] bool storyboard = false) => ponte.Immagine("guarda un fotogramma", () =>
    {
        var p = storyboard ? Storyboard.Calcola(ponte.Progetto) : ponte.Progetto;
        var durata = new LineaTempo(p).DurataVideo;
        if (durata == 0) throw new ErroreMontaggio("Il montaggio è vuoto.");
        var n = Math.Clamp(p.Fotogrammi(secondo), 0, durata - 1);
        // Per i dettagli si legge l'originale, non la copia leggera.
        return (Foglio.Montaggio(p, [n], null), $"Secondo {p.Secondi(n):0.##} di {p.Secondi(durata):0.##}.");
    });

    [McpServerTool(Name = "esporta"),
     Description("Crea il video MP4 del montaggio. Parte e risponde subito: poi usa esporta_stato. Non sovrascrive: se il nome c'è già ne usa uno nuovo.")]
    public Task<string> Esporta(
        [Description("Percorso intero del file .mp4; vuoto = accanto al progetto salvato, oppure nella cartella Video\\Essenza Clip")] string? file = null,
        [Description("buona (più lenta, file migliore) o veloce")] string qualita = "buona",
        [Description("Porta il volume a quello usato da YouTube (−14 LUFS). Solo se l'utente lo chiede.")] bool volume_youtube = false,
        [Description("vero = esporta lo storyboard del copione, non il montaggio")] bool storyboard = false) => ponte.Fai("esporta il video", () =>
        {
            var e = ponte.Banco.Esporta(string.IsNullOrWhiteSpace(file) ? null : file, Ponte.LeggiQualita(qualita), volume_youtube, storyboard);
            return $"Esportazione partita: {e.DurataVideo:0.#} secondi di video verso {e.File}. Controlla con esporta_stato." +
                   string.Concat(storyboard ? [] : Trasparenze.Avvisi(ponte.Progetto).Select(a => "\nAttenzione: " + a));
        });

    [McpServerTool(Name = "esporta_stato", ReadOnly = true), Description("A che punto è l'esportazione. Può aspettare che finisca, al massimo 50 secondi.")]
    public Task<string> EsportaStato([Description("Quanti secondi aspettare, se non ha finito")] int aspetta = 0) => ponte.Fai("guarda l'esportazione", async () =>
    {
        var e = ponte.Banco.Esportazione;
        for (var i = 0; i < Math.Clamp(aspetta, 0, 50) * 5 && e is { Stato: StatoEsportazione.InCorso }; i++) await Task.Delay(200);
        return Racconto.Esportazione(e);
    });

    [McpServerTool(Name = "youtube_prepara"),
     Description("Prepara una cartella per YouTube: video, miniatura 1280×720, titolo, descrizione, tag e un riepilogo, con visibilità «Privato». Non carica niente. " +
                 "Se questo montaggio non è ancora esportato, l'esportazione parte da sola: segui con esporta_stato.")]
    public Task<string> YouTube(
        [Description("Al massimo 100 lettere")] string titolo,
        [Description("Al massimo 5000 byte, niente < e >")] string descrizione,
        [Description("I tag, in tutto al massimo 500 lettere")] string[] tag,
        [Description("Il secondo del montaggio da usare per la miniatura")] double miniatura_secondo = 0,
        [Description("Oppure un'immagine per la miniatura, percorso intero")] string? miniatura_file = null,
        [Description("vero se musica, voce o immagini sono fatte con l'AI")] bool contenuti_sintetici = true) => ponte.Fai("prepara il pacchetto per YouTube", () =>
        {
            var dati = new PaccoYouTube(titolo.Trim(), descrizione.ReplaceLineEndings("\n").Trim(), [.. tag.Select(t => t.Trim()).Where(t => t != "").Distinct(StringComparer.OrdinalIgnoreCase)]) { ContenutiSintetici = contenuti_sintetici };
            var (cartella, video, inCorso) = ponte.Banco.PreparaYouTube(dati, miniatura_secondo, string.IsNullOrWhiteSpace(miniatura_file) ? null : miniatura_file);
            return $"Pacchetto pronto in {cartella}\nVideo: {video}{(inCorso ? " — esportazione in corso, controlla con esporta_stato" : "")}\n" +
                   "Il caricamento si fa da YouTube Studio, prima come privato. A pubblicare è sempre l'utente.";
        });

    [McpServerTool(Name = "esporta_annulla"), Description("Ferma l'esportazione in corso. Non resta nessun file a metà.")]
    public Task<string> EsportaAnnulla() => ponte.Fai("ferma l'esportazione", async () =>
        await ponte.Banco.AnnullaEsportazione() ? Racconto.Esportazione(ponte.Banco.Esportazione) : "Non c'è nessuna esportazione in corso.");
}
