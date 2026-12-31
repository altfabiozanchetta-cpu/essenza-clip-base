using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EssenzaClip.Motore;

namespace EssenzaClip.Interfaccia;

/// <summary>
/// Il ponte per le AI che non usano un indirizzo ma lanciano un programma (per esempio Claude Desktop): «EssenzaClip.exe --mcp».
/// Legge i messaggi MCP da stdin, uno per riga, li passa al server del programma e scrive le risposte su stdout.
/// Se Essenza Clip è chiuso, lo apre.
/// </summary>
public sealed class PonteStdio(int porta, TextReader ingresso, TextWriter uscita, Action? apri = null)
{
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Lock _penna = new();
    private string? _protocollo;

    public static int Avvia()
    {
        using var ingresso = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var uscita = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
        new PonteStdio(Impostazioni.Carica().PortaMcp, ingresso, uscita, () => Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true })?.Dispose())
            .LavoraAsync().GetAwaiter().GetResult();
        return 0;
    }

    public async Task LavoraAsync()
    {
        await Aspetta();
        var inCorso = new List<Task>();
        while (await ingresso.ReadLineAsync() is { } riga)
        {
            if (string.IsNullOrWhiteSpace(riga)) continue;
            var lavoro = Passa(riga);
            // La versione del protocollo si sa solo dopo la risposta a «initialize».
            if (_protocollo is null) await lavoro;
            inCorso.RemoveAll(t => t.IsCompleted);
            inCorso.Add(lavoro);
        }
        await Task.WhenAll(inCorso);
    }

    /// <summary>Aspetta che il programma risponda; se è chiuso lo apre, una volta sola.</summary>
    private async Task Aspetta()
    {
        if (await Risponde()) return;
        apri?.Invoke();
        for (var i = 0; i < 100 && !await Risponde(); i++) await Task.Delay(300);
    }

    private async Task<bool> Risponde()
    {
        try
        {
            using var c = new TcpClient();
            await c.ConnectAsync(IPAddress.Loopback, porta);
            return true;
        }
        catch (SocketException) { return false; }
    }

    private async Task Passa(string riga)
    {
        JsonNode? id = null;
        try
        {
            var m = JsonNode.Parse(riga);
            if (m is JsonObject o) id = o["id"]?.DeepClone();
            using var domanda = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{porta}/mcp") { Content = new StringContent(riga, Encoding.UTF8, "application/json") };
            domanda.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            domanda.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            if (_protocollo is not null) domanda.Headers.Add("MCP-Protocol-Version", _protocollo);
            using var risposta = await _http.SendAsync(domanda, HttpCompletionOption.ResponseHeadersRead);
            using var testo = new StreamReader(await risposta.Content.ReadAsStreamAsync(), Encoding.UTF8);
            if (risposta.Content.Headers.ContentType?.MediaType == "text/event-stream")
            {
                var dati = new StringBuilder();
                while (await testo.ReadLineAsync() is { } r)
                {
                    if (r.StartsWith("data:")) dati.Append(r.AsSpan(5).TrimStart(' '));
                    else if (r == "" && dati.Length > 0) { Scrivi(dati.ToString()); dati.Clear(); }
                }
                if (dati.Length > 0) Scrivi(dati.ToString());
                return;
            }
            var corpo = await testo.ReadToEndAsync();
            if (corpo.TrimStart().StartsWith('{') || corpo.TrimStart().StartsWith('[')) Scrivi(corpo);
            else if (!risposta.IsSuccessStatusCode && id is not null) Errore(id, $"Essenza Clip ha risposto con un errore ({(int)risposta.StatusCode}).");
        }
        catch (JsonException) { Errore(null, "Messaggio non leggibile.", -32700); }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            if (id is not null) Errore(id, "Essenza Clip non risponde: controlla che il programma sia aperto.");
        }
    }

    private void Errore(JsonNode? id, string testo, int codice = -32000) =>
        Scrivi(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = codice, ["message"] = testo } }.ToJsonString());

    /// <summary>Un messaggio per riga: gli a capo dentro il JSON non servono e romperebbero il canale.</summary>
    private void Scrivi(string json)
    {
        var n = JsonNode.Parse(json)!;
        if (_protocollo is null && n is JsonObject o && o["result"] is JsonObject r && r["protocolVersion"] is JsonValue v) _protocollo = v.GetValue<string>();
        lock (_penna) uscita.WriteLine(n.ToJsonString());
    }
}
