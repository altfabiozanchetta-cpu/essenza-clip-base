using System.Runtime.InteropServices;
using EssenzaClip.Motore.Modello;
using FFmpeg.AutoGen.Abstractions;
using Microsoft.Win32.SafeHandles;

namespace EssenzaClip.Motore.Media;

/// <summary>
/// L'audio di un file, già tutto decodificato: 48000 campioni al secondo, stereo, numeri con la virgola.
/// Si prepara una volta sola (Estrai) e poi si legge da qualsiasi punto, preciso al campione:
/// saltare dentro un mp3 non è mai preciso, e i tempi si sposterebbero.
/// </summary>
public sealed unsafe class OndaAudio : IDisposable
{
    public const int Frequenza = 48000;
    public const int Canali = 2;
    private const int ByteCampione = Canali * sizeof(float);

    private readonly SafeFileHandle _file;
    public long Campioni { get; }

    public OndaAudio(string percorsoF32)
    {
        _file = File.OpenHandle(percorsoF32, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, FileOptions.RandomAccess);
        Campioni = RandomAccess.GetLength(_file) / ByteCampione;
    }

    /// <summary>Legge da «primo» (un campione = sinistra + destra). Fuori dal file c'è silenzio.</summary>
    public void Leggi(long primo, Span<float> dove)
    {
        dove.Clear();
        var quanti = dove.Length / Canali;
        var salta = primo < 0 ? (int)Math.Min(quanti, -primo) : 0;
        var utili = Math.Min(quanti - salta, Campioni - (primo + salta));
        if (utili <= 0) return;
        var byteDove = MemoryMarshal.AsBytes(dove.Slice(salta * Canali, (int)utili * Canali));
        var posto = (primo + salta) * ByteCampione;
        while (byteDove.Length > 0)
        {
            var letti = RandomAccess.Read(_file, byteDove, posto);
            if (letti == 0) return;
            byteDove = byteDove[letti..];
            posto += letti;
        }
    }

    public void Dispose() => _file.Dispose();

    /// <summary>Decodifica tutto l'audio di un file. I buchi diventano silenzio, così resta a tempo con le immagini.</summary>
    public static void Estrai(string percorso, string destinazione, CancellationToken stop = default)
    {
        var f = Libreria.Apri(percorso);
        AVCodecContext* c = null;
        AVPacket* pacchetto = ffmpeg.av_packet_alloc();
        AVFrame* quadro = ffmpeg.av_frame_alloc();
        SwrContext* swr = null;
        try
        {
            var flusso = ffmpeg.av_find_best_stream(f, AVMediaType.AVMEDIA_TYPE_AUDIO, -1, -1, null, 0);
            if (flusso < 0) throw new ErroreMontaggio($"«{Path.GetFileName(percorso)}» non ha audio.");
            for (var i = 0; i < f->nb_streams; i++)
                if (i != flusso) f->streams[i]->discard = AVDiscard.AVDISCARD_ALL;
            var s = f->streams[flusso];
            var unita = Libreria.Secondi(s->time_base);
            var origine = Libreria.Origine(f);
            c = Libreria.ApriDecodificatore(s, percorso);

            using var uscita = new FileStream(destinazione, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
            var blocco = new float[Frequenza * Canali];
            long scritti = 0;
            var primo = true;
            (int, int, int) formato = default;

            void Silenzio(long campioni)
            {
                var zeri = new byte[Math.Min(campioni, Frequenza) * ByteCampione];
                for (var b = campioni * ByteCampione; b > 0; b -= zeri.Length)
                    uscita.Write(zeri, 0, (int)Math.Min(b, zeri.Length));
                scritti += campioni;
            }

            // salta: campioni da buttare all'inizio (audio che comincia prima delle immagini)
            void Converti(AVFrame* q, long salta)
            {
                var posto = (int)(q == null ? Frequenza : ffmpeg.av_rescale_rnd(ffmpeg.swr_get_delay(swr, q->sample_rate) + q->nb_samples, Frequenza, q->sample_rate, AVRounding.AV_ROUND_UP)) + 64;
                if (blocco.Length < posto * Canali) blocco = new float[posto * Canali];
                fixed (float* b = blocco)
                {
                    var dove = (byte*)b;
                    var fatti = Libreria.Controlla(ffmpeg.swr_convert(swr, &dove, posto, q == null ? null : q->extended_data, q == null ? 0 : q->nb_samples), "Audio");
                    var via = (int)Math.Min(salta, fatti);
                    uscita.Write(MemoryMarshal.AsBytes(blocco.AsSpan(via * Canali, (fatti - via) * Canali)));
                    scritti += fatti - via;
                }
            }

            void Ricevi()
            {
                while (true)
                {
                    var esito = ffmpeg.avcodec_receive_frame(c, quadro);
                    if (esito == ffmpeg.AVERROR_EOF || esito == ffmpeg.AVERROR(ffmpeg.EAGAIN)) return;
                    if (esito < 0) continue;

                    var nuovo = (quadro->sample_rate, quadro->format, quadro->ch_layout.nb_channels);
                    if (swr == null || nuovo != formato)
                    {
                        if (swr != null) { Converti(null, 0); var v = swr; ffmpeg.swr_free(&v); swr = null; }
                        AVChannelLayout stereo;
                        ffmpeg.av_channel_layout_default(&stereo, Canali);
                        if (quadro->ch_layout.order == AVChannelOrder.AV_CHANNEL_ORDER_UNSPEC)
                            ffmpeg.av_channel_layout_default(&quadro->ch_layout, quadro->ch_layout.nb_channels);
                        SwrContext* n = null;
                        Libreria.Controlla(ffmpeg.swr_alloc_set_opts2(&n, &stereo, AVSampleFormat.AV_SAMPLE_FMT_FLT, Frequenza,
                            &quadro->ch_layout, (AVSampleFormat)quadro->format, quadro->sample_rate, 0, null), "Audio");
                        Libreria.Controlla(ffmpeg.swr_init(n), "Audio");
                        swr = n;
                        formato = nuovo;
                    }

                    long salta = 0;
                    if (quadro->best_effort_timestamp != ffmpeg.AV_NOPTS_VALUE)
                    {
                        // Dove dovrebbe stare questo pezzo, e dove siamo arrivati. Scarti sotto i 20 ms sono arrotondamenti del file.
                        var atteso = (long)Math.Round((quadro->best_effort_timestamp * unita - origine) * Frequenza);
                        var scarto = atteso - (scritti + ffmpeg.swr_get_delay(swr, Frequenza));
                        if (scarto > (primo ? 0 : Frequenza / 50)) Silenzio(scarto);
                        else if (scarto < (primo ? 0 : -Frequenza / 50)) salta = -scarto;
                    }
                    primo = false;
                    Converti(quadro, salta);
                    ffmpeg.av_frame_unref(quadro);
                }
            }

            while (ffmpeg.av_read_frame(f, pacchetto) >= 0)
            {
                stop.ThrowIfCancellationRequested();
                if (pacchetto->stream_index == flusso && ffmpeg.avcodec_send_packet(c, pacchetto) >= 0) Ricevi();
                ffmpeg.av_packet_unref(pacchetto);
            }
            ffmpeg.avcodec_send_packet(c, null);
            Ricevi();
            if (swr != null) Converti(null, 0);
        }
        finally
        {
            // Le copie servono perché C# non dà l'indirizzo di variabili usate anche nelle funzioni interne.
            if (swr != null) { var v = swr; ffmpeg.swr_free(&v); }
            if (c != null) { var v = c; ffmpeg.avcodec_free_context(&v); }
            var q = quadro;
            ffmpeg.av_frame_free(&q);
            ffmpeg.av_packet_free(&pacchetto);
            ffmpeg.avformat_close_input(&f);
        }
    }
}
