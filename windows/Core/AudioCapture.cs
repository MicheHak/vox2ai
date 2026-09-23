// Core/AudioCapture.cs — WASAPI partagé, mono par moyenne, 16 kHz, anneau, RMS (§5.2, §5.3)
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// Capture WASAPI en mode partagé (§5.2) : conversion mono par moyenne des canaux,
/// rééchantillonnage 16 kHz, écriture dans l'anneau circulaire de 60 s (§5.3) et
/// calcul du RMS des 100 dernières ms sur le thread audio (§7.5).
/// </summary>
public sealed class AudioCapture : IDisposable
{
    public const int TargetSampleRate = 16000;
    private const int RingSeconds = 60;                                  // §5.3
    private const int RmsWindowSamples = TargetSampleRate / 10;          // 100 ms
    private const int CaptureBufferMs = 32;                              // §5.2

    // Contrôle automatique de gain (ajout v1.2, test terrain) : certains micros
    // intégrés sortent un signal à 1-3 % de l'amplitude utile — le VAD rate la
    // parole et l'ASR reçoit un chuchotement. Le gain suit l'enveloppe de crête
    // et vise AgcTargetPeak ; il persiste entre les sessions.
    private const float AgcTargetPeak = 0.40f;
    private const float AgcMaxGain = 15f;
    private const float AgcNoiseFloor = 0.006f;   // sous ce niveau brut : silence, gain gelé

    private readonly Logger _log;
    private readonly float[] _readBuffer = new float[TargetSampleRate];  // 1 s de marge
    private readonly float[] _rmsWindow = new float[RmsWindowSamples];
    private int _rmsIndex;
    private double _rmsSum;
    private volatile float _rms;
    private float _agcEnvelope;
    private volatile float _agcGain = 3f;

    private WasapiCapture? _capture;
    private MMDevice? _device;
    private BufferedWaveProvider? _buffered;
    private ISampleProvider? _pipeline;

    public AudioCapture(Logger log)
    {
        _log = log;
    }

    /// <summary>Anneau circulaire de 60 s à 16 kHz (§5.3). Lectures par copie uniquement.</summary>
    public AudioRingBuffer Ring { get; } = new(RingSeconds * TargetSampleRate);

    /// <summary>RMS des 100 dernières ms, mesuré APRÈS le gain automatique —
    /// seule valeur lue par l'UI, à 15 Hz max (§7.5).</summary>
    public float RmsLevel => _rms;

    /// <summary>Gain automatique courant (diagnostic).</summary>
    public float CurrentAgcGain => _agcGain;

    public bool IsCapturing { get; private set; }

    public string? CurrentDeviceId { get; private set; }

    /// <summary>
    /// Blocs 16 kHz mono, sur le thread audio. Le tableau est réutilisé entre les
    /// appels : les abonnés doivent consommer ou copier de façon synchrone.
    /// </summary>
    public event Action<float[], int>? SamplesAvailable;

    /// <summary>Arrêt inattendu (périphérique retiré, erreur pilote). Exception nulle si arrêt système propre.</summary>
    public event Action<Exception?>? CaptureStopped;

    /// <summary>
    /// Ouvre la capture sur <paramref name="device"/>. La capture PREND POSSESSION du
    /// wrapper COM : il est libéré par <see cref="Stop"/> (après la capture) ou par le
    /// nettoyage d'un démarrage raté — l'appelant ne doit plus le disposer ni le
    /// réutiliser après cet appel (plan 25 §3.1).
    /// </summary>
    public void Start(MMDevice device)
    {
        Stop();

        var capture = new WasapiCapture(device, useEventSync: false, audioBufferMillisecondsLength: CaptureBufferMs)
        {
            ShareMode = AudioClientShareMode.Shared,   // impératif : jamais exclusif (§5.2)
        };

        WaveFormat native;
        try
        {
            native = capture.WaveFormat;
            _buffered = new BufferedWaveProvider(native)
            {
                ReadFully = false,                 // sinon lectures complétées de silence
                DiscardOnBufferOverflow = true,
                BufferDuration = TimeSpan.FromSeconds(5),
            };

            ISampleProvider provider = _buffered.ToSampleProvider();
            if (native.Channels > 1)
                provider = new AnyToMonoSampleProvider(provider);   // moyenne des canaux (§5.2)
            if (provider.WaveFormat.SampleRate != TargetSampleRate)
                provider = new WdlResamplingSampleProvider(provider, TargetSampleRate);
            _pipeline = provider;

            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
        }
        catch
        {
            // Échec après la création du WasapiCapture — micro occupé ou retiré (§5.2).
            // Sans ce nettoyage, la capture reste abonnée et non disposée, et le tampon
            // de 5 s survit à l'échec : le catch de TranscriptionSession.TryStart ne
            // détache que SES propres abonnés, jamais ceux posés ici.
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
            try { capture.Dispose(); } catch { }
            // Possession déjà transférée : le périphérique se libère ici, après la
            // capture qui s'y appuyait — sinon il fuit à chaque micro occupé (plan 25 §3.1).
            try { device.Dispose(); } catch { }
            _buffered = null;
            _pipeline = null;
            throw;
        }

        _capture = capture;
        _device = device;
        IsCapturing = true;
        CurrentDeviceId = device.ID;
        _log.Info($"Capture démarrée : {device.FriendlyName} " +
                  $"({native.SampleRate} Hz, {native.Channels} canaux, {native.Encoding}) → 16 kHz mono");
    }

    public void Stop()
    {
        var capture = _capture;
        if (capture is null) return;

        var device = _device;
        _capture = null;
        _device = null;
        IsCapturing = false;
        CurrentDeviceId = null;
        try
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;   // arrêt volontaire : pas d'événement
            capture.StopRecording();
        }
        catch (Exception ex)
        {
            _log.Warn("Arrêt de capture", ex);
        }
        finally
        {
            try { capture.Dispose(); } catch { }
        }
        // APRÈS la capture, jamais avant : l'audio client WASAPI s'appuie sur le
        // périphérique jusqu'à sa propre libération, et WasapiCapture.Dispose() ne
        // libère pas le MMDevice reçu au constructeur (plan 25 §3.1).
        try { device?.Dispose(); } catch { }
        _buffered = null;
        _pipeline = null;
        ResetRms();
        _log.Info("Capture arrêtée.");
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var buffered = _buffered;
        var pipeline = _pipeline;
        if (buffered is null || pipeline is null) return;

        buffered.AddSamples(e.Buffer, 0, e.BytesRecorded);

        while (true)
        {
            int n = pipeline.Read(_readBuffer, 0, _readBuffer.Length);
            if (n <= 0) break;
            ApplyAgc(_readBuffer, n);
            UpdateRms(_readBuffer, n);
            Ring.Write(_readBuffer.AsSpan(0, n));
            SamplesAvailable?.Invoke(_readBuffer, n);
        }
    }

    /// <summary>
    /// Gain automatique par bloc : enveloppe de crête à décroissance lente,
    /// montée du gain progressive (~0,4 s), descente rapide (anti-écrêtage).
    /// Le gain n'évolue pas pendant le silence pour ne pas amplifier le bruit.
    /// </summary>
    private void ApplyAgc(float[] buffer, int count)
    {
        float peak = 0f;
        for (int i = 0; i < count; i++)
        {
            float a = Math.Abs(buffer[i]);
            if (a > peak) peak = a;
        }

        _agcEnvelope = Math.Max(peak, _agcEnvelope * 0.98f);
        if (_agcEnvelope > AgcNoiseFloor)
        {
            float target = Math.Clamp(AgcTargetPeak / _agcEnvelope, 1f, AgcMaxGain);
            float step = target < _agcGain ? 0.5f : 0.25f;
            _agcGain += (target - _agcGain) * step;
        }

        float gain = _agcGain;
        if (Math.Abs(gain - 1f) < 0.01f) return;
        for (int i = 0; i < count; i++)
            buffer[i] = Math.Clamp(buffer[i] * gain, -1f, 1f);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        // Atteint uniquement sur arrêt inattendu (handler détaché lors d'un Stop volontaire).
        IsCapturing = false;
        if (e.Exception is null)
            _log.Warn("Capture arrêtée par le système.");
        else
            _log.Error("Capture interrompue", e.Exception);
        CaptureStopped?.Invoke(e.Exception);
    }

    private void UpdateRms(float[] buffer, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float sq = buffer[i] * buffer[i];
            _rmsSum += sq - _rmsWindow[_rmsIndex];
            _rmsWindow[_rmsIndex] = sq;
            _rmsIndex = (_rmsIndex + 1) % RmsWindowSamples;
        }
        if (_rmsSum < 0) _rmsSum = 0;   // dérive d'arrondi flottant
        _rms = (float)Math.Sqrt(_rmsSum / RmsWindowSamples);
    }

    private void ResetRms()
    {
        Array.Clear(_rmsWindow);
        _rmsIndex = 0;
        _rmsSum = 0;
        _rms = 0f;
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Conversion N canaux → mono par moyenne (§5.2). Jamais le canal gauche seul :
/// on perdrait la moitié du signal sur un micro stéréo. Utilisé par la capture
/// temps réel et par la transcription de fichiers WAV (SpeechEngine).
/// </summary>
internal sealed class AnyToMonoSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _channels;
    private float[] _sourceBuffer = Array.Empty<float>();

    public AnyToMonoSampleProvider(ISampleProvider source)
    {
        _source = source;
        _channels = source.WaveFormat.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        int wanted = count * _channels;
        if (_sourceBuffer.Length < wanted)
            _sourceBuffer = new float[wanted];

        // La source livre des trames complètes : la division tombe juste tant
        // qu'on demande des multiples de _channels.
        int read = _source.Read(_sourceBuffer, 0, wanted);
        int frames = read / _channels;
        for (int i = 0; i < frames; i++)
        {
            float sum = 0f;
            int baseIndex = i * _channels;
            for (int c = 0; c < _channels; c++)
                sum += _sourceBuffer[baseIndex + c];
            buffer[offset + i] = sum / _channels;
        }
        return frames;
    }
}

/// <summary>
/// Anneau circulaire de float protégé par verrou (§5.3). Le thread de capture
/// écrit, les threads de décodage lisent — toujours par copie, jamais par
/// référence directe sur l'anneau.
/// </summary>
public sealed class AudioRingBuffer
{
    private readonly float[] _data;
    private readonly object _gate = new();
    private int _writePos;
    private long _totalWritten;

    public AudioRingBuffer(int capacity)
    {
        _data = new float[capacity];
    }

    public int Capacity => _data.Length;

    /// <summary>Nombre total d'échantillons écrits depuis le début (index absolu).</summary>
    public long TotalWritten
    {
        get { lock (_gate) return _totalWritten; }
    }

    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_gate)
        {
            // Si le bloc dépasse la capacité, seuls les derniers échantillons comptent.
            if (samples.Length >= _data.Length)
            {
                samples = samples[^_data.Length..];
                _writePos = 0;
            }

            int first = Math.Min(samples.Length, _data.Length - _writePos);
            samples[..first].CopyTo(_data.AsSpan(_writePos));
            int remaining = samples.Length - first;
            if (remaining > 0)
                samples[first..].CopyTo(_data.AsSpan(0));

            _writePos = (_writePos + samples.Length) % _data.Length;
            _totalWritten += samples.Length;
        }
    }

    /// <summary>Copie des N derniers échantillons (borné par ce qui est disponible).</summary>
    public float[] ReadLast(int count)
    {
        lock (_gate)
        {
            long available = Math.Min(_totalWritten, _data.Length);
            count = (int)Math.Min(count, available);
            var result = new float[count];
            CopyTailLocked(result, count);
            return result;
        }
    }

    /// <summary>
    /// Copie depuis un index absolu (issu de TotalWritten) jusqu'au dernier échantillon
    /// écrit. Sert au découpage des segments de session (§5.6). Si l'index est déjà
    /// écrasé, la lecture est tronquée au plus ancien échantillon disponible.
    /// </summary>
    public float[] ReadFrom(long absoluteStart)
    {
        lock (_gate)
        {
            long oldest = Math.Max(0, _totalWritten - _data.Length);
            long start = Math.Clamp(absoluteStart, oldest, _totalWritten);
            int count = (int)(_totalWritten - start);
            var result = new float[count];
            CopyTailLocked(result, count);
            return result;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _writePos = 0;
            _totalWritten = 0;
        }
    }

    private void CopyTailLocked(float[] destination, int count)
    {
        int startPos = (_writePos - count + _data.Length * 2) % _data.Length;
        int first = Math.Min(count, _data.Length - startPos);
        _data.AsSpan(startPos, first).CopyTo(destination);
        if (count > first)
            _data.AsSpan(0, count - first).CopyTo(destination.AsSpan(first));
    }
}
