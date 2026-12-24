namespace CamadaAudio.Core;

/// <summary>RBJ biquad (transposed direct form II) with per-channel state.</summary>
public sealed class Biquad
{
    private float _b0 = 1f, _b1, _b2, _a1, _a2;
    private float[] _x1 = [], _x2 = [], _y1 = [], _y2 = [];

    public static Biquad LowShelf(float sampleRate, float freq, float gainDb, float q = 0.70710678f)
        => FromCoefficients(Compute(sampleRate, freq, gainDb, q, Kind.LowShelf));

    public static Biquad Peaking(float sampleRate, float freq, float gainDb, float q = 1f)
        => FromCoefficients(Compute(sampleRate, freq, gainDb, q, Kind.Peaking));

    public static Biquad HighShelf(float sampleRate, float freq, float gainDb, float q = 0.70710678f)
        => FromCoefficients(Compute(sampleRate, freq, gainDb, q, Kind.HighShelf));

    private enum Kind { LowShelf, Peaking, HighShelf }

    private readonly record struct Coefficients(float B0, float B1, float B2, float A1, float A2);

    private static Biquad FromCoefficients(Coefficients c)
    {
        var filter = new Biquad { _b0 = c.B0, _b1 = c.B1, _b2 = c.B2, _a1 = c.A1, _a2 = c.A2 };
        return filter;
    }

    private static Coefficients Compute(float sampleRate, float freq, float gainDb, float q, Kind kind)
    {
        var nyquist = sampleRate / 2f;
        var f = Math.Clamp(freq, 1f, nyquist * 0.99f);
        var a = MathF.Pow(10f, gainDb / 40f);
        var w0 = 2f * MathF.PI * f / sampleRate;
        var cos = MathF.Cos(w0);
        var sin = MathF.Sin(w0);
        var alpha = sin / (2f * MathF.Max(q, 0.01f));
        var sqrtA = MathF.Sqrt(a);

        float b0, b1, b2, a0, a1, a2;
        switch (kind)
        {
            case Kind.Peaking:
                b0 = 1f + alpha * a;
                b1 = -2f * cos;
                b2 = 1f - alpha * a;
                a0 = 1f + alpha / a;
                a1 = -2f * cos;
                a2 = 1f - alpha / a;
                break;
            case Kind.LowShelf:
                b0 = a * ((a + 1f) - (a - 1f) * cos + 2f * sqrtA * alpha);
                b1 = 2f * a * ((a - 1f) - (a + 1f) * cos);
                b2 = a * ((a + 1f) - (a - 1f) * cos - 2f * sqrtA * alpha);
                a0 = (a + 1f) + (a - 1f) * cos + 2f * sqrtA * alpha;
                a1 = -2f * ((a - 1f) + (a + 1f) * cos);
                a2 = (a + 1f) + (a - 1f) * cos - 2f * sqrtA * alpha;
                break;
            default:
                b0 = a * ((a + 1f) + (a - 1f) * cos + 2f * sqrtA * alpha);
                b1 = -2f * a * ((a - 1f) + (a + 1f) * cos);
                b2 = a * ((a + 1f) + (a - 1f) * cos - 2f * sqrtA * alpha);
                a0 = (a + 1f) - (a - 1f) * cos + 2f * sqrtA * alpha;
                a1 = 2f * ((a - 1f) - (a + 1f) * cos);
                a2 = (a + 1f) - (a - 1f) * cos - 2f * sqrtA * alpha;
                break;
        }
        return new Coefficients(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
    }

    public void Process(float[] buffer, int offset, int count, int channels)
    {
        if (channels < 1 || count < channels) return;
        if (_x1.Length != channels)
        {
            _x1 = new float[channels];
            _x2 = new float[channels];
            _y1 = new float[channels];
            _y2 = new float[channels];
        }
        var frames = count / channels;
        for (var f = 0; f < frames; f++)
        {
            var idx = offset + f * channels;
            for (var c = 0; c < channels; c++)
            {
                var x = buffer[idx + c];
                var y = _b0 * x + _x1[c];
                _x1[c] = _b1 * x - _a1 * y + _x2[c];
                _x2[c] = _b2 * x - _a2 * y;
                buffer[idx + c] = y;
            }
        }
    }
}

/// <summary>Three-band equalizer (low shelf + peaking + high shelf).</summary>
public sealed class Equalizer
{
    private float _lowGainDb, _midGainDb, _highGainDb;
    private float _lowFreq = 120f, _midFreq = 1000f, _highFreq = 8000f;
    private float _midQ = 1f;
    private Biquad? _low, _mid, _high;
    private float _builtSampleRate;
    private bool _dirty = true;

    public float LowGainDb { get => _lowGainDb; set { _lowGainDb = value; _dirty = true; } }
    public float MidGainDb { get => _midGainDb; set { _midGainDb = value; _dirty = true; } }
    public float HighGainDb { get => _highGainDb; set { _highGainDb = value; _dirty = true; } }
    public float LowFreq { get => _lowFreq; set { _lowFreq = value; _dirty = true; } }
    public float MidFreq { get => _midFreq; set { _midFreq = value; _dirty = true; } }
    public float HighFreq { get => _highFreq; set { _highFreq = value; _dirty = true; } }
    public float MidQ { get => _midQ; set { _midQ = value; _dirty = true; } }

    public void Process(float[] buffer, int offset, int count, int channels, float sampleRate)
    {
        if (channels < 1 || count < channels) return;
        if (Math.Abs(_lowGainDb) < 0.01f && Math.Abs(_midGainDb) < 0.01f && Math.Abs(_highGainDb) < 0.01f)
            return;
        if (_dirty || _builtSampleRate != sampleRate || _low is null || _mid is null || _high is null)
        {
            _low = Biquad.LowShelf(sampleRate, _lowFreq, _lowGainDb);
            _mid = Biquad.Peaking(sampleRate, _midFreq, _midGainDb, _midQ);
            _high = Biquad.HighShelf(sampleRate, _highFreq, _highGainDb);
            _builtSampleRate = sampleRate;
            _dirty = false;
        }
        _low.Process(buffer, offset, count, channels);
        _mid.Process(buffer, offset, count, channels);
        _high.Process(buffer, offset, count, channels);
    }
}

/// <summary>Instant-attack, exponential-release noise gate with hysteresis.</summary>
public sealed class NoiseGate
{
    private float _envelope;
    private float _gain;
    private bool _open;

    public float ThresholdDb { get; set; } = -45f;
    public float HysteresisDb { get; set; } = 6f;
    public float AttackMs { get; set; } = 1f;
    public float ReleaseMs { get; set; } = 50f;

    public void Process(float[] buffer, int offset, int count, int channels, int sampleRate)
    {
        if (channels < 1 || count < channels || sampleRate < 1) return;
        var openThreshold = MathF.Pow(10f, ThresholdDb / 20f);
        var closeThreshold = MathF.Pow(10f, (ThresholdDb - HysteresisDb) / 20f);
        var envelopeRelease = MathF.Exp(-1f / (sampleRate * MathF.Max(ReleaseMs, 1f) / 1000f));
        var gainAttack = MathF.Exp(-1f / (sampleRate * MathF.Max(AttackMs, 0.1f) / 1000f));
        var gainRelease = MathF.Exp(-1f / (sampleRate * MathF.Max(ReleaseMs, 1f) / 1000f));
        var frames = count / channels;
        for (var f = 0; f < frames; f++)
        {
            var idx = offset + f * channels;
            var peak = 0f;
            for (var c = 0; c < channels; c++) peak = MathF.Max(peak, MathF.Abs(buffer[idx + c]));
            _envelope = MathF.Max(peak, _envelope * envelopeRelease);
            if (!_open && _envelope >= openThreshold) _open = true;
            else if (_open && _envelope < closeThreshold) _open = false;
            var target = _open ? 1f : 0f;
            var coef = target > _gain ? gainAttack : gainRelease;
            _gain = target + (_gain - target) * coef;
            if (_gain != 1f)
                for (var c = 0; c < channels; c++) buffer[idx + c] *= _gain;
        }
    }
}

/// <summary>Feed-forward peak compressor with attack/release smoothing.</summary>
public sealed class Compressor
{
    private float _gainDb;

    public float ThresholdDb { get; set; } = -18f;
    public float Ratio { get; set; } = 4f;
    public float AttackMs { get; set; } = 5f;
    public float ReleaseMs { get; set; } = 100f;
    public float MakeupDb { get; set; }

    public void Process(float[] buffer, int offset, int count, int channels, int sampleRate)
    {
        if (channels < 1 || count < channels || sampleRate < 1) return;
        var ratio = Math.Clamp(Ratio, 1f, 50f);
        var attack = MathF.Exp(-1f / (sampleRate * MathF.Max(AttackMs, 0.1f) / 1000f));
        var release = MathF.Exp(-1f / (sampleRate * MathF.Max(ReleaseMs, 1f) / 1000f));
        var makeup = MathF.Pow(10f, MakeupDb / 20f);
        var frames = count / channels;
        for (var f = 0; f < frames; f++)
        {
            var idx = offset + f * channels;
            var peak = 0f;
            for (var c = 0; c < channels; c++) peak = MathF.Max(peak, MathF.Abs(buffer[idx + c]));
            var levelDb = 20f * MathF.Log10(MathF.Max(peak, 1e-10f));
            var over = levelDb - ThresholdDb;
            var targetDb = over > 0f ? -over * (1f - 1f / ratio) : 0f;
            var coef = targetDb < _gainDb ? attack : release;
            _gainDb = targetDb + (_gainDb - targetDb) * coef;
            var gain = MathF.Pow(10f, _gainDb / 20f) * makeup;
            if (Math.Abs(gain - 1f) > 1e-6f)
                for (var c = 0; c < channels; c++) buffer[idx + c] *= gain;
        }
    }
}

/// <summary>Constant-power stereo pan (pan -1 = left, 0 = center, 1 = right).</summary>
public static class StereoPan
{
    public static void Process(float[] buffer, int offset, int frameCount, int channels, float pan)
    {
        if (channels != 2 || frameCount < 1) return;
        var p = Math.Clamp(pan, -1f, 1f);
        var angle = (p + 1f) * MathF.PI / 4f;
        var left = MathF.Cos(angle);
        var right = MathF.Sin(angle);
        for (var f = 0; f < frameCount; f++)
        {
            var idx = offset + f * 2;
            buffer[idx] *= left;
            buffer[idx + 1] *= right;
        }
    }
}

/// <summary>Voice chain: gate -> compressor -> EQ -> pan, applied in place.</summary>
public sealed class VoicePipeline
{
    public NoiseGate Gate { get; } = new();
    public Compressor Compressor { get; } = new();
    public Equalizer Eq { get; } = new();

    public bool GateEnabled { get; set; }
    public bool CompressorEnabled { get; set; }
    public bool EqEnabled { get; set; }
    public bool PanEnabled { get; set; }
    public float Pan { get; set; }

    public bool AnyEnabled => GateEnabled || CompressorEnabled || EqEnabled || PanEnabled;

    public void Process(float[] buffer, int offset, int count, int channels, int sampleRate)
    {
        if (!AnyEnabled || count < channels || channels < 1) return;
        if (GateEnabled) Gate.Process(buffer, offset, count, channels, sampleRate);
        if (CompressorEnabled) Compressor.Process(buffer, offset, count, channels, sampleRate);
        if (EqEnabled) Eq.Process(buffer, offset, count, channels, sampleRate);
        if (PanEnabled) StereoPan.Process(buffer, offset, count / channels, channels, Pan);
    }
}
