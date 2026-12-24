using CamadaAudio.Core;

namespace CamadaAudio.Tests;

public sealed class VoiceEffectsTests
{
    private static float[] Sine(float amplitude, float frequencyHz, float sampleRate, float seconds, int channels = 1)
    {
        var frames = (int)(sampleRate * seconds);
        var buffer = new float[frames * channels];
        for (var f = 0; f < frames; f++)
        {
            var sample = amplitude * MathF.Sin(2f * MathF.PI * frequencyHz * f / sampleRate);
            for (var c = 0; c < channels; c++) buffer[f * channels + c] = sample;
        }
        return buffer;
    }

    private static float PeakOf(float[] buffer, int startFrame, int channels)
    {
        var peak = 0f;
        for (var i = startFrame * channels; i < buffer.Length; i++)
            peak = MathF.Max(peak, MathF.Abs(buffer[i]));
        return peak;
    }

    // ---------------- NoiseGate ----------------

    [Fact]
    public void Gate_SilenceBelowThresholdStaysClosed()
    {
        var gate = new NoiseGate { ThresholdDb = -40f };
        var buffer = Sine(0.001f, 440f, 48000f, 0.1f);
        gate.Process(buffer, 0, buffer.Length, 1, 48000);
        Assert.True(PeakOf(buffer, 0, 1) < 1e-4f);
    }

    [Fact]
    public void Gate_LoudSignalOpensAndPasses()
    {
        var gate = new NoiseGate { ThresholdDb = -40f };
        var buffer = Sine(0.5f, 440f, 48000f, 0.15f);
        gate.Process(buffer, 0, buffer.Length, 1, 48000);
        var latePeak = PeakOf(buffer, buffer.Length * 3 / 4, 1);
        Assert.InRange(latePeak, 0.47f, 0.5f);
    }

    [Fact]
    public void Gate_ClosesAfterSignalStops()
    {
        var gate = new NoiseGate { ThresholdDb = -40f, ReleaseMs = 50f };
        var loud = Sine(0.5f, 440f, 48000f, 0.15f);
        gate.Process(loud, 0, loud.Length, 1, 48000);
        var silence = new float[48000 / 2];
        gate.Process(silence, 0, silence.Length, 1, 48000);
        Assert.True(PeakOf(silence, silence.Length / 2, 1) < 1e-4f);
    }

    // ---------------- Compressor ----------------

    [Fact]
    public void Compressor_SignalBelowThresholdIsUnchanged()
    {
        var comp = new Compressor { ThresholdDb = -10f, Ratio = 8f };
        var buffer = Sine(0.1f, 440f, 48000f, 0.1f);
        var original = (float[])buffer.Clone();
        comp.Process(buffer, 0, buffer.Length, 1, 48000);
        for (var i = 0; i < buffer.Length; i++)
            Assert.True(MathF.Abs(buffer[i] - original[i]) < 1e-3f, $"index {i}: {buffer[i]} vs {original[i]}");
    }

    [Fact]
    public void Compressor_ReducesPeakByExpectedRatio()
    {
        // Input peak -6 dB, threshold -20 dB, ratio 4 -> GR = 14 * (1 - 1/4) = 10.5 dB
        // Expected output peak = 0.5 * 10^(-10.5/20) ~= 0.1493
        var comp = new Compressor { ThresholdDb = -20f, Ratio = 4f, AttackMs = 5f, ReleaseMs = 100f };
        var buffer = Sine(0.5f, 1000f, 48000f, 0.4f);
        comp.Process(buffer, 0, buffer.Length, 1, 48000);
        var latePeak = PeakOf(buffer, (int)(0.3f * 48000), 1);
        Assert.InRange(latePeak, 0.13f, 0.17f);
    }

    [Fact]
    public void Compressor_RatioOneDoesNothing()
    {
        var comp = new Compressor { ThresholdDb = -40f, Ratio = 1f };
        var buffer = Sine(0.9f, 440f, 48000f, 0.05f);
        var original = (float[])buffer.Clone();
        comp.Process(buffer, 0, buffer.Length, 1, 48000);
        for (var i = 0; i < buffer.Length; i++)
            Assert.True(MathF.Abs(buffer[i] - original[i]) < 1e-3f);
    }

    // ---------------- Biquad / Equalizer ----------------

    [Fact]
    public void Biquad_ZeroDbGainIsExactIdentity()
    {
        var filter = Biquad.Peaking(48000f, 1000f, 0f);
        var buffer = Sine(0.5f, 1000f, 48000f, 0.05f);
        var original = (float[])buffer.Clone();
        filter.Process(buffer, 0, buffer.Length, 1);
        for (var i = 0; i < buffer.Length; i++)
            Assert.Equal(original[i], buffer[i], 5);
    }

    [Fact]
    public void Biquad_LowShelfBoostsDcByConfiguredGain()
    {
        // Low shelf DC gain = 10^(gainDb/20); +12 dB -> ~3.981
        var filter = Biquad.LowShelf(48000f, 200f, 12f);
        var buffer = new float[48000];
        Array.Fill(buffer, 1f);
        filter.Process(buffer, 0, buffer.Length, 1);
        Assert.Equal(3.981f, buffer[^1], 2);
    }

    [Fact]
    public void Biquad_HighShelfBoostsNyquistByConfiguredGain()
    {
        var filter = Biquad.HighShelf(48000f, 4000f, 12f);
        var buffer = new float[48000];
        for (var i = 0; i < buffer.Length; i++) buffer[i] = i % 2 == 0 ? 1f : -1f;
        filter.Process(buffer, 0, buffer.Length, 1);
        Assert.Equal(3.981f, MathF.Abs(buffer[^1]), 2);
    }

    [Fact]
    public void Biquad_PeakingBoostsCenterFrequency()
    {
        var filter = Biquad.Peaking(48000f, 1000f, 12f, 1f);
        var buffer = Sine(0.5f, 1000f, 48000f, 0.2f);
        filter.Process(buffer, 0, buffer.Length, 1);
        var latePeak = PeakOf(buffer, (int)(0.15f * 48000), 1);
        // +12 dB -> amplitude x3.981, but peaking at exact center with Q=1 settles near it
        Assert.InRange(latePeak, 0.5f * 3.5f, 0.5f * 4.4f);
    }

    [Fact]
    public void Equalizer_AllGainsZeroSkipsProcessing()
    {
        var eq = new Equalizer();
        var buffer = Sine(0.5f, 440f, 48000f, 0.02f);
        var original = (float[])buffer.Clone();
        eq.Process(buffer, 0, buffer.Length, 1, 48000f);
        Assert.Equal(original, buffer);
    }

    [Fact]
    public void Biquad_IsStableOnLoudStepInput()
    {
        var filter = Biquad.LowShelf(48000f, 200f, 18f);
        var buffer = new float[48000];
        Array.Fill(buffer, 1f);
        filter.Process(buffer, 0, buffer.Length, 1);
        foreach (var sample in buffer)
            Assert.True(float.IsFinite(sample) && MathF.Abs(sample) < 100f);
    }

    // ---------------- Pan ----------------

    [Fact]
    public void Pan_CenterSplitsConstantPower()
    {
        var buffer = new float[100 * 2];
        for (var i = 0; i < buffer.Length; i++) buffer[i] = 1f;
        StereoPan.Process(buffer, 0, 100, 2, 0f);
        Assert.Equal(MathF.Cos(MathF.PI / 4f), buffer[0], 5);
        Assert.Equal(MathF.Sin(MathF.PI / 4f), buffer[1], 5);
    }

    [Fact]
    public void Pan_HardLeftMutesRight()
    {
        var buffer = new float[10 * 2];
        for (var i = 0; i < buffer.Length; i++) buffer[i] = 1f;
        StereoPan.Process(buffer, 0, 10, 2, -1f);
        Assert.Equal(1f, buffer[0], 5);
        Assert.Equal(0f, buffer[1], 5);
    }

    [Fact]
    public void Pan_HardRightMutesLeft()
    {
        var buffer = new float[10 * 2];
        for (var i = 0; i < buffer.Length; i++) buffer[i] = 1f;
        StereoPan.Process(buffer, 0, 10, 2, 1f);
        Assert.Equal(0f, buffer[0], 5);
        Assert.Equal(1f, buffer[1], 5);
    }

    [Fact]
    public void Pan_MonoInputIsUntouched()
    {
        var buffer = Sine(0.5f, 440f, 48000f, 0.01f, channels: 1);
        var original = (float[])buffer.Clone();
        StereoPan.Process(buffer, 0, buffer.Length, 1, 1f);
        Assert.Equal(original, buffer);
    }

    // ---------------- Pipeline ----------------

    [Fact]
    public void Pipeline_DisabledDoesNothing()
    {
        var pipeline = new VoicePipeline();
        var buffer = Sine(0.5f, 440f, 48000f, 0.02f, channels: 2);
        var original = (float[])buffer.Clone();
        pipeline.Process(buffer, 0, buffer.Length, 2, 48000);
        Assert.Equal(original, buffer);
    }

    [Fact]
    public void Pipeline_GateThenPanRunInOrder()
    {
        var pipeline = new VoicePipeline { GateEnabled = true, PanEnabled = true, Pan = -1f };
        pipeline.Gate.ThresholdDb = -40f;
        var buffer = Sine(0.5f, 440f, 48000f, 0.15f, channels: 2);
        pipeline.Process(buffer, 0, buffer.Length, 2, 48000);
        var startFrame = (int)(0.1f * 48000);
        var leftPeak = 0f;
        var rightPeak = 0f;
        for (var f = startFrame; f < buffer.Length / 2; f++)
        {
            leftPeak = MathF.Max(leftPeak, MathF.Abs(buffer[f * 2]));
            rightPeak = MathF.Max(rightPeak, MathF.Abs(buffer[f * 2 + 1]));
        }
        // Gate open (loud) and pan hard left: left keeps signal, right is silent.
        Assert.InRange(leftPeak, 0.45f, 0.5f);
        Assert.True(rightPeak < 1e-4f, $"right peak {rightPeak}");
    }

    [Fact]
    public void Pipeline_PanAppliesToStereoOnly()
    {
        var pipeline = new VoicePipeline { PanEnabled = true, Pan = 1f };
        var buffer = Sine(0.5f, 440f, 48000f, 0.01f, channels: 1);
        var original = (float[])buffer.Clone();
        pipeline.Process(buffer, 0, buffer.Length, 1, 48000);
        Assert.Equal(original, buffer);
    }
}
