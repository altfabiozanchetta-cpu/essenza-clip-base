using System.Diagnostics;
using System.Runtime.InteropServices;
using EssenzaClip.Motore.Media;
using EssenzaClip.Motore.Modello;
using NAudio.Wave;
using SkiaSharp;

namespace EssenzaClip.Motore.Uscita;

/// <summary>
/// L'anteprima: compone i fotogrammi in anticipo e li mostra a tempo con il suono.
/// L'orologio è la scheda audio: se il disegno resta indietro si salta un fotogramma, il suono non si ferma mai.
/// </summary>
public sealed class Riproduttore : IDisposable
{
    private const int Quadri = 8;

    private readonly CopieLeggere _copie;
    private readonly Thread _lavoro;
    private readonly Lock _blocco = new();
    private readonly AutoResetEvent _sveglia = new(false);
    private readonly Queue<(int Fotogramma, SKBitmap Quadro)> _pronti = new();
    private readonly Stack<SKBitmap> _liberi = new();
    private SKBitmap? _inMostra;

    private Progetto _progetto;
    private int _versione;
    private int _richiesto;
    private string? _intero;
    private bool _inMoto, _chiudi;
    private Uscita? _uscita;
    private long _campionePartenza;
    private int _inizioCorsa;
    private int? _fino;

    public int Larghezza { get; private set; }
    public int Altezza { get; private set; }
    public int Mostrati { get; private set; }
    public int Saltati { get; private set; }

    /// <summary>C'è un'immagine nuova da prendere con Prendi (avvisa dal thread che compone).</summary>
    public event Action? Pronto;
    /// <summary>La riproduzione è arrivata in fondo.</summary>
    public event Action? Finito;
    /// <summary>Un file non si legge: il messaggio è già in parole semplici.</summary>
    public event Action<string>? Errore;

    public Riproduttore(Progetto progetto, CopieLeggere copie, int latoMassimo = CopieLeggere.LatoLungo)
    {
        _copie = copie;
        _progetto = progetto;
        _latoMassimo = latoMassimo;
        Misura(progetto);
        _lavoro = new Thread(Componi) { IsBackground = true, Name = "Anteprima" };
        _lavoro.Start();
        _sveglia.Set();
    }

    private readonly int _latoMassimo;

    private void Misura(Progetto p)
    {
        var s = Math.Min(1.0, (double)_latoMassimo / Math.Max(p.Larghezza, p.Altezza));
        Larghezza = (int)Math.Round(p.Larghezza * s);
        Altezza = (int)Math.Round(p.Altezza * s);
    }

    public bool InMoto { get { lock (_blocco) return _inMoto; } }

    /// <summary>Il fotogramma di adesso.</summary>
    public int Posizione { get { lock (_blocco) return Adesso(); } }

    private int Adesso()
    {
        if (!_inMoto || _uscita is null) return _richiesto;
        var campione = _campionePartenza + _uscita.CampioniSuonati;
        return (int)(campione * _progetto.Fps / OndaAudio.Frequenza);
    }

    /// <summary>Il montaggio è cambiato: si ferma e ridisegna.</summary>
    public void Aggiorna(Progetto p)
    {
        Pausa();
        lock (_blocco)
        {
            _progetto = p;
            _versione++;
            _richiesto = Math.Clamp(_richiesto, 0, Math.Max(0, new LineaTempo(p).Durata - 1));
            Misura(p);
            Svuota();
        }
        _sveglia.Set();
    }

    /// <summary>Il testo scelto: da fermi si vede tutto intero, anche nel punto in cui sta ancora comparendo.</summary>
    public string? Intero
    {
        get { lock (_blocco) return _intero; }
        set
        {
            lock (_blocco)
            {
                if (_intero == value) return;
                _intero = value;
                if (_inMoto) return;
                _versione++;
                Svuota();
            }
            _sveglia.Set();
        }
    }

    /// <summary>È pronta una copia leggera: da adesso si usa quella.</summary>
    public void CopiePronte() => _sveglia.Set();

    public void Vai(int fotogramma)
    {
        var suonava = InMoto;
        if (suonava) Pausa();
        lock (_blocco)
        {
            _richiesto = Math.Clamp(fotogramma, 0, Math.Max(0, new LineaTempo(_progetto).Durata - 1));
            _versione++;
            Svuota();
        }
        _sveglia.Set();
    }

    /// <param name="muto">Per le prove: tutto come sempre, ma senza farsi sentire.</param>
    /// <param name="fino">Si ferma prima di questo fotogramma; vuoto = va fino in fondo.</param>
    public async Task Riproduci(bool muto = false, int? fino = null)
    {
        if (InMoto) return;
        Progetto p;
        lock (_blocco) p = _progetto;
        var mixer = await Mixer.Crea(p, _copie);
        lock (_blocco)
        {
            if (_inMoto || !ReferenceEquals(p, _progetto)) { mixer.Dispose(); return; }
            _uscita?.Dispose();
            if (_richiesto >= new LineaTempo(p).Durata - 1) _richiesto = 0;
            _campionePartenza = (long)_richiesto * OndaAudio.Frequenza / p.Fps;
            _inizioCorsa = _richiesto;
            _fino = fino;
            Mostrati = Saltati = 0;
            _versione++;
            Svuota();
            _uscita = new Uscita(mixer, _campionePartenza, muto);
            _inMoto = true;
        }
        _sveglia.Set();
        // Qualche fotogramma pronto prima di far partire il suono.
        var limite = Stopwatch.StartNew();
        while (limite.ElapsedMilliseconds < 500) { lock (_blocco) if (_pronti.Count >= 3) break; await Task.Delay(5); }
        lock (_blocco) if (_inMoto) _uscita?.Parti();
    }

    public void Pausa()
    {
        lock (_blocco)
        {
            if (!_inMoto) return;
            _richiesto = Math.Min(Adesso(), Math.Max(0, new LineaTempo(_progetto).Durata - 1));
            _inMoto = false;
            _uscita?.Dispose();
            _uscita = null;
            _versione++;
            Svuota();
        }
        _sveglia.Set();
    }

    private void Svuota()
    {
        while (_pronti.TryDequeue(out var q)) Libera(q.Quadro);
    }

    private void Libera(SKBitmap b)
    {
        if (b.Width == Larghezza && b.Height == Altezza) _liberi.Push(b);
        else b.Dispose();
    }

    /// <summary>Copia l'immagine da mostrare adesso. Falso se non ce n'è una nuova.</summary>
    public bool Prendi(Action<SKBitmap, int> usa)
    {
        lock (_blocco)
        {
            (int Fotogramma, SKBitmap Quadro)? scelto = null;
            var adesso = Adesso();
            while (_pronti.TryPeek(out var q) && (!_inMoto || q.Fotogramma <= adesso))
            {
                _pronti.Dequeue();
                if (scelto is { } vecchio) { Libera(vecchio.Quadro); Saltati++; }
                scelto = q;
            }
            if (scelto is not { } s) return false;
            if (_inMostra is not null) Libera(_inMostra);
            _inMostra = s.Quadro;
            Mostrati++;
            usa(s.Quadro, s.Fotogramma);
            _sveglia.Set();
            return true;
        }
    }

    private void Componi()
    {
        Sorgenti? sorgenti = null;
        Compositore? compositore = null;
        Progetto? disegnato = null;
        int fatta = -1, ultimo = -1;
        try
        {
            while (true)
            {
                Progetto p;
                int versione, n;
                SKBitmap quadro;
                bool inMoto;
                string? intero;
                lock (_blocco)
                {
                    if (_chiudi) return;
                    (p, versione, inMoto, intero) = (_progetto, _versione, _inMoto, _inMoto ? null : _intero);
                    if (versione != fatta) ultimo = inMoto ? _inizioCorsa - 1 : -1;
                    var durata = compositore is not null && ReferenceEquals(disegnato, p) ? compositore.Linea.Durata : new LineaTempo(p).Durata;

                    if (inMoto)
                    {
                        if (_fino is { } fino) durata = Math.Min(durata, fino);
                        var adesso = Adesso();
                        if (adesso >= durata)
                        {
                            _inMoto = false;
                            _richiesto = Math.Max(0, durata - 1);
                            _uscita?.Dispose();
                            _uscita = null;
                            _versione++;
                            ThreadPool.QueueUserWorkItem(_ => Finito?.Invoke());
                            continue;
                        }
                        n = ultimo + 1;
                        if (n >= durata || _pronti.Count >= Quadri - 2) n = -1;
                        else if (n < adesso) { Saltati += adesso - n; n = adesso; } // indietro: si salta (contati una volta sola)
                    }
                    else n = versione != fatta ? _richiesto : -1;

                    quadro = null!;
                    if (n >= 0)
                        quadro = _liberi.TryPop(out var b) && b.Width == Larghezza && b.Height == Altezza
                            ? b : new SKBitmap(new SKImageInfo(Larghezza, Altezza, SKColorType.Bgra8888, SKAlphaType.Premul));
                    fatta = versione;
                }
                if (n < 0) { _sveglia.WaitOne(inMoto ? 5 : Timeout.Infinite); continue; }

                string? errore = null;
                try
                {
                    if (!ReferenceEquals(disegnato, p))
                    {
                        // I lettori aperti restano buoni: cambia solo il montaggio.
                        sorgenti ??= new Sorgenti(_copie);
                        compositore = new Compositore(p, sorgenti);
                        disegnato = p;
                    }
                    using var tela = new SKCanvas(quadro);
                    compositore!.Disegna(tela, quadro.Width, quadro.Height, n, intero);
                }
                catch (Exception e) { errore = e.Message; } // su questo thread un errore non preso chiuderebbe il programma

                lock (_blocco)
                {
                    ultimo = n;
                    if (versione == _versione && errore is null) _pronti.Enqueue((n, quadro));
                    else Libera(quadro);
                }
                if (errore is not null) Errore?.Invoke(errore); else Pronto?.Invoke();
            }
        }
        finally { sorgenti?.Dispose(); }
    }

    public void Dispose()
    {
        lock (_blocco) { _chiudi = true; _inMoto = false; _uscita?.Dispose(); _uscita = null; }
        _sveglia.Set();
        _lavoro.Join();
        lock (_blocco)
        {
            while (_pronti.TryDequeue(out var q)) q.Quadro.Dispose();
            while (_liberi.TryPop(out var b)) b.Dispose();
            _inMostra?.Dispose();
        }
        _sveglia.Dispose();
    }

    /// <summary>Il suono verso Windows. Se non c'è una scheda audio, va avanti con un orologio normale.</summary>
    private sealed class Uscita : IWaveProvider, IDisposable
    {
        private readonly Mixer _mixer;
        private readonly WasapiPlayer? _scheda;
        private readonly Stopwatch _orologio = new();
        private readonly bool _muto;
        private readonly long _base;
        private long _prossimo;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(OndaAudio.Frequenza, OndaAudio.Canali);

        public Uscita(Mixer mixer, long primo, bool muto)
        {
            (_mixer, _prossimo, _muto) = (mixer, primo, muto);
            try
            {
                _scheda = new WasapiPlayerBuilder().WithSharedMode().WithEventSync().WithLatency(60).Build();
                _scheda.Init(this);
                _base = _scheda.GetPosition();
            }
            catch (Exception e) when (e is COMException or InvalidOperationException or ArgumentException)
            {
                _scheda?.Dispose();
                _scheda = null;
            }
        }

        public void Parti()
        {
            if (_scheda is not null) _scheda.Play(); else _orologio.Start();
        }

        /// <summary>Quello che è davvero uscito dalle casse, non quello già consegnato.</summary>
        public long CampioniSuonati => _scheda is null
            ? (long)(_orologio.Elapsed.TotalSeconds * OndaAudio.Frequenza)
            : (long)((double)(_scheda.GetPosition() - _base) / _scheda.OutputWaveFormat.AverageBytesPerSecond * OndaAudio.Frequenza);

        public int Read(Span<byte> dove)
        {
            var campioni = MemoryMarshal.Cast<byte, float>(dove);
            _mixer.Mescola(_prossimo, campioni);
            _prossimo += campioni.Length / OndaAudio.Canali;
            if (_muto) campioni.Clear();
            return dove.Length; // dopo la fine: silenzio, finché il riproduttore si ferma
        }

        public void Dispose()
        {
            _scheda?.Dispose();
            _mixer.Dispose();
        }
    }
}
