using System.Text;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// Quello che serve per caricare il video da YouTube Studio: miniatura, titolo, descrizione e tag.
/// Il programma prepara soltanto: caricare e pubblicare lo decide chi lo usa.
/// </summary>
public sealed record PaccoYouTube(string Titolo, string Descrizione, IReadOnlyList<string> Tag)
{
    public const string Visibilita = "Privato";
    public bool ContenutiSintetici { get; init; } = true;

    /// <summary>I limiti di YouTube. Si controlla prima di scrivere qualsiasi file.</summary>
    public void Controlla()
    {
        if (string.IsNullOrWhiteSpace(Titolo)) throw new ErroreMontaggio("Manca il titolo.");
        if (Titolo.Length > 100) throw new ErroreMontaggio($"Il titolo ha {Titolo.Length} lettere: YouTube ne accetta 100.");
        if (Titolo.Contains('\n')) throw new ErroreMontaggio("Il titolo deve stare su una riga.");
        var byteDescrizione = Encoding.UTF8.GetByteCount(Descrizione);
        if (byteDescrizione > 5000) throw new ErroreMontaggio($"La descrizione è troppo lunga: {byteDescrizione} su 5000 (le lettere accentate contano doppio).");
        // Un tag con uno spazio conta anche le virgolette che YouTube gli mette intorno.
        var tag = Tag.Sum(t => t.Length + (t.Contains(' ') ? 2 : 0)) + Math.Max(0, Tag.Count - 1);
        if (tag > 500) throw new ErroreMontaggio($"I tag sono troppo lunghi: {tag} lettere su 500.");
        if (Tag.Any(t => t.Contains(','))) throw new ErroreMontaggio("Un tag non può avere una virgola.");
        foreach (var (dove, testo) in new[] { ("Nel titolo", Titolo), ("Nella descrizione", Descrizione), ("Nei tag", string.Join(' ', Tag)) })
        {
            if (testo.AsSpan().ContainsAny('<', '>')) throw new ErroreMontaggio($"{dove} non si possono usare i segni < e >.");
        }
    }

    /// <summary>Scrive il pacchetto in una cartella nuova. «video» può essere un file che sta ancora nascendo lì dentro.</summary>
    public void Scrivi(string cartella, string video, byte[] miniatura)
    {
        File.WriteAllBytes(Path.Combine(cartella, "miniatura.jpg"), miniatura);
        Testo("titolo.txt", Titolo);
        Testo("descrizione.txt", Descrizione);
        Testo("tag.txt", string.Join(", ", Tag));
        Json.Scrivi(Path.Combine(cartella, "upload.json"), new Dictionary<string, object>
        {
            ["titolo"] = Titolo, ["descrizione"] = Descrizione, ["tag"] = string.Join(", ", Tag), ["file"] = video,
            ["miniatura"] = "miniatura.jpg", ["contenuti_sintetici"] = ContenutiSintetici, ["per_bambini"] = false, ["visibilita"] = Visibilita,
        });

        void Testo(string nome, string s) => File.WriteAllText(Path.Combine(cartella, nome), s, new UTF8Encoding(false));
    }

    /// <summary>La miniatura 1280×720. Un video verticale o quadrato sta intero, con il nero ai lati.</summary>
    public static byte[] Miniatura(Progetto p, int fotogramma)
    {
        using var sorgenti = new Sorgenti(null); // gli originali, non le copie leggere
        var scala = Math.Min(1280.0 / p.Larghezza, 720.0 / p.Altezza);
        using var quadro = new SKBitmap(new SKImageInfo((int)Math.Round(p.Larghezza * scala), (int)Math.Round(p.Altezza * scala), SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var tela = new SKCanvas(quadro)) new Compositore(p, sorgenti).Disegna(tela, quadro.Width, quadro.Height, fotogramma);
        return InCornice(quadro);
    }

    /// <summary>Una miniatura da un'immagine scelta: riempie il quadro.</summary>
    public static byte[] Miniatura(string immagine)
    {
        using var letta = SKBitmap.Decode(immagine) ?? throw new ErroreMontaggio($"«{Path.GetFileName(immagine)}» non è un'immagine che so leggere.");
        return InCornice(letta, riempi: true);
    }

    private static byte[] InCornice(SKBitmap b, bool riempi = false)
    {
        using var cornice = new SKBitmap(new SKImageInfo(1280, 720, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var tela = new SKCanvas(cornice))
        {
            tela.Clear(SKColors.Black);
            float x = 1280f / b.Width, y = 720f / b.Height, s = riempi ? Math.Max(x, y) : Math.Min(x, y);
            using var immagine = SKImage.FromBitmap(b);
            tela.DrawImage(immagine, SKRect.Create((1280 - b.Width * s) / 2, (720 - b.Height * s) / 2, b.Width * s, b.Height * s), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        // YouTube accetta al massimo 2 MB.
        for (var qualita = 92; ; qualita -= 8)
        {
            using var dati = cornice.Encode(SKEncodedImageFormat.Jpeg, qualita);
            if (dati.Size < 1_900_000 || qualita < 40) return dati.ToArray();
        }
    }
}
