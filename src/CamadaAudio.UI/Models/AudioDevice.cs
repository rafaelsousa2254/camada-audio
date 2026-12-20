namespace CamadaAudio.UI.Models;

public sealed record AudioDevice(string Id, string Name)
{
    public override string ToString() => Name;
}
