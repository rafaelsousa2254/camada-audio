using CamadaAudio.Core;
using NAudio.Wave;

namespace CamadaAudio.AudioEngine;

/// <summary>Applies the voice pipeline to a sample stream as it is pulled by the mixer.</summary>
public sealed class ProcessingSampleProvider(ISampleProvider source, VoicePipeline pipeline) : ISampleProvider
{
    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        var read = source.Read(buffer, offset, count);
        if (read > 0 && pipeline.AnyEnabled)
            pipeline.Process(buffer, offset, read, WaveFormat.Channels, WaveFormat.SampleRate);
        return read;
    }
}
