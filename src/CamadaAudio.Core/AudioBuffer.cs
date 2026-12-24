namespace CamadaAudio.Core;

/// <summary>Sample encoding of a raw audio buffer, decoupled from NAudio.</summary>
public enum SampleFormat { Unsupported, Pcm16, IeeeFloat32 }

/// <summary>Pure buffer gain and peak measurement, independent from NAudio and WASAPI.</summary>
public static class AudioBuffer
{
    public static void ApplyGain(byte[] data, int count, SampleFormat format, float gain)
    {
        if (Math.Abs(gain - 1f) < 0.001f) return;
        if (format == SampleFormat.IeeeFloat32)
        {
            for (var i = 0; i + 3 < count; i += 4)
            {
                var sample = BitConverter.ToSingle(data, i) * gain;
                BitConverter.GetBytes(Math.Clamp(sample, -1f, 1f)).CopyTo(data, i);
            }
        }
        else if (format == SampleFormat.Pcm16)
        {
            for (var i = 0; i + 1 < count; i += 2)
            {
                var sample = (int)(BitConverter.ToInt16(data, i) * gain);
                BitConverter.GetBytes((short)Math.Clamp(sample, short.MinValue, short.MaxValue)).CopyTo(data, i);
            }
        }
    }

    public static float MeasurePeak(byte[] data, int count, SampleFormat format)
    {
        var peak = 0f;
        if (format == SampleFormat.IeeeFloat32)
        {
            for (var i = 0; i + 3 < count; i += 4) peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(data, i)));
        }
        else if (format == SampleFormat.Pcm16)
        {
            for (var i = 0; i + 1 < count; i += 2) peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(data, i) / 32768f));
        }
        return Math.Clamp(peak, 0f, 1f);
    }
}
