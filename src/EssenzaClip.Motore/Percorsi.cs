namespace EssenzaClip.Motore;

/// <summary>
/// Dove Essenza Clip tiene le sue cose: impostazioni, montaggi da recuperare e registro.
/// Non in AppData: Claude Desktop vede una copia privata di AppData.
/// Si cambia con la variabile ESSENZA_CLIP_CARTELLA (la usano le prove).
/// </summary>
public static class Percorsi
{
    private static string? _radice;

    public static string Radice
    {
        get
        {
            if (_radice is null)
            {
                var daVariabile = Environment.GetEnvironmentVariable("ESSENZA_CLIP_CARTELLA");
                _radice = string.IsNullOrWhiteSpace(daVariabile)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "EssenzaClip")
                    : daVariabile;
                Directory.CreateDirectory(_radice);
            }
            return _radice;
        }
    }

    /// <summary>Solo per le prove: cambia la cartella senza toccare la variabile d'ambiente.</summary>
    public static void Imposta(string cartella)
    {
        Directory.CreateDirectory(cartella);
        _radice = cartella;
    }

    public static string Impostazioni => Path.Combine(Radice, "impostazioni.json");
    /// <summary>I montaggi che l'utente non ha ancora salvato con un nome.</summary>
    public static string Recupero => Path.Combine(Radice, "recupero");
    public static string Registro => Path.Combine(Radice, "registro.txt");
}
