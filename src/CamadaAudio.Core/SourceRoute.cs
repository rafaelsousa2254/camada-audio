namespace CamadaAudio.Core;

/// <summary>Which buses a source (microphone, sound, app) feeds.
/// Pure routing state — the engine applies it on every buffer.</summary>
public sealed class SourceRoute
{
    private readonly object _gate = new();
    private readonly HashSet<AudioBusId> _buses;

    public event EventHandler? Changed;

    public SourceRoute() : this([AudioBusId.A1, AudioBusId.B1]) { }

    public SourceRoute(IEnumerable<AudioBusId> buses)
    {
        _buses = new HashSet<AudioBusId>(buses);
    }

    public bool Has(AudioBusId bus)
    {
        lock (_gate) return _buses.Contains(bus);
    }

    public void Set(AudioBusId bus, bool on)
    {
        lock (_gate)
        {
            var changed = on ? _buses.Add(bus) : _buses.Remove(bus);
            if (!changed) return;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyCollection<AudioBusId> Snapshot()
    {
        lock (_gate) return _buses.ToArray();
    }
}
