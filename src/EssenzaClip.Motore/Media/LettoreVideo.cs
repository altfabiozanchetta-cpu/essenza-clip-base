using System.Globalization;
using EssenzaClip.Motore.Modello;
using FFmpeg.AutoGen.Abstractions;

namespace EssenzaClip.Motore.Media;

/// <summary>Un'immagine in memoria, BGRA. Vale solo fino alla prossima richiesta allo stesso lettore.</summary>
public readonly record struct Quadro(nint Dati, int Larghezza, int Altezza, int Passo);

/// <summary>
/// Legge un video e dà l'immagine che si vede in un certo istante: l'ultimo fotogramma cominciato.
/// Così vanno bene anche i video del telefono a velocità variabile. Raddrizza i video girati e porta l'HDR ai colori normali.
/// Non è fatto per più thread insieme: ognuno usa il suo.
/// </summary>
public sealed unsafe class LettoreVideo : IDisposable
{
    /// <summary>Tolleranza sugli arrotondamenti dei tempi nei file.</summary>
    private const double Tolleranza = 0.002;
    /// <summary>Più avanti di così conviene saltare invece di leggere tutto in mezzo.</summary>
    private const double SogliaSalto = 1.0;

    private readonly string _percorso;
    private readonly int _larghezzaMassima, _altezzaMassima;
    private AVFormatContext* _file;
    private AVCodecContext* _decodificatore;
    private AVPacket* _pacchetto;
    private AVFrame* _corrente, _prossimo, _pronto, _mostrato;
    private AVFilterGraph* _grafo;
    private AVFilterContext* _ingresso, _uscita;
    private (int, int, int, int, int) _formatoGrafo;
    private readonly int _flusso;
    private readonly double _base, _origine;
    private double _tempoCorrente, _tempoProssimo;
    private bool _haCorrente, _haProssimo, _fine, _svuota, _convertito;
    /// <summary>Vero se quel fotogramma è il primo del file: più indietro non c'è nulla da cercare.</summary>
    private bool _primoCorrente, _primoProssimo = true;

    /// <summary>Misure come si vedono: già raddrizzate e con i pixel quadrati.</summary>
    public int Larghezza { get; }
    public int Altezza { get; }
    public int Rotazione { get; }
    public bool Hdr { get; }
    /// <summary>Misure delle immagini che dà (mai più grandi del video).</summary>
    public int LarghezzaUscita { get; }
    public int AltezzaUscita { get; }

    /// <param name="larghezzaMassima">Le immagini escono rimpicciolite per stare in questo riquadro (0 = misura piena).</param>
    public LettoreVideo(string percorso, int larghezzaMassima = 0, int altezzaMassima = 0)
    {
        _percorso = percorso;
        _file = Libreria.Apri(percorso);
        try
        {
            _flusso = ffmpeg.av_find_best_stream(_file, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, null, 0);
            if (_flusso < 0) throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» non ha immagini.");
            for (var i = 0; i < _file->nb_streams; i++)
                if (i != _flusso) _file->streams[i]->discard = AVDiscard.AVDISCARD_ALL;
            var s = _file->streams[_flusso];
            _base = Libreria.Secondi(s->time_base);
            _origine = Libreria.Origine(_file);
            _decodificatore = Libreria.ApriDecodificatore(s, percorso);

            var v = Misura(_file, s);
            (Larghezza, Altezza, Rotazione, Hdr) = v;
            var scala = 1.0;
            if (larghezzaMassima > 0) scala = Math.Min(scala, (double)larghezzaMassima / Larghezza);
            if (altezzaMassima > 0) scala = Math.Min(scala, (double)altezzaMassima / Altezza);
            LarghezzaUscita = Math.Max(2, (int)Math.Round(Larghezza * scala));
            AltezzaUscita = Math.Max(2, (int)Math.Round(Altezza * scala));
            (_larghezzaMassima, _altezzaMassima) = Rotazione % 180 == 0 ? (LarghezzaUscita, AltezzaUscita) : (AltezzaUscita, LarghezzaUscita);

            _pacchetto = ffmpeg.av_packet_alloc();
            _corrente = ffmpeg.av_frame_alloc();
            _prossimo = ffmpeg.av_frame_alloc();
            _pronto = ffmpeg.av_frame_alloc();
        }
        catch { Dispose(); throw; }
    }

    internal static (int Larghezza, int Altezza, int Rotazione, bool Hdr) Misura(AVFormatContext* f, AVStream* s)
    {
        var c = s->codecpar;
        var pixel = ffmpeg.av_guess_sample_aspect_ratio(f, s, null);
        var larghezza = pixel.num > 0 && pixel.den > 0 ? (int)Math.Round((double)c->width * pixel.num / pixel.den) : c->width;
        var altezza = c->height;

        var rotazione = 0;
        var lato = ffmpeg.av_packet_side_data_get(c->coded_side_data, c->nb_coded_side_data, AVPacketSideDataType.AV_PKT_DATA_DISPLAYMATRIX);
        if (lato != null)
        {
            var matrice = new int9();
            for (uint i = 0; i < 9; i++) matrice[i] = ((int*)lato->data)[i];
            var gradi = ffmpeg.av_display_rotation_get(in matrice);
            if (!double.IsNaN(gradi)) rotazione = ((int)Math.Round(-gradi / 90) * 90 % 360 + 360) % 360;
        }
        var hdr = c->color_trc is AVColorTransferCharacteristic.AVCOL_TRC_SMPTE2084 or AVColorTransferCharacteristic.AVCOL_TRC_ARIB_STD_B67;
        return rotazione % 180 == 0 ? (larghezza, altezza, rotazione, hdr) : (altezza, larghezza, rotazione, hdr);
    }

    // ───────────── All'indietro ─────────────

    /// <summary>I fotogrammi già letti prima di un certo istante, in ordine. Restano nel formato del video, che occupa poco.</summary>
    private readonly List<(nint Fotogramma, double Tempo)> _coda = [];
    /// <summary>Quando comincia il fotogramma dopo l'ultimo della coda.</summary>
    private double _dopoCoda;
    private bool _codaDallInizio;
    private const long CodaByte = 160_000_000;

    /// <summary>
    /// Come Leggi, per chi va all'indietro. I video si leggono solo in avanti da un fotogramma chiave: tornarci a ogni passo
    /// vorrebbe dire rileggere anche secondi interi ogni volta. Così se ne legge un pezzo e si consuma dalla fine.
    /// </summary>
    public Quadro LeggiIndietro(double secondi)
    {
        ObjectDisposedException.ThrowIf(_file == null, this);
        var t = Math.Max(0, secondi) + Tolleranza;
        if (_coda.Count == 0 || t >= _dopoCoda || (t < _coda[0].Tempo && !_codaDallInizio)) RiempiCoda(t);
        var i = Math.Max(0, _coda.FindLastIndex(x => x.Tempo <= t));
        var f = (AVFrame*)_coda[i].Fotogramma;
        if (_mostrato != f) Converti(f);
        return new Quadro((nint)_pronto->data[0], _pronto->width, _pronto->height, _pronto->linesize[0]);
    }

    private void RiempiCoda(double t)
    {
        SvuotaCoda();
        Salta(t);
        _codaDallInizio = true;
        while (_haProssimo || (!_fine && Decodifica()))
        {
            _haProssimo = true;
            // Anche se è già oltre: prima del primo fotogramma non c'è altro da mostrare.
            if (_tempoProssimo > t && _coda.Count > 0) break;
            if (_coda.Count == 0) _codaDallInizio = _primoProssimo;
            var peso = Math.Max(1, (long)_prossimo->width * _prossimo->height * 3 / 2);
            if (_coda.Count >= Math.Clamp(CodaByte / peso, 8, 60))
            {
                var primo = (AVFrame*)_coda[0].Fotogramma;
                ffmpeg.av_frame_free(&primo);
                _coda.RemoveAt(0);
                _codaDallInizio = false;
            }
            _coda.Add(((nint)ffmpeg.av_frame_clone(_prossimo), _tempoProssimo));
            _haProssimo = _primoProssimo = false;
        }
        if (_coda.Count == 0) throw new ErroreMontaggio($"«{Path.GetFileName(_percorso)}»: non si legge nessuna immagine.");
        _dopoCoda = _haProssimo ? _tempoProssimo : double.MaxValue;
    }

    private void SvuotaCoda()
    {
        foreach (var (f, _) in _coda) { var x = (AVFrame*)f; ffmpeg.av_frame_free(&x); }
        _coda.Clear();
        _mostrato = null;
    }

    /// <summary>L'immagine che si vede all'istante indicato. Prima dell'inizio dà la prima, dopo la fine l'ultima.</summary>
    public Quadro Leggi(double secondi)
    {
        ObjectDisposedException.ThrowIf(_file == null, this);
        var t = Math.Max(0, secondi) + Tolleranza;
        // Si torna ad andare avanti: la coda aveva spostato il punto di lettura.
        if (_coda.Count > 0) { SvuotaCoda(); Salta(t); }

        var indietro = _haCorrente && t < _tempoCorrente && !_primoCorrente;
        var lontano = !_fine && t > (_haProssimo ? _tempoProssimo : _haCorrente ? _tempoCorrente : 0) + SogliaSalto;
        if (indietro || lontano) Salta(t);

        while (true)
        {
            if (!_haProssimo && !_fine) _haProssimo = Decodifica();
            if (!_haProssimo || (_haCorrente && _tempoProssimo > t)) break;
            var scambio = _corrente;
            _corrente = _prossimo;
            _prossimo = scambio;
            _tempoCorrente = _tempoProssimo;
            (_primoCorrente, _primoProssimo) = (_primoProssimo, false);
            _haCorrente = true;
            _haProssimo = false;
            _convertito = false;
        }
        if (!_haCorrente) throw new ErroreMontaggio($"«{Path.GetFileName(_percorso)}»: non si legge nessuna immagine.");
        if (!_convertito) Converti(_corrente);
        return new Quadro((nint)_pronto->data[0], _pronto->width, _pronto->height, _pronto->linesize[0]);
    }

    private void Salta(double t)
    {
        // Si salta al fotogramma chiave prima di t. Se il file ha un indice impreciso si arriva dopo: si riprova più indietro.
        foreach (var margine in (ReadOnlySpan<double>)[0, 2, 10, double.MaxValue])
        {
            var meta = Math.Max(0, t - margine);
            var tempo = (long)((meta + _origine) / _base);
            if (ffmpeg.av_seek_frame(_file, _flusso, tempo, ffmpeg.AVSEEK_FLAG_BACKWARD) < 0)
                ffmpeg.av_seek_frame(_file, -1, meta == 0 ? long.MinValue / 2 : (long)((meta + _origine) * ffmpeg.AV_TIME_BASE), ffmpeg.AVSEEK_FLAG_BACKWARD);
            ffmpeg.avcodec_flush_buffers(_decodificatore);
            _haCorrente = _fine = _svuota = _convertito = false;
            _primoProssimo = meta == 0;
            _haProssimo = Decodifica();
            if ((_haProssimo && _tempoProssimo <= t) || meta == 0) return;
        }
    }

    /// <summary>Decodifica il prossimo fotogramma in _prossimo. Falso alla fine del file.</summary>
    private bool Decodifica()
    {
        while (true)
        {
            var esito = ffmpeg.avcodec_receive_frame(_decodificatore, _prossimo);
            if (esito == 0)
            {
                var pts = _prossimo->best_effort_timestamp;
                if (pts == ffmpeg.AV_NOPTS_VALUE) _tempoProssimo = _haCorrente ? _tempoCorrente + 1.0 / 30 : 0;
                else _tempoProssimo = pts * _base - _origine;
                return true;
            }
            if (esito == ffmpeg.AVERROR_EOF) { _fine = true; return false; }
            if (esito != ffmpeg.AVERROR(ffmpeg.EAGAIN)) continue; // un fotogramma rovinato si salta
            if (_svuota) { _fine = true; return false; }

            var letto = ffmpeg.av_read_frame(_file, _pacchetto);
            if (letto < 0)
            {
                _svuota = true;
                ffmpeg.avcodec_send_packet(_decodificatore, null);
                continue;
            }
            if (_pacchetto->stream_index == _flusso) ffmpeg.avcodec_send_packet(_decodificatore, _pacchetto);
            ffmpeg.av_packet_unref(_pacchetto);
        }
    }

    // ───────────── Dal formato del video a BGRA ─────────────

    private void Converti(AVFrame* f)
    {
        // I video senza indicazione di colore: in HD è quasi sempre BT.709, sotto BT.601.
        if (f->colorspace == AVColorSpace.AVCOL_SPC_UNSPECIFIED && !Rgb(f))
            f->colorspace = f->height >= 720 || f->width >= 1280 ? AVColorSpace.AVCOL_SPC_BT709 : AVColorSpace.AVCOL_SPC_SMPTE170M;

        var formato = (f->width, f->height, f->format, (int)f->colorspace, (int)f->color_range);
        if (_grafo == null || formato != _formatoGrafo) CreaGrafo(f, formato);

        ffmpeg.av_frame_unref(_pronto);
        Libreria.Controlla(ffmpeg.av_buffersrc_add_frame_flags(_ingresso, f, 8 /* AV_BUFFERSRC_FLAG_KEEP_REF */), "Conversione dell'immagine");
        Libreria.Controlla(ffmpeg.av_buffersink_get_frame(_uscita, _pronto), "Conversione dell'immagine");
        _convertito = true;
        _mostrato = f;
    }

    private static bool Rgb(AVFrame* f)
    {
        var d = ffmpeg.av_pix_fmt_desc_get((AVPixelFormat)f->format);
        return d != null && (d->flags & ffmpeg.AV_PIX_FMT_FLAG_RGB) != 0;
    }

    private void CreaGrafo(AVFrame* f, (int, int, int, int, int) formato)
    {
        if (_grafo != null) { var vecchio = _grafo; ffmpeg.avfilter_graph_free(&vecchio); _grafo = null; }
        _grafo = ffmpeg.avfilter_graph_alloc();
        AVFilterContext* ingresso = null, uscita = null;

        var argomenti = string.Create(CultureInfo.InvariantCulture,
            $"video_size={f->width}x{f->height}:pix_fmt={f->format}:time_base=1/1000:pixel_aspect=1/1:colorspace={(int)f->colorspace}:range={(int)f->color_range}");
        Libreria.Controlla(ffmpeg.avfilter_graph_create_filter(&ingresso, ffmpeg.avfilter_get_by_name("buffer"), "ingresso", argomenti, null, _grafo), "Filtro");
        Libreria.Controlla(ffmpeg.avfilter_graph_create_filter(&uscita, ffmpeg.avfilter_get_by_name("buffersink"), "uscita", null, null, _grafo), "Filtro");

        var passi = new List<string> { $"scale={_larghezzaMassima}:{_altezzaMassima}:flags=bicubic+accurate_rnd+full_chroma_int" };
        if (Hdr)
        {
            // L'HDR ha luci più forti di quelle di uno schermo normale: si portano a lineare, si comprimono, si torna a BT.709.
            passi.Add("format=yuv420p10le");
            passi.Add("zscale=transfer=linear:npl=203");
            passi.Add("format=gbrpf32le");
            passi.Add("zscale=primaries=bt709");
            passi.Add("tonemap=tonemap=mobius:desat=0");
            passi.Add("zscale=transfer=bt709:matrix=bt709:range=limited");
            passi.Add("format=yuv444p");
            passi.Add("scale=flags=bicubic+accurate_rnd+full_chroma_int");
        }
        passi.Add("format=bgra");
        passi.AddRange(Rotazione switch { 90 => ["transpose=clock"], 180 => ["hflip", "vflip"], 270 => ["transpose=cclock"], _ => Array.Empty<string>() });

        AVFilterInOut* uscite = ffmpeg.avfilter_inout_alloc(), ingressi = ffmpeg.avfilter_inout_alloc();
        uscite->name = ffmpeg.av_strdup("in"); uscite->filter_ctx = ingresso; uscite->pad_idx = 0; uscite->next = null;
        ingressi->name = ffmpeg.av_strdup("out"); ingressi->filter_ctx = uscita; ingressi->pad_idx = 0; ingressi->next = null;
        var esito = ffmpeg.avfilter_graph_parse_ptr(_grafo, string.Join(",", passi), &ingressi, &uscite, null);
        ffmpeg.avfilter_inout_free(&ingressi);
        ffmpeg.avfilter_inout_free(&uscite);
        Libreria.Controlla(esito, "Filtro dell'immagine");
        Libreria.Controlla(ffmpeg.avfilter_graph_config(_grafo, null), "Filtro dell'immagine");
        _ingresso = ingresso;
        _uscita = uscita;
        _formatoGrafo = formato;
    }

    public void Dispose()
    {
        SvuotaCoda();
        if (_grafo != null) { var g = _grafo; ffmpeg.avfilter_graph_free(&g); _grafo = null; }
        if (_corrente != null) { var x = _corrente; ffmpeg.av_frame_free(&x); _corrente = null; }
        if (_prossimo != null) { var x = _prossimo; ffmpeg.av_frame_free(&x); _prossimo = null; }
        if (_pronto != null) { var x = _pronto; ffmpeg.av_frame_free(&x); _pronto = null; }
        if (_pacchetto != null) { var x = _pacchetto; ffmpeg.av_packet_free(&x); _pacchetto = null; }
        if (_decodificatore != null) { var x = _decodificatore; ffmpeg.avcodec_free_context(&x); _decodificatore = null; }
        if (_file != null) { var x = _file; ffmpeg.avformat_close_input(&x); _file = null; }
        GC.SuppressFinalize(this);
    }

    ~LettoreVideo() => Dispose();
}
