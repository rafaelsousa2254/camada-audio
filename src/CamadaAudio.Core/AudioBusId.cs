namespace CamadaAudio.Core;

/// <summary>Barramentos de saída: A1–A3 são físicos (o que você escuta),
/// B1–B2 são virtuais (o que outros aplicativos recebem como microfone).</summary>
public enum AudioBusId { A1, A2, A3, B1, B2 }

public static class AudioBusIdExtensions
{
    public static readonly IReadOnlyList<AudioBusId> All = [AudioBusId.A1, AudioBusId.A2, AudioBusId.A3, AudioBusId.B1, AudioBusId.B2];

    public static bool IsPhysical(this AudioBusId bus) => bus is AudioBusId.A1 or AudioBusId.A2 or AudioBusId.A3;

    public static bool IsVirtual(this AudioBusId bus) => bus is AudioBusId.B1 or AudioBusId.B2;
}
