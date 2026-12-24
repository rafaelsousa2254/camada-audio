namespace CamadaAudio.Core;

/// <summary>Single source of truth for bus mix state, shared by the capture
/// engine, the soundboard and the UI so volume/mute/routed can never diverge.</summary>
public sealed class BusMixer
{
    public BusMixControl A1 { get; } = new();
    public BusMixControl A2 { get; } = new();
    public BusMixControl A3 { get; } = new();
    public BusMixControl B1 { get; } = new();
    public BusMixControl B2 { get; } = new();

    public BusMixControl Get(AudioBusId bus) => bus switch
    {
        AudioBusId.A1 => A1,
        AudioBusId.A2 => A2,
        AudioBusId.A3 => A3,
        AudioBusId.B1 => B1,
        _ => B2
    };
}
