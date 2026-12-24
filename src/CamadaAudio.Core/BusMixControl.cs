namespace CamadaAudio.Core;

/// <summary>Pure bus gain/routing rules, independent from WASAPI and UI.
/// Thread-safe; notifies <see cref="Changed"/> when state actually changes.</summary>
public sealed class BusMixControl
{
    private readonly object _gate = new();
    private bool _routed;
    private bool _muted;
    private float _volume = 1f;

    /// <summary>Raised outside the internal lock, on the thread that mutated the state.</summary>
    public event EventHandler? Changed;

    public bool Routed
    {
        get { lock (_gate) return _routed; }
        set { if (Set(ref _routed, value)) RaiseChanged(); }
    }

    public bool Muted
    {
        get { lock (_gate) return _muted; }
        set { if (Set(ref _muted, value)) RaiseChanged(); }
    }

    public float Volume
    {
        get { lock (_gate) return _volume; }
        set
        {
            var clamped = Math.Clamp(value, 0f, 1f);
            if (Set(ref _volume, clamped)) RaiseChanged();
        }
    }

    public float EffectiveGain
    {
        get { lock (_gate) return _routed && !_muted ? Math.Clamp(_volume, 0f, 1f) : 0f; }
    }

    public float MeasureOutputLevel(float inputPeak)
        => Math.Clamp(inputPeak, 0f, 1f) * EffectiveGain;

    private bool Set(ref bool field, bool value)
    {
        lock (_gate)
        {
            if (field == value) return false;
            field = value;
            return true;
        }
    }

    private bool Set(ref float field, float value)
    {
        lock (_gate)
        {
            if (field == value) return false;
            field = value;
            return true;
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
