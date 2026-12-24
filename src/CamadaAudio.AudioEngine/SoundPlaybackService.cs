using System.IO;
using CamadaAudio.Core;
using NAudio.CoreAudioApi;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace CamadaAudio.AudioEngine;

public sealed class SoundPlaybackChannel : IDisposable
{
    private readonly WaveStream _reader;
    private readonly ClipSampleProvider _samples;
    private readonly WasapiOut _output;
    private readonly MMDevice _device;
    public AudioBusId Bus { get; }
    public string? Error { get; private set; }
    public bool IsPlaying => _output.PlaybackState == PlaybackState.Playing;
    public bool IsFinished => _samples.IsFinished || !IsPlaying;

    public SoundPlaybackChannel(string path, string endpointId, AudioBusId bus, float clipVolume, bool loop,
        float busVolume, bool busMuted)
    {
        Bus = bus;
        (_reader, var source) = OpenSource(path);
        using var enumerator = new MMDeviceEnumerator();
        _device = enumerator.GetDevice(endpointId);
        try
        {
            WaveFormat targetFormat;
            using (var client = _device.AudioClient) targetFormat = client.MixFormat;
            source = Normalize(source, targetFormat);
            _samples = new ClipSampleProvider(source, _reader, clipVolume, loop, busVolume, busMuted);
            _output = new WasapiOut(_device, AudioClientShareMode.Shared, true, 60);
            _output.Init(new SampleToWaveProvider(_samples));
            _output.PlaybackStopped += (_, e) => { if (e.Exception is not null) Error = e.Exception.Message; };
            _output.Play();
        }
        catch
        {
            _device.Dispose(); _reader.Dispose(); throw;
        }
    }

    public void Update(float? clipVolume = null, float? busVolume = null, bool? busMuted = null, bool? loop = null)
        => _samples.SetSettings(clipVolume, busVolume, busMuted, loop);

    public string? ConsumeError()
    {
        var error = Error;
        Error = null;
        return error;
    }


    public void Dispose()
    {
        try { _output.Stop(); } catch { }
        _output.Dispose(); _reader.Dispose(); _device.Dispose();
    }

    private static (WaveStream Reader, ISampleProvider Source) OpenSource(string path)
    {
        if (Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            var reader = new VorbisWaveReader(path);
            return (reader, reader);
        }
        var audioReader = new AudioFileReader(path);
        return (audioReader, audioReader);
    }

    private static ISampleProvider Normalize(ISampleProvider source, WaveFormat target)
    {
        if (source.WaveFormat.Channels is < 1 or > 2 || target.Channels is < 1 or > 2)
            throw new NotSupportedException("A soundboard aceita áudio mono e estéreo.");
        if (source.WaveFormat.SampleRate != target.SampleRate)
            source = new WdlResamplingSampleProvider(source, target.SampleRate);
        if (source.WaveFormat.Channels == 1 && target.Channels == 2)
            source = new MonoToStereoSampleProvider(source);
        else if (source.WaveFormat.Channels == 2 && target.Channels == 1)
            source = new StereoToMonoSampleProvider(source);
        return source;
    }
}

internal sealed class ClipSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly WaveStream _reader;
    private readonly object _gate = new();
    private float _clipVolume;
    private float _busVolume;
    private bool _busMuted;
    private bool _loop;
    public WaveFormat WaveFormat => _source.WaveFormat;
    public bool IsFinished { get; private set; }

    public ClipSampleProvider(ISampleProvider source, WaveStream reader, float clipVolume, bool loop,
        float busVolume, bool busMuted)
    {
        _source = source; _reader = reader; _clipVolume = clipVolume; _loop = loop;
        _busVolume = busVolume; _busMuted = busMuted;
    }

    public void SetSettings(float? clipVolume, float? busVolume, bool? busMuted, bool? loop)
    {
        lock (_gate)
        {
            if (clipVolume.HasValue) _clipVolume = Math.Clamp(clipVolume.Value, 0f, 1f);
            if (busVolume.HasValue) _busVolume = Math.Clamp(busVolume.Value, 0f, 1f);
            if (busMuted.HasValue) _busMuted = busMuted.Value;
            if (loop.HasValue)
            {
                _loop = loop.Value;
                if (_loop) IsFinished = false;
            }
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        lock (_gate)
        {
            var read = _source.Read(buffer, offset, count);
            if (read == 0 && _loop && _reader.Length > 0)
            {
                _reader.Position = 0;
                read = _source.Read(buffer, offset, count);
            }
            if (read == 0) { IsFinished = true; return 0; }
            var volume = _busMuted ? 0f : _clipVolume * _busVolume;
            for (var i = offset; i < offset + read; i++) buffer[i] *= volume;
            return read;
        }
    }
}

public sealed class SoundPlaybackService : IDisposable
{
    private sealed record ActiveSound(Guid SoundId, List<SoundPlaybackChannel> Channels);
    private readonly List<ActiveSound> _active = [];
    private readonly BusMixer _mixer;

    public SoundPlaybackService(BusMixer mixer)
    {
        _mixer = mixer;
        mixer.Monitor.Changed += OnMixChanged;
        mixer.Transmission.Changed += OnMixChanged;
    }

    public bool IsPlaying(Guid id) => _active.Any(x => x.SoundId == id && x.Channels.Any(c => c.IsPlaying));

    public string? ConsumeError()
    {
        string? error = null;
        foreach (var item in _active)
            foreach (var channel in item.Channels)
            {
                var channelError = channel.ConsumeError();
                if (channelError is null) continue;
                error = error is null ? channelError : $"{error} | {channelError}";
            }
        return error;
    }


    private void OnMixChanged(object? sender, EventArgs e)
    {
        var bus = ReferenceEquals(sender, _mixer.Monitor) ? AudioBusId.Monitor : AudioBusId.Transmission;
        var mix = _mixer.Get(bus);
        // EffectiveGain já embute mute e rotação: com o barramento desroteado o som fica mudo.
        foreach (var item in _active)
            foreach (var channel in item.Channels)
                if (channel.Bus == bus) channel.Update(busVolume: mix.EffectiveGain, busMuted: false);
    }

    public void Play(SoundEntry sound, string? monitorOutput, string? transmissionOutput)
    {
        if (!sound.RouteMonitor && !sound.RouteTransmission)
            throw new InvalidOperationException("Ative Monitor, Transmissão ou ambos para este áudio.");
        var channels = new List<SoundPlaybackChannel>();
        try
        {
            if (sound.RouteMonitor)
            {
                if (string.IsNullOrWhiteSpace(monitorOutput)) throw new InvalidOperationException("Selecione uma saída para Monitor.");
                var mix = _mixer.Monitor;
                channels.Add(new SoundPlaybackChannel(sound.FilePath, monitorOutput, AudioBusId.Monitor,
                    sound.Volume, sound.Loop, mix.EffectiveGain, busMuted: false));
            }
            if (sound.RouteTransmission)
            {
                if (string.IsNullOrWhiteSpace(transmissionOutput)) throw new InvalidOperationException("Selecione uma saída para Transmissão.");
                var mix = _mixer.Transmission;
                channels.Add(new SoundPlaybackChannel(sound.FilePath, transmissionOutput, AudioBusId.Transmission,
                    sound.Volume, sound.Loop, mix.EffectiveGain, busMuted: false));
            }
            _active.Add(new ActiveSound(sound.Id, channels));
        }
        catch { foreach (var channel in channels) channel.Dispose(); throw; }
    }

    public void UpdateSound(SoundEntry sound)
    {
        foreach (var item in _active.Where(x => x.SoundId == sound.Id))
            foreach (var channel in item.Channels) channel.Update(sound.Volume, loop: sound.Loop);
    }

    public void StopSound(Guid id)
    {
        var matches = _active.Where(x => x.SoundId == id).ToArray();
        foreach (var item in matches) { foreach (var channel in item.Channels) channel.Dispose(); _active.Remove(item); }
    }

    public void StopAll()
    {
        foreach (var item in _active) foreach (var channel in item.Channels) channel.Dispose();
        _active.Clear();
    }

    public void PruneFinished()
    {
        foreach (var item in _active.Where(x => x.Channels.All(c => c.IsFinished)).ToArray())
        {
            foreach (var channel in item.Channels) channel.Dispose();
            _active.Remove(item);
        }
    }

    public void Dispose()
    {
        _mixer.Monitor.Changed -= OnMixChanged;
        _mixer.Transmission.Changed -= OnMixChanged;
        StopAll();
    }
}
