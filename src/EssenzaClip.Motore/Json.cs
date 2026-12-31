using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EssenzaClip.Motore;

/// <summary>Lettura e scrittura dei file JSON del programma: leggibili dall'utente, scritti senza rischio di file a metà.</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Opzioni = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T? Leggi<T>(string percorso) where T : class
    {
        if (!File.Exists(percorso)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(percorso), Opzioni); }
        catch (JsonException) { return null; /* file rotto: si riparte dai valori di base, il file resta */ }
    }

    /// <summary>Scrive prima in un file accanto e poi lo mette al posto del vecchio: mai un file mezzo scritto.</summary>
    public static void Scrivi<T>(string percorso, T valore)
    {
        var temporaneo = percorso + ".nuovo";
        File.WriteAllText(temporaneo, JsonSerializer.Serialize(valore, Opzioni), new UTF8Encoding(false));
        File.Move(temporaneo, percorso, overwrite: true);
    }
}
