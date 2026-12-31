using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using EssenzaClip.Interfaccia;
using EssenzaClip.Motore;
using EssenzaClip.Motore.Uscita;

namespace EssenzaClip.Test;

/// <summary>Il ponte per le AI che lanciano un programma invece di usare un indirizzo.</summary>
public class PonteProve
{
    private const string Inizio = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"prova","version":"1"}}}""";

    private static int PortaLibera()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    private static async Task<List<JsonObject>> Parla(int porta, Action? apri, params string[] righe)
    {
        var uscita = new StringWriter { NewLine = "\n" };
        await new PonteStdio(porta, new StringReader(string.Join("\n", righe)), uscita, apri).LavoraAsync();
        return [.. uscita.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => JsonNode.Parse(r)!.AsObject())];
    }

    [Fact]
    public async Task PassaLeDomandeEApreIlProgrammaSeEChiuso()
    {
        _ = Campioni.Cartella;
        using var banco = new Banco(Campioni.Copie);
        var porta = PortaLibera();
        var server = new ServerMcp(banco, porta);
        var aperto = 0;
        var r = await Parla(porta, () => { aperto++; server.AvviaAsync().GetAwaiter().GetResult(); }, Inizio,
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":"tre","method":"tools/call","params":{"name":"progetto_crea","arguments":{"nome":"Città d'inverno"}}}""",
            "non è json");
        server.FermaInSottofondo();
        Assert.Equal(1, aperto);
        Assert.Equal(4, r.Count); // la notifica non ha risposta
        JsonObject Di(string id) => r.Single(x => x["id"]?.ToString() == id);
        Assert.Equal("essenza-clip", (string?)Di("1")["result"]!["serverInfo"]!["name"]);
        Assert.Contains("l'utente", (string?)Di("1")["result"]!["instructions"]);
        Assert.Contains(Di("2")["result"]!["tools"]!.AsArray(), t => (string?)t!["name"] == "montaggio_assembla");
        Assert.Null(Di("tre")["error"]);
        Assert.Equal("Città d'inverno", banco.Montaggio.Progetto.Nome);
        Assert.Contains(r, x => (int?)x["error"]?["code"] == -32700);
    }

    [Fact]
    public void FfmpegAccantoAlProgrammaVieneDopoQuelloScelto()
    {
        Assert.Equal(@"D:\altro\ffmpeg.exe", Ffmpeg.Trova(@"D:\altro\ffmpeg.exe"));
        var accanto = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe");
        Assert.Equal(File.Exists(accanto) ? accanto : "ffmpeg", Ffmpeg.Trova(""));
    }

    [Fact]
    public void ChiCominciaNonHaPercorsiDiAltri()
    {
        _ = Campioni.Cartella;
        Assert.StartsWith(Percorsi.Radice, new Impostazioni().CartellaCopie);
        foreach (var testo in new[] { ServerMcp.Istruzioni, Motore.Claude.ClaudeCodice.IstruzioniDiSistema }) Assert.DoesNotContain("Fabio", testo);
        Assert.False(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "loghi")));
    }
}
