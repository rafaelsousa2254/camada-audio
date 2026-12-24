using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace CamadaAudio.AudioEngine;

public enum DeviceChangeKind { StateChanged, Added, Removed, DefaultChanged }

public sealed record DeviceChange(string DeviceId, DeviceChangeKind Kind, DeviceState State);

/// <summary>Repassa as notificações de endpoint do WASAPI (IMMNotificationClient)
/// como um único evento; callbacks chegam na thread COM do sistema.</summary>
public sealed class DeviceChangeWatcher : IMMNotificationClient, IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly object _gate = new();
    private bool _disposed;

    public event EventHandler<DeviceChange>? Changed;

    public DeviceChangeWatcher() => _enumerator.RegisterEndpointNotificationCallback(this);

    public void OnDeviceStateChanged(string deviceId, DeviceState newState)
        => Raise(new DeviceChange(deviceId, DeviceChangeKind.StateChanged, newState));

    public void OnDeviceAdded(string deviceId)
        => Raise(new DeviceChange(deviceId, DeviceChangeKind.Added, DeviceState.Active));

    public void OnDeviceRemoved(string deviceId)
        => Raise(new DeviceChange(deviceId, DeviceChangeKind.Removed, DeviceState.NotPresent));

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        => Raise(new DeviceChange(defaultDeviceId, DeviceChangeKind.DefaultChanged, DeviceState.Active));

    public void OnPropertyValueChanged(string deviceId, PropertyKey key)
    {
        // Mudança de propriedade (nome, volume do endpoint) não afeta o roteamento.
    }

    private void Raise(DeviceChange change)
    {
        lock (_gate)
        {
            if (_disposed) return;
        }
        try { Changed?.Invoke(this, change); }
        catch { /* um consumidor com erro não pode derrubar o callback COM */ }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
        _enumerator.Dispose();
    }
}
