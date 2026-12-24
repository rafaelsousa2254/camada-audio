namespace CamadaAudio.Core;

/// <summary>Single source of truth for bus mix state, shared by the capture
/// engine and the soundboard so volume/mute/routed can never diverge.</summary>
public sealed class BusMixer
{
    public BusMixControl Monitor { get; } = new();
    public BusMixControl Transmission { get; } = new();

    public BusMixControl Get(AudioBusId bus)
        => bus == AudioBusId.Monitor ? Monitor : Transmission;
}
