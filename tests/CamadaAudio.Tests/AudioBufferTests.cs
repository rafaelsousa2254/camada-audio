using CamadaAudio.Core;

namespace CamadaAudio.Tests;

public sealed class AudioBufferTests
{
    private static byte[] Floats(params float[] samples)
    {
        var bytes = new byte[samples.Length * 4];
        for (var i = 0; i < samples.Length; i++)
            BitConverter.GetBytes(samples[i]).CopyTo(bytes, i * 4);
        return bytes;
    }

    private static byte[] Pcm(params short[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
            BitConverter.GetBytes(samples[i]).CopyTo(bytes, i * 2);
        return bytes;
    }

    private static float[] ReadFloats(byte[] bytes, int count)
    {
        var samples = new float[count / 4];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = BitConverter.ToSingle(bytes, i * 4);
        return samples;
    }

    private static short[] ReadPcm(byte[] bytes, int count)
    {
        var samples = new short[count / 2];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = BitConverter.ToInt16(bytes, i * 2);
        return samples;
    }

    [Fact]
    public void ApplyGain_UnityGainLeavesBufferUntouched()
    {
        var data = Floats(0.5f, -0.25f, 1f);
        var original = (byte[])data.Clone();
        AudioBuffer.ApplyGain(data, data.Length, SampleFormat.IeeeFloat32, 1f);
        Assert.Equal(original, data);
    }

    [Fact]
    public void ApplyGain_Float32_ScalesAndClampsToFullScale()
    {
        var data = Floats(0.4f, 0.8f, -0.9f, -0.3f);
        AudioBuffer.ApplyGain(data, data.Length, SampleFormat.IeeeFloat32, 2f);
        var samples = ReadFloats(data, data.Length);
        Assert.Equal(0.8f, samples[0], 5);
        Assert.Equal(1f, samples[1]);
        Assert.Equal(-1f, samples[2]);
        Assert.Equal(-0.6f, samples[3], 5);
    }

    [Fact]
    public void ApplyGain_Pcm16_ScalesAndClampsToShortRange()
    {
        var data = Pcm(10000, 20000, -20000, -30000);
        AudioBuffer.ApplyGain(data, data.Length, SampleFormat.Pcm16, 2f);
        var samples = ReadPcm(data, data.Length);
        Assert.Equal(20000, samples[0]);
        Assert.Equal(short.MaxValue, samples[1]);
        Assert.Equal(short.MinValue, samples[2]);
        Assert.Equal(short.MinValue, samples[3]);
    }

    [Fact]
    public void ApplyGain_Pcm16_AttenuatesBelowUnity()
    {
        var data = Pcm(16000, -8000);
        AudioBuffer.ApplyGain(data, data.Length, SampleFormat.Pcm16, 0.5f);
        var samples = ReadPcm(data, data.Length);
        Assert.Equal(8000, samples[0]);
        Assert.Equal(-4000, samples[1]);
    }

    [Fact]
    public void ApplyGain_UnsupportedFormatLeavesBufferUntouched()
    {
        var data = Pcm(1234, -1234);
        var original = (byte[])data.Clone();
        AudioBuffer.ApplyGain(data, data.Length, SampleFormat.Unsupported, 4f);
        Assert.Equal(original, data);
    }

    [Fact]
    public void ApplyGain_IgnoresTrailingPartialSample()
    {
        var data = Floats(0.5f, 0.5f);
        AudioBuffer.ApplyGain(data, count: 6, SampleFormat.IeeeFloat32, 2f);
        var samples = ReadFloats(data, data.Length);
        Assert.Equal(1f, samples[0]);
        Assert.Equal(0.5f, samples[1]);
    }

    [Fact]
    public void MeasurePeak_Float32_ReturnsMaxAbsoluteValue()
    {
        var data = Floats(0.1f, -0.9f, 0.5f);
        Assert.Equal(0.9f, AudioBuffer.MeasurePeak(data, data.Length, SampleFormat.IeeeFloat32), 5);
    }

    [Fact]
    public void MeasurePeak_Pcm16_ScalesToUnitRange()
    {
        var positive = Pcm(short.MaxValue);
        var negative = Pcm(short.MinValue);
        Assert.Equal(32767f / 32768f, AudioBuffer.MeasurePeak(positive, positive.Length, SampleFormat.Pcm16), 5);
        Assert.Equal(1f, AudioBuffer.MeasurePeak(negative, negative.Length, SampleFormat.Pcm16), 5);
    }

    [Fact]
    public void MeasurePeak_ClampsAboveFullScale()
    {
        var data = Floats(2.5f, -3f);
        Assert.Equal(1f, AudioBuffer.MeasurePeak(data, data.Length, SampleFormat.IeeeFloat32));
    }

    [Fact]
    public void MeasurePeak_UnsupportedFormatReturnsZero()
    {
        var data = Pcm(short.MaxValue);
        Assert.Equal(0f, AudioBuffer.MeasurePeak(data, data.Length, SampleFormat.Unsupported));
    }

    [Fact]
    public void MeasurePeak_EmptyBufferReturnsZero()
    {
        Assert.Equal(0f, AudioBuffer.MeasurePeak([], 0, SampleFormat.Pcm16));
        Assert.Equal(0f, AudioBuffer.MeasurePeak([], 0, SampleFormat.IeeeFloat32));
    }
}
