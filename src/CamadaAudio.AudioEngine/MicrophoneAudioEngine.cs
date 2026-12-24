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
    private readonly object _lifecycle = new();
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
    private DeviceChangeWatcher? _watcher;
    private StartArgs? _startArgs;
    private CancellationTokenSource? _recoveryCts;
    private volatile bool _recovering;
    private bool _disposed;
    private float _inputGainDb;
    private float _systemGain = 1f;

    private const int RecoveryAttempts = 15;
    private const int RecoveryDelayMs = 1000;

    internal sealed record StartArgs(string CaptureId, string? MonitorOutputId,
        string? TransmissionOutputId, string? SystemCaptureId);

    public event EventHandler<BusLevelEventArgs>? BusLevelChanged;

    /// <summary>Pico do sinal de entrada (microfone, já com ganho), em 0..1 — usado no VU do canal.</summary>
    public event EventHandler<float>? InputLevelChanged;

    public event EventHandler<string>? Faulted;

    /// <summary>Um dispositivo sumiu e a recuperação automática começou (thread de fundo).</summary>
    public event EventHandler<string>? RecoveryStarted;

    /// <summary>O dispositivo voltou e o motor foi reiniciado (thread de fundo).</summary>
    public event EventHandler<string>? RecoverySucceeded;

    /// <summary>O dispositivo não voltou dentro do tempo limite; o motor está parado.</summary>
    public event EventHandler<string>? RecoveryFailed;

    public bool IsRunning { get; private set; }
    public bool IsRecovering => _recovering;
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
        _watcher = new DeviceChangeWatcher();
        _watcher.Changed += OnDeviceChanged;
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
        ValidateStart(_mixer.Monitor.Routed, _mixer.Transmission.Routed,
            monitorOutputId, transmissionOutputId, systemCaptureId);
        var args = new StartArgs(captureId, monitorOutputId, transmissionOutputId, systemCaptureId);
        lock (_lifecycle)
        {
            CancelRecovery();
            StopCore(clearArgs: true);
            lock (_gate) _startArgs = args;
            try
            {
                StartCore(args);
            }
            catch
            {
                lock (_gate) _startArgs = null;
                StopCore(clearArgs: true);
                throw;
            }
        }
    }

    /// <summary>Regras de partida puras (sem WASAPI) — cobertas pelos testes.
    /// Inclui a trava anti-feedback: loopback não pode capturar uma saída em uso.</summary>
    internal static void ValidateStart(bool monitorRouted, bool transmissionRouted,
        string? monitorOutputId, string? transmissionOutputId, string? systemCaptureId)
    {
        if (string.IsNullOrWhiteSpace(monitorOutputId) && string.IsNullOrWhiteSpace(transmissionOutputId))
            throw new InvalidOperationException("Selecione pelo menos uma saída de barramento.");
        if (monitorRouted && string.IsNullOrWhiteSpace(monitorOutputId))
            throw new InvalidOperationException("O barramento Monitor está roteado, mas não tem saída selecionada.");
        if (transmissionRouted && string.IsNullOrWhiteSpace(transmissionOutputId))
            throw new InvalidOperationException("O barramento Transmissão está roteado, mas não tem saída selecionada.");
        if (!monitorRouted && !transmissionRouted)
            throw new InvalidOperationException("Roteie o microfone para pelo menos um barramento.");
        if (!string.IsNullOrWhiteSpace(systemCaptureId) &&
            (string.Equals(systemCaptureId, monitorOutputId, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(systemCaptureId, transmissionOutputId, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                "O áudio do sistema não pode ser capturado do mesmo dispositivo de saída dos barramentos: " +
                "o que a mesa tocar voltaria a ser capturado (feedback). " +
                "Escolha outro dispositivo para o áudio do sistema ou para a saída.");
    }

    private void StartCore(StartArgs args)
    {
        var captureId = args.CaptureId;
        var monitorOutputId = args.MonitorOutputId;
        var transmissionOutputId = args.TransmissionOutputId;
        var systemCaptureId = args.SystemCaptureId;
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
            StopCore(clearArgs: false);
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
                if (e.Exception is null) return;
                if (TryBeginRecovery()) return;
                IsRunning = false;
                Faulted?.Invoke(this, $"Barramento {id}: saída interrompida: {e.Exception.Message}");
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
        if (_recovering || TryBeginRecovery()) return;
        IsRunning = false;
        Faulted?.Invoke(this, e.Exception is null
            ? "Captura encerrada pelo Windows"
            : $"Captura interrompida pelo Windows: {e.Exception.Message}");
    }

    private void OnSystemStopped(object? sender, StoppedEventArgs e)
    {
        if (_recovering || TryBeginRecovery()) return;
        IsRunning = false;
        Faulted?.Invoke(this, e.Exception is null
            ? "Captura de áudio do sistema encerrada pelo Windows"
            : $"Áudio do sistema interrompido: {e.Exception.Message}");
    }

    // ==================== RECUPERAÇÃO DE DISPOSITIVOS ====================

    private void OnDeviceChanged(object? sender, DeviceChange change)
    {
        if (change.Kind is DeviceChangeKind.DefaultChanged or DeviceChangeKind.Added) return;
        if (!IsRunning || _recovering) return;
        StartArgs? args;
        lock (_gate) args = _startArgs;
        if (args is null || !IsRelevant(args, change.DeviceId)) return;
        if (change.Kind == DeviceChangeKind.StateChanged && change.State == DeviceState.Active) return;
        BeginRecovery(args, $"Dispositivo de áudio desconectado ou desativado ({change.DeviceId}).");
    }

    internal static bool IsRelevant(StartArgs args, string deviceId)
        => Ids(args).Any(id => string.Equals(id, deviceId, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string?> Ids(StartArgs args)
    {
        yield return args.CaptureId;
        yield return args.MonitorOutputId;
        yield return args.TransmissionOutputId;
        yield return args.SystemCaptureId;
    }

    private static string? MissingDeviceId(StartArgs args)
    {
        using var enumerator = new MMDeviceEnumerator();
        foreach (var id in Ids(args))
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            try
            {
                using var device = enumerator.GetDevice(id);
                if (device.State != DeviceState.Active) return id;
            }
            catch { return id; }
        }
        return null;
    }

    private bool TryBeginRecovery()
    {
        StartArgs? args;
        lock (_gate)
        {
            if (_recovering || _disposed) return false;
            args = _startArgs;
        }
        if (args is null || MissingDeviceId(args) is null) return false;
        BeginRecovery(args, "Dispositivo de áudio desconectado durante a reprodução.");
        return true;
    }

    private void BeginRecovery(StartArgs args, string reason)
    {
        CancellationToken token;
        lock (_gate)
        {
            if (_recovering || _disposed) return;
            _recovering = true;
            _recoveryCts = new CancellationTokenSource();
            token = _recoveryCts.Token;
        }
        _ = Task.Run(() => RecoverAsync(args, reason, token));
    }

    private async Task RecoverAsync(StartArgs args, string reason, CancellationToken token)
    {
        try
        {
            lock (_lifecycle) StopCore(clearArgs: false);
            RecoveryStarted?.Invoke(this, reason);
            for (var attempt = 1; attempt <= RecoveryAttempts; attempt++)
            {
                await Task.Delay(RecoveryDelayMs, token).ConfigureAwait(false);
                if (MissingDeviceId(args) is not null) continue;
                var started = false;
                lock (_lifecycle)
                {
                    bool canStart;
                    lock (_gate) canStart = !token.IsCancellationRequested && _startArgs is not null;
                    if (canStart)
                    {
                        StopCore(clearArgs: false);
                        try { StartCore(args); started = true; }
                        catch { /* dispositivo ainda ocupado: próxima tentativa */ }
                    }
                }
                if (started)
                {
                    FinishRecovery();
                    RecoverySucceeded?.Invoke(this,
                        $"Dispositivo de áudio recuperado (tentativa {attempt} de {RecoveryAttempts}).");
                    return;
                }
                bool aborted;
                lock (_gate) aborted = token.IsCancellationRequested || _startArgs is null;
                if (aborted) { FinishRecovery(); return; }
            }
            FinishRecovery();
            RecoveryFailed?.Invoke(this, $"O dispositivo não voltou após {RecoveryAttempts} s: {reason}");
        }
        catch (OperationCanceledException)
        {
            FinishRecovery();
        }
        catch (Exception ex)
        {
            FinishRecovery();
            RecoveryFailed?.Invoke(this, $"Falha ao recuperar o dispositivo de áudio: {ex.Message}");
        }
    }

    private void FinishRecovery()
    {
        lock (_gate)
        {
            _recovering = false;
            _recoveryCts?.Dispose();
            _recoveryCts = null;
        }
    }

    private void CancelRecovery()
    {
        lock (_gate) _recoveryCts?.Cancel();
    }

    public void Stop()
    {
        lock (_lifecycle)
        {
            CancelRecovery();
            StopCore(clearArgs: true);
        }
    }

    private void StopCore(bool clearArgs)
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
        if (clearArgs) lock (_gate) _startArgs = null;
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
        _disposed = true;
        _mixer.Monitor.Changed -= OnMixChanged;
        _mixer.Transmission.Changed -= OnMixChanged;
        if (_watcher is not null)
        {
            _watcher.Changed -= OnDeviceChanged;
            _watcher.Dispose();
            _watcher = null;
        }
        lock (_lifecycle)
        {
            CancelRecovery();
            StopCore(clearArgs: true);
        }
    }
}
