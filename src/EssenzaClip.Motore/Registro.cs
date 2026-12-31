namespace EssenzaClip.Motore;

/// <summary>
/// Il registro delle azioni (registro.txt): chi ha fatto cosa e quando.
/// Una riga per azione, mai il testo dei documenti.
/// </summary>
public static class Registro
{
    private static readonly Lock _blocco = new();

    public static void Scrivi(string chi, string azione)
    {
        var riga = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {chi,-8}  {azione.ReplaceLineEndings(" ")}{Environment.NewLine}";
        lock (_blocco)
        {
            try { File.AppendAllText(Percorsi.Registro, riga); }
            catch (IOException) { /* il registro non deve mai fermare il programma */ }
        }
    }

    public static IReadOnlyList<string> Ultime(int quante)
    {
        lock (_blocco)
        {
            if (!File.Exists(Percorsi.Registro)) return [];
            var righe = File.ReadAllLines(Percorsi.Registro);
            return righe.Skip(Math.Max(0, righe.Length - quante)).ToArray();
        }
    }
}
