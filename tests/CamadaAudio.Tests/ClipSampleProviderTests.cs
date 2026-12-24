using CamadaAudio.AudioEngine;
using NAudio.Wave;

namespace CamadaAudio.Tests;

public class ClipSampleProviderTests
{
    private sealed class FakeSource(float[] data) : ISampleProvider
    {
        private int _position;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        public void Rewind() => _position = 0;
        public int Read(float[] buffer, int offset, int count)
        {
            var available = data.Length - _position;
            if (available <= 0) return 0;
            var read = Math.Min(count, available);
            Array.Copy(data, _position, buffer, offset, read);
            _position += read;
            return read;
        }
    }

    private sealed class FakeWaveStream(long lengthBytes, Action? onSeek) : WaveStream
    {
        public override WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);
        public override long Length => lengthBytes;
        private long _position;
        public override long Position
        {
            get => _position;
            set { _position = value; onSeek?.Invoke(); }
        }
        public override int Read(byte[] buffer, int offset, int count) => 0;
    }

    private static ClipSampleProvider Create(float[] data, float clip, float bus, bool muted, bool loop, FakeWaveStream? reader = null)
    {
        var source = new FakeSource(data);
        reader ??= new FakeWaveStream(data.Length * 4, source.Rewind);
        return new ClipSampleProvider(source, reader, clip, loop, bus, muted);
    }

    [Fact]
    public void Read_AppliesClipTimesBusVolume()
    {
        var provider = Create([1f, 1f, 1f, 1f], clip: 0.5f, bus: 0.4f, muted: false, loop: false);
        var buffer = new float[4];

        var read = provider.Read(buffer, 0, 4);

        Assert.Equal(4, read);
        Assert.All(buffer, s => Assert.Equal(0.2f, s, 3));
        Assert.False(provider.IsFinished);
    }

    [Fact]
    public void Read_WhenMuted_OutputIsSilent()
    {
        var provider = Create([1f, 1f], clip: 1f, bus: 1f, muted: true, loop: false);
        var buffer = new float[2];

        provider.Read(buffer, 0, 2);

        Assert.All(buffer, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Read_WithoutLoop_EndOfSource_SetsIsFinished()
    {
        var provider = Create([1f, 1f], clip: 1f, bus: 1f, muted: false, loop: false);
        var buffer = new float[4];

        Assert.Equal(2, provider.Read(buffer, 0, 4));
        Assert.False(provider.IsFinished);
        Assert.Equal(0, provider.Read(buffer, 0, 4));
        Assert.True(provider.IsFinished);
    }

    [Fact]
    public void Read_WithLoop_RewindsAndKeepsPlaying()
    {
        var provider = Create([1f, 1f, 1f, 1f], clip: 1f, bus: 1f, muted: false, loop: true);
        var buffer = new float[4];

        Assert.Equal(4, provider.Read(buffer, 0, 4));
        Assert.False(provider.IsFinished);
        Assert.Equal(4, provider.Read(buffer, 0, 4));
        Assert.False(provider.IsFinished);
        Assert.All(buffer, s => Assert.Equal(1f, s));
    }

    [Fact]
    public void SetSettings_UpdatesVolumeOnNextRead()
    {
        var provider = Create([1f, 1f], clip: 1f, bus: 1f, muted: false, loop: false);
        provider.SetSettings(clipVolume: 0.5f, busVolume: 0.5f, busMuted: null, loop: null);
        var buffer = new float[2];

        provider.Read(buffer, 0, 2);

        Assert.All(buffer, s => Assert.Equal(0.25f, s, 3));
    }

    [Fact]
    public void SetSettings_EnablingLoop_ClearsIsFinished()
    {
        var provider = Create([1f], clip: 1f, bus: 1f, muted: false, loop: false);
        var buffer = new float[2];
        provider.Read(buffer, 0, 2);
        provider.Read(buffer, 0, 2);
        Assert.True(provider.IsFinished);

        provider.SetSettings(clipVolume: null, busVolume: null, busMuted: null, loop: true);

        Assert.False(provider.IsFinished);
    }

    [Fact]
    public void SetSettings_ClampsVolumesToUnitRange()
    {
        var provider = Create([1f, 1f], clip: 1f, bus: 1f, muted: false, loop: false);
        provider.SetSettings(clipVolume: 5f, busVolume: -1f, busMuted: null, loop: null);
        var buffer = new float[2];

        provider.Read(buffer, 0, 2);

        Assert.All(buffer, s => Assert.Equal(0f, s, 3));
    }
}
