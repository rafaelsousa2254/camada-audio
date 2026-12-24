using System.Buffers;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using CamadaAudio.Core;

namespace CamadaAudio.AudioEngine;

public sealed record BusLevelEventArgs(AudioBusId Bus, float Level);

/// <summary>One microphone capture (optionally mixed with a WASAPI loopback
/// "system audio" source) fans-out into independent WASAPI bus outputs.
/// Mix state lives in the shared <see cref="BusMixer"/>; this class only applies it.</summary>
public sealed class MicrophoneAudioEngine : IDisposable
{
    private sealed class BusState(AudioBusId id, BusMixControl mix)
    {
        public AudioBusId Id { get; } = id;
        public MMDevice? Device;
        public WasapiOut? Output;
        public BufferedWaveProvider? Buffer;
        public SampleChannel? Samples;
        public BusMixControl Mix { get; } = mix;
    }

    private readonly object _gate = new();
    private readonly BusMixer _mixer;
    private WasapiCapture? _capture;
    private MMDevice? _captureDevice;
    private WasapiLoopbackCapture? _loopback;
    private MMDevice? _loopbackDevice;
    private BufferedWaveProvider? _micFeed;
    private BufferedWaveProvider? _systemFeed;
    private ISampleProvider? _source;
    private BusState _monitor;
    private BusState _transmission;
    private bool _disposed;
    private float _inputGainDb;
    private float _systemGain = 1f;

    public event EventHandler<BusLevelEventArgs>? BusLevelChanged;

    /// <summary>Pico do sinal de entrada (microfone, já com ganho), em 0..1 — usado no VU do canal.</summary>
    public event EventHandler<float>? InputLevelChanged;

    public event EventHandler<string>? Faulted;
    public bool IsRunning { get; private set; }
    public float InputGainDb { get => _inputGainDb; set => _inputGainDb = Math.Clamp(value, -36f, 12f); }
    public float SystemGain { get => _systemGain; set => _systemGain = Math.Clamp(value, 0f, 1f); }
    public VoicePipeline Pipeline { get; } = new();

    public MicrophoneAudioEngine(BusMixer mixer)
    {
        _mixer = mixer;
        _monitor = new BusState(AudioBusId.Monitor, mixer.Monitor);
        _transmission = new BusState(AudioBusId.Transmission, mixer.Transmission);
        mixer.Monitor.Changed += OnMixChanged;
        mixer.Transmission.Changed += OnMixChanged;
    }

    public static IReadOnlyList<AudioDevice> Enumerate(DeviceFlow flow)
    {
        var naudioFlow = flow == DeviceFlow.Capture ? DataFlow.Capture : DataFlow.Render;
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.EnumerateAudioEndPoints(naudioFlow, DeviceState.Active)
            .Select(device => new AudioDevice(device.ID, device.FriendlyName)).ToArray();
    }

    public void Start(string captureId, string? monitorOutputId, string? transmissionOutputId, string? systemCaptureId = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Stop();
        if (string.IsNullOrWhiteSpace(monitorOutputId) && string.IsNullOrWhiteSpace(transmissionOutputId))
            throw new InvalidOperationException("Selecione pelo menos uma saída de barramento.");
        if (_mixer.Monitor.Routed && string.IsNullOrWhiteSpace(monitorOutputId))
            throw new InvalidOperationException("O barramento Monitor está roteado, mas não tem saída selecionada.");
        if (_mixer.Transmission.Routed && string.IsNullOrWhiteSpace(transmissionOutputId))
            throw new InvalidOperationException("O barramento Transmissão está roteado, mas não tem saída selecionada.");
        if (!_mixer.Monitor.Routed && !_mixer.Transmission.Routed)
            throw new InvalidOperationException("Roteie o microfone para pelo menos um barramento.");

        using var enumerator = new MMDeviceEnumerator();
        var captureDevice = enumerator.GetDevice(captureId);
        lock (_gate) _captureDevice = captureDevice;
        try
        {
            var capture = new WasapiCapture(captureDevice, true, 60);
            lock (_gate) _capture = capture;
            var format = capture.WaveFormat;

            var micFeed = new BufferedWaveProvider(format)
            {
                BufferDuration = TimeSpan.FromMilliseconds(400),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };
            var sources = new List<ISampleProvider>
            {
                new ProcessingSampleProvider(micFeed.ToSampleProvider(), Pipeline)
            };

            WasapiLoopbackCapture? loopback = null;
            MMDevice? loopbackDevice = null;
            BufferedWaveProvider? systemFeed = null;
            if (!string.IsNullOrWhiteSpace(systemCaptureId))
            {
                loopbackDevice = enumerator.GetDevice(systemCaptureId);
                loopback = new WasapiLoopbackCapture(loopbackDevice);
                systemFeed = new BufferedWaveProvider(loopback.WaveFormat)
                {
                    BufferDuration = TimeSpan.FromMilliseconds(400),
                    DiscardOnBufferOverflow = true,
                    ReadFully = true
                };
                sources.Add(Adapt(systemFeed.ToSampleProvider(), format));
            }
            var mixer = new MixingSampleProvider(sources) { ReadFully = true };

            lock (_gate)
            {
                _micFeed = micFeed;
                _systemFeed = systemFeed;
                _source = mixer;
                _loopback = loopback;
                _loopbackDevice = loopbackDevice;
            }

            var monitor = CreateBus(enumerator, AudioBusId.Monitor, monitorOutputId, format);
            lock (_gate) _monitor = monitor;
            var transmission = CreateBus(enumerator, AudioBusId.Transmission, transmissionOutputId, format);
            lock (_gate) _transmission = transmission;

            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnCaptureStopped;
            if (loopback is not null)
            {
                loopback.DataAvailable += OnSystemDataAvailable;
                loopback.RecordingStopped += OnSystemStopped;
                loopback.StartRecording();
            }

            monitor.Output?.Play();
            transmission.Output?.Play();
            capture.StartRecording();
            IsRunning = true;
        }
        catch
        {
            Stop();
            throw;
        }
    }

    private static ISampleProvider Adapt(ISampleProvider source, WaveFormat target)
    {
        if (source.WaveFormat.SampleRate != target.SampleRate)
            source = new WdlResamplingSampleProvider(source, target.SampleRate);
        if (source.WaveFormat.Channels == 1 && target.Channels == 2)
            source = new MonoToStereoSampleProvider(source);
        else if (source.WaveFormat.Channels == 2 && target.Channels == 1)
            source = new StereoToMonoSampleProvider(source);
        return source;
    }

    private BusState CreateBus(MMDeviceEnumerator enumerator, AudioBusId id, string? outputId, WaveFormat format)
    {
        var bus = new BusState(id, _mixer.Get(id));
        if (string.IsNullOrWhiteSpace(outputId)) return bus;
        try
        {
            bus.Device = enumerator.GetDevice(outputId);
            bus.Buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(format.SampleRate, format.Channels))
            {
                BufferDuration = TimeSpan.FromMilliseconds(400),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };
            bus.Samples = new SampleChannel(bus.Buffer) { Volume = bus.Mix.EffectiveGain };
            bus.Output = new WasapiOut(bus.Device, AudioClientShareMode.Shared, true, 60);
            bus.Output.Init(new SampleToWaveProvider(bus.Samples));
            bus.Output.PlaybackStopped += (_, e) =>
            {
                if (e.Exception is not null)
                {
                    IsRunning = false;
                    Faulted?.Invoke(this, $"Barramento {id}: saída interrompida: {e.Exception.Message}");
                }
            };
            return bus;
        }
        catch
        {
            DisposeBus(bus);
            throw;
        }
    }

    private void OnMixChanged(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            ApplyMix(_monitor);
            ApplyMix(_transmission);
        }
    }

    private static void ApplyMix(BusState bus)
    {
        if (!bus.Mix.Routed) bus.Buffer?.ClearBuffer();
        if (bus.Samples is not null) bus.Samples.Volume = bus.Mix.EffectiveGain;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        BusState monitor;
        BusState transmission;
        ISampleProvider? source;
        BufferedWaveProvider? micFeed;
        lock (_gate)
        {
            monitor = _monitor; transmission = _transmission;
            source = _source; micFeed = _micFeed;
        }
        try
        {
            var format = _capture?.WaveFormat;
            if (format is null || source is null || micFeed is null) return;
            var bytesPerSample = format.BitsPerSample / 8;
            if (bytesPerSample <= 0 || e.BytesRecorded <= 0) return;

            var gain = MathF.Pow(10, _inputGainDb / 20f);
            AudioBuffer.ApplyGain(e.Buffer, e.BytesRecorded, Describe(format), gain);
            micFeed.AddSamples(e.Buffer, 0, e.BytesRecorded);

            var floatCount = e.BytesRecorded / bytesPerSample;
            var floats = ArrayPool<float>.Shared.Rent(floatCount);
            var bytes = ArrayPool<byte>.Shared.Rent(floatCount * 4);
            try
            {
                var read = source.Read(floats, 0, floatCount);
                if (read <= 0) return;
                var byteCount = read * 4;
                Buffer.BlockCopy(floats, 0, bytes, 0, byteCount);
                var peak = AudioBuffer.MeasurePeak(bytes, byteCount, SampleFormat.IeeeFloat32);
                InputLevelChanged?.Invoke(this, peak);
                Enqueue(monitor, bytes, byteCount, peak);
                Enqueue(transmission, bytes, byteCount, peak);
            }
            finally
            {
                ArrayPool<float>.Shared.Return(floats);
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }
        catch (Exception ex) { Faulted?.Invoke(this, $"Falha no buffer de captura: {ex.Message}"); }
    }

    private void OnSystemDataAvailable(object? sender, WaveInEventArgs e)
    {
        BufferedWaveProvider? feed;
        WasapiLoopbackCapture? loopback;
        lock (_gate) { feed = _systemFeed; loopback = _loopback; }
        try
        {
            if (feed is null || e.BytesRecorded <= 0) return;
            var format = loopback?.WaveFormat;
            var sampleFormat = format is null ? SampleFormat.IeeeFloat32 : Describe(format);
            AudioBuffer.ApplyGain(e.Buffer, e.BytesRecorded, sampleFormat, _systemGain);
            feed.AddSamples(e.Buffer, 0, e.BytesRecorded);
        }
        catch (Exception ex) { Faulted?.Invoke(this, $"Falha no áudio do sistema: {ex.Message}"); }
    }

    private static SampleFormat Describe(WaveFormat format)
        => format.Encoding switch
        {
            WaveFormatEncoding.IeeeFloat when format.BitsPerSample == 32 => SampleFormat.IeeeFloat32,
            WaveFormatEncoding.Pcm when format.BitsPerSample == 16 => SampleFormat.Pcm16,
            _ => SampleFormat.Unsupported
        };

    private void Enqueue(BusState bus, byte[] data, int count, float inputPeak)
    {
        if (bus.Buffer is null) return;
        if (bus.Mix.Routed) bus.Buffer.AddSamples(data, 0, count);
        BusLevelChanged?.Invoke(this, new BusLevelEventArgs(bus.Id, bus.Mix.MeasureOutputLevel(inputPeak)));
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        IsRunning = false;
        Faulted?.Invoke(this, e.Exception is null
            ? "Captura encerrada pelo Windows"
            : $"Captura interrompida pelo Windows: {e.Exception.Message}");
    }

    private void OnSystemStopped(object? sender, StoppedEventArgs e)
    {
        IsRunning = false;
        Faulted?.Invoke(this, e.Exception is null
            ? "Captura de áudio do sistema encerrada pelo Windows"
            : $"Áudio do sistema interrompido: {e.Exception.Message}");
    }

    public void Stop()
    {
        WasapiCapture? capture;
        MMDevice? captureDevice;
        WasapiLoopbackCapture? loopback;
        MMDevice? loopbackDevice;
        BusState monitor;
        BusState transmission;
        lock (_gate)
        {
            capture = _capture; captureDevice = _captureDevice;
            loopback = _loopback; loopbackDevice = _loopbackDevice;
            monitor = _monitor; transmission = _transmission;
            _capture = null; _captureDevice = null;
            _loopback = null; _loopbackDevice = null;
            _micFeed = null; _systemFeed = null; _source = null;
            _monitor = new BusState(AudioBusId.Monitor, _mixer.Monitor);
            _transmission = new BusState(AudioBusId.Transmission, _mixer.Transmission);
            IsRunning = false;
        }
        if (capture is not null)
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnCaptureStopped;
            try { if (capture.CaptureState != CaptureState.Stopped) capture.StopRecording(); } catch { }
            capture.Dispose();
        }
        if (loopback is not null)
        {
            loopback.DataAvailable -= OnSystemDataAvailable;
            loopback.RecordingStopped -= OnSystemStopped;
            try { if (loopback.CaptureState != CaptureState.Stopped) loopback.StopRecording(); } catch { }
            loopback.Dispose();
        }
        DisposeBus(monitor);
        DisposeBus(transmission);
        captureDevice?.Dispose();
        loopbackDevice?.Dispose();
    }

    private static void DisposeBus(BusState bus)
    {
        if (bus.Output is not null)
        {
            try { bus.Output.Stop(); } catch { }
            bus.Output.Dispose();
        }
        bus.Device?.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _mixer.Monitor.Changed -= OnMixChanged;
        _mixer.Transmission.Changed -= OnMixChanged;
        Stop();
        _disposed = true;
    }
}
