using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace EssenzaClip.Motore.Modello;

/// <summary>Un errore da dire all'utente o a Claude con parole semplici.</summary>
public sealed class ErroreMontaggio(string messaggio) : Exception(messaggio);

public enum TipoMateriale { Video, Immagine, Audio }

public enum ModoInquadratura
{
    /// <summary>Riempie tutto il quadro: quello che avanza si ritaglia.</summary>
    Riempi,
    /// <summary>Si vede tutto: dove manca ci sono bande nere.</summary>
    Adatta,
}

public enum Angolo { BassoSinistra, BassoDestra, AltoSinistra, AltoDestra, Centro }

/// <summary>
/// Un montaggio intero. Non si modifica mai: ogni comando ne crea uno nuovo (così annullare è sicuro).
/// Tutti i tempi sono in fotogrammi interi del progetto.
/// </summary>
public sealed record Progetto
{
    public const int VersioneAttuale = 10; // 2: testi, stili e movimenti di camera; 3: copione; 4: clip nel copione; 5: alternative; 6: confini delle riprese; 7: transizioni; 8: colore e forza delle transizioni; 9: clip in trasparenza; 10: al contrario, accelerazione e super still

    public int Versione { get; init; } = VersioneAttuale;
    public string Nome { get; init; } = "Senza nome";
    public int Larghezza { get; init; } = 1920;
    public int Altezza { get; init; } = 1080;
    /// <summary>Fotogrammi al secondo. Solo valori che dividono 48000: a ogni fotogramma corrisponde un numero intero di campioni audio.</summary>
    public int Fps { get; init; } = 30;
    /// <summary>La dissolvenza data alle clip nuove, in fotogrammi (0 = stacco netto).</summary>
    public int DissolvenzaNuove { get; init; }
    /// <summary>Che passaggio è, per le clip nuove e per le riprese che non ne hanno uno loro.</summary>
    public Transizione TransizioneNuove { get; init; } = new();
    /// <summary>Entrata dal nero e uscita al nero di tutto il video, in fotogrammi.</summary>
    public int DalNero { get; init; }
    public int AlNero { get; init; }
    /// <summary>L'ultimo numero usato per gli identificativi: non si riusano mai.</summary>
    public int Contatore { get; init; }

    public ImmutableList<Materiale> Materiali { get; init; } = [];
    public ImmutableList<ClipVideo> Video { get; init; } = [];
    public ImmutableList<ClipAudio> Audio { get; init; } = [];
    public ImmutableList<ClipGrafica> Grafica { get; init; } = [];
    public ImmutableList<ClipTesto> Testi { get; init; } = [];
    /// <summary>Le clip che emergono sopra le scene, in ordine di tempo. Mai due insieme.</summary>
    public ImmutableList<ClipTrasparente> Trasparenze { get; init; } = [];
    /// <summary>Gli stili usati in questo progetto: viaggiano con lui.</summary>
    public ImmutableList<StileTesto> Stili { get; init; } = [];
    /// <summary>La storia da raccontare, scena per scena. Vuoto = questo montaggio non lo usa.</summary>
    public Copione? Copione { get; init; }
    /// <summary>I testi servono solo a chi monta: nel video non si vedono.</summary>
    public bool TestiGuida { get; init; }
    /// <summary>Lo accende solo lo storyboard: si vedono anche le trasparenze ancora senza clip.</summary>
    [JsonIgnore] public bool Segnaposti { get; init; }

    public Materiale Materiale(string id) =>
        Materiali.Find(m => m.Id == id) ?? throw new ErroreMontaggio($"Il materiale «{id}» non c'è in questo progetto.");

    public int IndiceClip(string id)
    {
        var i = Video.FindIndex(c => c.Id == id);
        return i >= 0 ? i : throw new ErroreMontaggio($"La clip «{id}» non c'è nella traccia video.");
    }

    public int Fotogrammi(double secondi) => (int)Math.Round(secondi * Fps);
    public double Secondi(long fotogrammi) => (double)fotogrammi / Fps;
}

/// <summary>Un file usato nel montaggio. Il file non si tocca mai.</summary>
public sealed record Materiale
{
    public required string Id { get; init; }
    public required TipoMateriale Tipo { get; init; }
    public required string Percorso { get; init; }
    /// <summary>Lo stesso file visto dalla cartella del progetto: se si sposta tutto insieme, si ritrova.</summary>
    public string? PercorsoRelativo { get; init; }
    /// <summary>Durata in secondi (0 per le immagini).</summary>
    public double Durata { get; init; }
    public int Larghezza { get; init; }
    public int Altezza { get; init; }
    public bool HaAudio { get; init; }

    [JsonIgnore] public string NomeFile => Path.GetFileName(Percorso);

    /// <summary>Quanti fotogrammi del progetto ci stanno. Le immagini non finiscono mai.</summary>
    public int Fotogrammi(int fps) => Tipo == TipoMateriale.Immagine ? int.MaxValue / 4 : (int)Math.Floor(Durata * fps + 0.02);
}

/// <summary>Come il materiale sta nel quadro. Centro in frazioni del materiale (0 = sinistra/alto, 1 = destra/basso).</summary>
public sealed record Inquadratura
{
    public ModoInquadratura Modo { get; init; } = ModoInquadratura.Riempi;
    public double CentroX { get; init; } = 0.5;
    public double CentroY { get; init; } = 0.5;
    /// <summary>1 = niente ingrandimento; 2 = si vede metà larghezza.</summary>
    public double Zoom { get; init; } = 1;
}

/// <summary>Un pezzo della traccia video. Le clip stanno attaccate: la posizione viene dall'ordine, non si scrive.</summary>
public sealed record ClipVideo
{
    public required string Id { get; init; }
    public required string Materiale { get; init; }
    /// <summary>Da dove si comincia a leggere il materiale.</summary>
    public int Inizio { get; init; }
    /// <summary>Quanto dura sulla linea del tempo.</summary>
    public required int Durata { get; init; }
    /// <summary>1 = normale, 0,85 = rallentata del 15%.</summary>
    public double Velocita { get; init; } = 1;
    /// <summary>Si parte da «Inizio» e si torna indietro nel file.</summary>
    public bool AlContrario { get; init; }
    /// <summary>Se cambia passo per strada: vedi <see cref="Modello.Andatura"/>.</summary>
    public double Accelerazione { get; init; }
    /// <summary>Una parte resta sospesa mentre il resto si muove.</summary>
    public SuperStill? Still { get; init; }
    /// <summary>Quanto dura il passaggio dalla clip prima, di qualunque tipo. Sulla prima clip non ha effetto, ma si tiene per quando si sposta.</summary>
    public int Dissolvenza { get; init; }
    public Transizione Transizione { get; init; } = new();
    public Inquadratura Inquadratura { get; init; } = new();
    public Movimento Movimento { get; init; } = new();
    public double Volume { get; init; } = 1;
    public bool Muta { get; init; }
    /// <summary>Se il file finisce prima della clip, resta fermo l'ultimo fotogramma. Serve alle clip del copione, che devono riempire la loro ripresa.</summary>
    public bool FermaInFondo { get; init; }

    [JsonIgnore] public Andatura Andatura => new(Velocita, AlContrario, Accelerazione);
    /// <summary>Quanti fotogrammi del materiale consuma.</summary>
    [JsonIgnore] public int Consumo => Andatura.Consumo(Durata);
}

/// <summary>Musica o voce, su una traccia a parte.</summary>
public sealed record ClipAudio
{
    public required string Id { get; init; }
    public required string Materiale { get; init; }
    /// <summary>Dove comincia sulla linea del tempo.</summary>
    public int Da { get; init; }
    public int Inizio { get; init; }
    public required int Durata { get; init; }
    public double Volume { get; init; } = 1;
    public int Entrata { get; init; }
    public int Uscita { get; init; }
}

/// <summary>Logo o immagine sopra il video.</summary>
public sealed record ClipGrafica
{
    public required string Id { get; init; }
    public required string Materiale { get; init; }
    public int Da { get; init; }
    /// <summary>Vuoto = fino alla fine del video, anche se il video cambia.</summary>
    public int? Durata { get; init; }
    public Angolo Posizione { get; init; } = Angolo.BassoSinistra;
    /// <summary>Altezza e margine in frazioni dell'altezza del video.</summary>
    public double Altezza { get; init; } = 0.12;
    public double Margine { get; init; } = 0.03;
    public double Opacita { get; init; } = 1;
    public bool Ombra { get; init; } = true;
    public int Entrata { get; init; }
    public int Uscita { get; init; }
}
