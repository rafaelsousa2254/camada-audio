namespace CamadaAudio.Core;

/// <summary>Pure bus gain/routing rules, independent from WASAPI and UI.</summary>
public sealed class BusMixControl
{
    public bool Routed { get; set; }
    public bool Muted { get; set; }
    public float Volume { get; set; } = 1f;

    public float EffectiveGain => Routed && !Muted ? Math.Clamp(Volume, 0f, 1f) : 0f;

    public float MeasureOutputLevel(float inputPeak)
        => Math.Clamp(inputPeak, 0f, 1f) * EffectiveGain;
}
