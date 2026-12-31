using System.ComponentModel;
using System.Text.Json.Serialization;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Comandi;
using EssenzaClip.Motore.Modello;
using EssenzaClip.Motore.Uscita;
using ModelContextProtocol.Server;

namespace EssenzaClip.Interfaccia;

/// <summary>L'aspetto di un testo detto da Claude: solo quello che vuole cambiare.</summary>
public sealed class AspettoDetto
{
    [JsonPropertyName("carattere"), Description("Un carattere installato, per esempio Georgia, Segoe UI, Palatino Linotype")] public string? Carattere { get; set; }
    [JsonPropertyName("peso"), Description("leggero, normale, grassetto")] public string? Peso { get; set; }
    [JsonPropertyName("corsivo")] public bool? Corsivo { get; set; }
    [JsonPropertyName("grandezza"), Description("Rispetto al lato corto del video: 0,05 = canzone, 0,11 = titolo")] public double? Grandezza { get; set; }
    [JsonPropertyName("colore"), Description("#RRGGBB")] public string? Colore { get; set; }
    [JsonPropertyName("posto"), Description("alto, mezzo, basso, alto_sinistra, basso_sinistra, alto_destra, basso_destra. In alternativa a x e y.")] public string? Posto { get; set; }
    [JsonPropertyName("allinea"), Description("sinistra, centro, destra")] public string? Allinea { get; set; }
    [JsonPropertyName("x"), Description("Il bordo o il centro del testo, secondo l'allineamento: 0 = sinistra, 1 = destra")] public double? X { get; set; }
    [JsonPropertyName("y"), Description("0 = alto, 1 = basso")] public double? Y { get; set; }
    [JsonPropertyName("larghezza"), Description("Oltre questa larghezza va a capo: 1 = tutto il video")] public double? Larghezza { get; set; }
    [JsonPropertyName("interlinea"), Description("1,25 = normale")] public double? Interlinea { get; set; }
    [JsonPropertyName("spaziatura"), Description("Spazio in più fra le lettere; 0 = normale")] public double? Spaziatura { get; set; }
    [JsonPropertyName("sostegno"), Description("Cosa aiuta a leggere: ombra, contorno, fascia, niente")] public string? Sostegno { get; set; }
    [JsonPropertyName("comparsa"), Description("dissolvenza, salita, riga_per_riga, macchina (da scrivere), niente")] public string? Comparsa { get; set; }
    [JsonPropertyName("entrata"), Description("Secondi per comparire")] public double? Entrata { get; set; }
    [JsonPropertyName("uscita"), Description("Secondi per sparire")] public double? Uscita { get; set; }

    internal Aspetto Su(Progetto p, Aspetto a)
    {
        if (Posto is not null)
        {
            var (allinea, ancora) = Ponte.Scegli(Posto, "posto", ("alto", (Motore.Modello.Allinea.Centro, Ancora.Alto)), ("mezzo", (Motore.Modello.Allinea.Centro, Ancora.Mezzo)), ("basso", (Motore.Modello.Allinea.Centro, Ancora.Basso)),
                ("alto_sinistra", (Motore.Modello.Allinea.Sinistra, Ancora.Alto)), ("basso_sinistra", (Motore.Modello.Allinea.Sinistra, Ancora.Basso)),
                ("alto_destra", (Motore.Modello.Allinea.Destra, Ancora.Alto)), ("basso_destra", (Motore.Modello.Allinea.Destra, Ancora.Basso)));
            a = a with
            {
                Allinea = allinea, Ancora = ancora,
                X = allinea switch { Motore.Modello.Allinea.Sinistra => 0.06, Motore.Modello.Allinea.Destra => 0.94, _ => 0.5 },
                Y = ancora switch { Ancora.Alto => 0.08, Ancora.Basso => 0.92, _ => 0.5 },
            };
        }
        var carattere = a.Carattere;
        if (Carattere is not null)
            carattere = ControlloTesti.Installati.FirstOrDefault(c => c.Equals(Carattere.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ErroreMontaggio($"Il carattere «{Carattere}» non è installato. Alcuni che ci sono: {string.Join(", ", new[] { "Georgia", "Segoe UI", "Palatino Linotype", "Constantia", "Gabriola", "Bahnschrift", "Segoe Print", "Ink Free" }.Where(ControlloTesti.Installati.Contains))}.");
        return a with
        {
            Carattere = carattere,
            Peso = Peso is null ? a.Peso : Ponte.Scegli(Peso, "peso", ("leggero", Motore.Modello.Peso.Leggero), ("normale", Motore.Modello.Peso.Normale), ("grassetto", Motore.Modello.Peso.Grassetto)),
            Corsivo = Corsivo ?? a.Corsivo, Grandezza = Grandezza ?? a.Grandezza, Colore = Colore?.Trim() ?? a.Colore,
            Allinea = Allinea is null ? a.Allinea : Ponte.Scegli(Allinea, "allinea", ("sinistra", Motore.Modello.Allinea.Sinistra), ("centro", Motore.Modello.Allinea.Centro), ("destra", Motore.Modello.Allinea.Destra)),
            X = X ?? a.X, Y = Y ?? a.Y, Larghezza = Larghezza ?? a.Larghezza, Interlinea = Interlinea ?? a.Interlinea, Spaziatura = Spaziatura ?? a.Spaziatura,
            Sostegno = Sostegno is null ? a.Sostegno : Ponte.Scegli(Sostegno, "sostegno", ("ombra", Motore.Modello.Sostegno.Ombra), ("contorno", Motore.Modello.Sostegno.Contorno), ("fascia", Motore.Modello.Sostegno.Fascia), ("niente", Motore.Modello.Sostegno.Niente)),
            Comparsa = Comparsa is null ? a.Comparsa : Ponte.Scegli(Comparsa, "comparsa", ("dissolvenza", Motore.Modello.Comparsa.Dissolvenza), ("salita", Motore.Modello.Comparsa.Salita),
                ("riga_per_riga", Motore.Modello.Comparsa.RigaPerRiga), ("macchina", Motore.Modello.Comparsa.Macchina), ("niente", Motore.Modello.Comparsa.Niente)),
            Entrata = Entrata is { } e ? p.Fotogrammi(e) : a.Entrata, Uscita = Uscita is { } u ? p.Fotogrammi(u) : a.Uscita,
        };
    }
}

public sealed class TempoDetto
{
    [JsonPropertyName("id"), Description("L'id del testo (t1…)")] public string Id { get; set; } = "";
    [JsonPropertyName("da"), Description("Da che secondo del video")] public double Da { get; set; }
    [JsonPropertyName("durata"), Description("Quanti secondi")] public double Durata { get; set; }
}

/// <summary>Scritte, stili, movimento di camera, modifiche alla grafica.</summary>
[McpServerToolType]
public sealed class StrumentiTesti(Ponte ponte)
{
    private static string Vuoto(string? s, string altrimenti) => string.IsNullOrWhiteSpace(s) ? altrimenti : s.Trim();

    [McpServerTool(Name = "testo_aggiungi"), Description("Mette una scritta sopra il video. Di solito basta lo stile; con «aspetto» si ritocca. Dopo guardala con anteprima_fotogramma.")]
    public Task<string> Aggiungi(
        [Description("Il testo; \\n = a capo")] string testo,
        [Description("Da che secondo del video")] double da = 0,
        [Description("Quanti secondi; vuoto = il tempo di leggerlo con calma")] double? durata = null,
        [Description("Titolo, Frase (poetica, in mezzo), Canzone, Sottotitoli, Traduzione, Nome, oppure uno stile dell'utente (stili_elenco)")] string stile = "Titolo",
        [Description("Solo quello che deve essere diverso dallo stile")] AspettoDetto? aspetto = null) =>
        ponte.Comando(p => new AggiungiTesto(testo, p.Fotogrammi(da), durata is { } d ? p.Fotogrammi(d) : null, stile, aspetto?.Su(p, StiliTesto.Trova(p, stile).Aspetto)));

    [McpServerTool(Name = "testo_modifica"), Description("Cambia una o più scritte. Solo i valori indicati. Per cambiarle tutte insieme è meglio stile_imposta.")]
    public Task<string> Modifica(
        [Description("Gli id dei testi (t1…)")] string[] id,
        [Description("Il testo nuovo (con un solo id)")] string? testo = null,
        [Description("Da che secondo del video")] double? da = null,
        [Description("Quanti secondi")] double? durata = null,
        [Description("Passa a un altro stile, con tutto il suo aspetto")] string? stile = null,
        [Description("I ritocchi")] AspettoDetto? aspetto = null) => ponte.Comando(p =>
        {
            if (id.Length == 0) throw new ErroreMontaggio("Quale testo? Indica almeno un id.");
            if (id.Length > 1 && (testo is not null || da is not null)) throw new ErroreMontaggio("Testo e inizio si cambiano una scritta alla volta. Per i tempi di tante c'è testi_tempi.");
            var cambi = id.Select(x =>
            {
                var t = RegoleTesto.Trova(p, x);
                var partenza = string.IsNullOrWhiteSpace(stile) ? t.Aspetto : StiliTesto.Trova(p, stile).Aspetto;
                return (Comando)new ModificaTesto(x, testo, da is { } s ? p.Fotogrammi(s) : null, durata is { } d ? p.Fotogrammi(d) : null,
                    string.IsNullOrWhiteSpace(stile) ? null : stile, aspetto?.Su(p, partenza));
            }).ToList();
            return cambi.Count == 1 ? cambi[0] : new Gruppo($"Modifica {cambi.Count} testi", cambi);
        });

    [McpServerTool(Name = "testo_togli"), Description("Toglie una o più scritte.")]
    public Task<string> Togli([Description("Gli id dei testi (t1…)")] string[] id) => ponte.Comando(_ => new TogliTesti(id));

    [McpServerTool(Name = "testi_incolla"),
     Description("Un testo lungo in un colpo: ogni riga diventa una scritta, in fila (le righe lunghe restano di più). " +
                 "Se il testo ha già i tempi (.lrc o .srt) usa quelli. Le indicazioni come [Verse] si saltano.")]
    public Task<string> Incolla(
        [Description("Il testo; vuoto se si indica un file")] string? testo = null,
        [Description("Percorso intero di un file .txt, .lrc o .srt")] string? file = null,
        [Description("Canzone, Sottotitoli, Frase…")] string stile = "Canzone",
        [Description("Da che secondo del video; con un .lrc vuoto = dove comincia la canzone")] double? da = null,
        [Description("A che secondo finisce l'ultima; vuoto = la fine del video")] double? a = null,
        [Description("vero = una scritta per strofa, falso = una per riga")] bool strofe = false) => ponte.Comando(p =>
        {
            if (string.IsNullOrWhiteSpace(testo) == string.IsNullOrWhiteSpace(file)) throw new ErroreMontaggio("Indica il testo oppure un file, uno dei due.");
            if (!string.IsNullOrWhiteSpace(file) && !Path.IsPathFullyQualified(file)) throw new ErroreMontaggio("Scrivi il percorso intero, con il disco.");
            var righe = RigheTesto.Leggi(string.IsNullOrWhiteSpace(file) ? testo! : RigheTesto.LeggiFile(file), strofe);
            var conTempi = righe.Count > 0 && righe.All(r => r.Da is not null);
            return new MettiTesti(righe, da is { } s ? p.Fotogrammi(s) : conTempi ? MettiTesti.InizioCanzone(p) : 0, a is { } f ? p.Fotogrammi(f) : null, stile);
        });

    [McpServerTool(Name = "testi_traduzione"), Description("Mette la seconda lingua sotto le scritte che ci sono già: una riga per ognuna, nello stesso ordine e con gli stessi tempi.")]
    public Task<string> Traduzione(
        [Description("Le righe tradotte, tante quante le scritte originali")] string[] righe,
        [Description("Gli id dei testi originali; vuoto = tutte le righe di canzone o sottotitoli")] string[]? originali = null) =>
        ponte.Comando(_ => new MettiTraduzione(righe, originali is { Length: > 0 } ? originali : null));

    [McpServerTool(Name = "testi_tempi"), Description("I tempi di tante scritte in un colpo, per metterle a tempo con la musica.")]
    public Task<string> Tempi([Description("Per ogni testo: id, da, durata")] TempoDetto[] tempi) =>
        ponte.Comando(p => new TempiTesti([.. tempi.Select(t => (t.Id, p.Fotogrammi(t.Da), p.Fotogrammi(t.Durata)))]));

    [McpServerTool(Name = "testi_sposta"), Description("Sposta scritte avanti o indietro nel tempo, tenendo le distanze fra loro.")]
    public Task<string> Sposta([Description("Secondi; negativo = prima")] double secondi, [Description("Gli id; vuoto = tutte")] string[]? id = null) =>
        ponte.Comando(p => p.Testi.Count == 0 ? throw new ErroreMontaggio("Non ci sono testi.")
            : TempiTesti.Sposta(p, id is { Length: > 0 } ? id : [.. p.Testi.Select(t => t.Id)], Math.Sign(secondi) * p.Fotogrammi(Math.Abs(secondi))));

    [McpServerTool(Name = "stili_elenco", ReadOnly = true), Description("Gli stili di testo che si possono usare, pronti e dell'utente, con il loro aspetto.")]
    public Task<string> Stili() => ponte.Fai("guarda gli stili", () =>
        string.Join('\n', StiliTesto.Disponibili(ponte.Progetto).Select(s => $"{s.Nome}: {Racconto.Aspetto(ponte.Progetto, s.Aspetto)}")));

    [McpServerTool(Name = "stile_imposta"),
     Description("Crea o cambia uno stile. Cambiano tutti i testi che lo usano (i ritocchi a mano restano) e l'utente lo ritrova negli altri progetti.")]
    public Task<string> Stile(
        [Description("Il nome: uno che c'è già, o uno nuovo")] string nome,
        [Description("Cosa cambiare")] AspettoDetto? aspetto = null,
        [Description("Parti dall'aspetto di questo testo (t1…); vuoto = dallo stile com'è, o da Titolo se è nuovo")] string? da_testo = null) => ponte.Fai("cambia uno stile", async () =>
        {
            var c = (ImpostaStile?)null;
            var risposta = await ponte.Comando(p =>
            {
                var partenza = !string.IsNullOrWhiteSpace(da_testo) ? RegoleTesto.Trova(p, da_testo.Trim()).Aspetto
                    : (StiliTesto.Disponibili(p).FirstOrDefault(s => StiliTesto.Uguali(s.Nome, nome.Trim())) ?? StiliTesto.Trova(p, "Titolo")).Aspetto;
                return c = new ImpostaStile(nome.Trim(), aspetto?.Su(p, partenza) ?? partenza);
            });
            if (!risposta.StartsWith("ERRORE")) StiliTesto.Salva(new StileTesto(c!.Nome, c.Aspetto));
            return risposta;
        });

    [McpServerTool(Name = "clip_movimento"), Description("Movimento lento di camera dentro una clip, dall'inizio alla fine. Dà vita alle immagini ferme.")]
    public Task<string> Movimento(
        [Description("avvicina, allontana, destra, sinistra, alto, basso, fermo, alterna (una clip si avvicina e la successiva si allontana), libero")] string tipo,
        [Description("L'id della clip; vuoto = tutte")] string? id = null,
        [Description("Quanto: 0,15 = normale, 0,3 = si nota molto")] double quanto = 0.15,
        [Description("Solo libero: zoom di arrivo")] double? zoom = null,
        [Description("Solo libero: centro di arrivo, 0 = sinistra, 1 = destra")] double centro_x = 0.5,
        [Description("Solo libero: 0 = alto, 1 = basso")] double centro_y = 0.5) => ponte.Comando(p =>
        {
            var alterna = tipo.Trim().Equals("alterna", StringComparison.OrdinalIgnoreCase);
            var t = alterna ? TipoMovimento.Avvicina : Ponte.Scegli(tipo, "tipo", ("avvicina", TipoMovimento.Avvicina), ("allontana", TipoMovimento.Allontana), ("destra", TipoMovimento.VersoDestra),
                ("sinistra", TipoMovimento.VersoSinistra), ("alto", TipoMovimento.VersoAlto), ("basso", TipoMovimento.VersoBasso), ("fermo", TipoMovimento.Fermo), ("libero", TipoMovimento.Libero));
            var una = string.IsNullOrWhiteSpace(id) ? null : id.Trim();
            var modo = una is null ? ModoInquadratura.Riempi : p.Video[p.IndiceClip(una)].Inquadratura.Modo;
            var arrivo = t == TipoMovimento.Libero ? new Inquadratura { Modo = modo, Zoom = zoom ?? 1 + quanto, CentroX = centro_x, CentroY = centro_y } : null;
            return new MuoviClip(new Movimento { Tipo = t, Quanto = quanto, Arrivo = arrivo }, una, alterna && una is null);
        });

    [McpServerTool(Name = "grafica_modifica"), Description("Cambia il logo o un'altra grafica. Solo i valori indicati.")]
    public Task<string> Grafica(
        [Description("L'id (g1…)")] string id,
        [Description("basso_sinistra, basso_destra, alto_sinistra, alto_destra, centro")] string? posizione = null,
        [Description("Altezza rispetto al video: 0,5 = metà")] double? altezza = null,
        [Description("Da 0 a 1")] double? opacita = null,
        [Description("Da che secondo")] double? da = null,
        [Description("Quanti secondi; 0 = fino alla fine")] double? durata = null,
        [Description("Secondi per comparire")] double? entrata = null,
        [Description("Secondi per sparire")] double? uscita = null,
        [Description("Ombra leggera intorno")] bool? ombra = null) => ponte.Comando(p =>
        {
            var g = p.Grafica.Find(x => x.Id == Vuoto(id, "")) ?? throw new ErroreMontaggio($"La grafica «{id}» non c'è.");
            int F(double? s, int com) => s is { } x ? p.Fotogrammi(x) : com;
            return new ModificaGrafica(g with
            {
                Posizione = posizione is null ? g.Posizione : Ponte.LeggiAngolo(posizione), Altezza = altezza ?? g.Altezza, Opacita = opacita ?? g.Opacita, Ombra = ombra ?? g.Ombra,
                Da = F(da, g.Da), Durata = durata is null ? g.Durata : durata <= 0 ? null : p.Fotogrammi(durata.Value), Entrata = F(entrata, g.Entrata), Uscita = F(uscita, g.Uscita),
            });
        });
}
