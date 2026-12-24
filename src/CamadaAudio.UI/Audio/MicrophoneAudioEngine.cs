using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using CamadaAudio.Core;

namespace CamadaAudio.UI.Audio;

public sealed record BusLevelEventArgs(AudioBusId Bus, float Level);

/// <summary>One microphone capture fans-out into independent WASAPI bus outputs.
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
    private BusState _monitor;
    private BusState _transmission;
    private bool _disposed;
    private float _inputGainDb;

    public event EventHandler<BusLevelEventArgs>? BusLevelChanged;
    public event EventHandler<string>? Faulted;
    public bool IsRunning { get; private set; }
    public float InputGainDb { get => _inputGainDb; set => _inputGainDb = Math.Clamp(value, -36f, 12f); }

    public MicrophoneAudioEngine(BusMixer mixer)
    {
        _mixer = mixer;
        _monitor = new BusState(AudioBusId.Monitor, mixer.Monitor);
        _transmission = new BusState(AudioBusId.Transmission, mixer.Transmission);
        mixer.Monitor.Changed += OnMixChanged;
        mixer.Transmission.Changed += OnMixChanged;
    }

    public static IReadOnlyList<Models.AudioDevice> Enumerate(DataFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .Select(device => new Models.AudioDevice(device.ID, device.FriendlyName)).ToArray();
    }

    public void Start(string captureId, string? monitorOutputId, string? transmissionOutputId)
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
            var monitor = CreateBus(enumerator, AudioBusId.Monitor, monitorOutputId, capture.WaveFormat);
            lock (_gate) _monitor = monitor;
            var transmission = CreateBus(enumerator, AudioBusId.Transmission, transmissionOutputId, capture.WaveFormat);
            lock (_gate) _transmission = transmission;
            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnCaptureStopped;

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

    private BusState CreateBus(MMDeviceEnumerator enumerator, AudioBusId id, string? outputId, WaveFormat format)
    {
        var bus = new BusState(id, _mixer.Get(id));
        if (string.IsNullOrWhiteSpace(outputId)) return bus;
        try
        {
            bus.Device = enumerator.GetDevice(outputId);
            bus.Buffer = new BufferedWaveProvider(format)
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
        lock (_gate) { monitor = _monitor; transmission = _transmission; }
        try
        {
            var format = _capture?.WaveFormat;
            if (format is null) return;
            var gain = MathF.Pow(10, _inputGainDb / 20f);
            ApplyGain(e.Buffer, e.BytesRecorded, format, gain);
            var peak = MeasurePeak(e.Buffer, e.BytesRecorded, format);
            Enqueue(monitor, e.Buffer, e.BytesRecorded, peak);
            Enqueue(transmission, e.Buffer, e.BytesRecorded, peak);
        }
        catch (Exception ex) { Faulted?.Invoke(this, $"Falha no buffer de captura: {ex.Message}"); }
    }

    private void Enqueue(BusState bus, byte[] data, int count, float inputPeak)
    {
        if (bus.Buffer is null) return;
        if (bus.Mix.Routed) bus.Buffer.AddSamples(data, 0, count);
        BusLevelChanged?.Invoke(this, new BusLevelEventArgs(bus.Id, bus.Mix.MeasureOutputLevel(inputPeak)));
    }

    private static void ApplyGain(byte[] data, int count, WaveFormat format, float gain)
    {
        if (Math.Abs(gain - 1f) < 0.001f) return;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            for (var i = 0; i + 3 < count; i += 4)
            {
                var sample = BitConverter.ToSingle(data, i) * gain;
                BitConverter.GetBytes(Math.Clamp(sample, -1f, 1f)).CopyTo(data, i);
            }
        }
        else if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16)
        {
            for (var i = 0; i + 1 < count; i += 2)
            {
                var sample = (int)(BitConverter.ToInt16(data, i) * gain);
                BitConverter.GetBytes((short)Math.Clamp(sample, short.MinValue, short.MaxValue)).CopyTo(data, i);
            }
        }
    }

    private static float MeasurePeak(byte[] data, int count, WaveFormat format)
    {
        var peak = 0f;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            for (var i = 0; i + 3 < count; i += 4) peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(data, i)));
        }
        else if (format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16)
        {
            for (var i = 0; i + 1 < count; i += 2) peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(data, i) / 32768f));
        }
        return Math.Clamp(peak, 0f, 1f);
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        IsRunning = false;
        Faulted?.Invoke(this, e.Exception is null
            ? "Captura encerrada pelo Windows"
            : $"Captura interrompida pelo Windows: {e.Exception.Message}");
    }

    public void Stop()
    {
        WasapiCapture? capture;
        MMDevice? captureDevice;
        BusState monitor;
        BusState transmission;
        lock (_gate)
        {
            capture = _capture; captureDevice = _captureDevice;
            monitor = _monitor; transmission = _transmission;
            _capture = null; _captureDevice = null;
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
        DisposeBus(monitor);
        DisposeBus(transmission);
        captureDevice?.Dispose();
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
