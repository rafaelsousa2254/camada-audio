using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using CamadaAudio.Core;

namespace CamadaAudio.UI.ViewModels;

public sealed class SoundItemViewModel : INotifyPropertyChanged, IDisposable
{
    private const int SaveDelayMs = 400;
    private readonly MainViewModel _owner;
    private readonly Timer _saveTimer;
    private readonly object _saveGate = new();
    private bool _savePending;
    private bool _disposed;

    public SoundEntry Entry { get; }
    public SoundItemViewModel(MainViewModel owner, SoundEntry entry)
    {
        _owner = owner;
        Entry = entry;
        _saveTimer = new Timer(_ => FlushSave(), null, Timeout.Infinite, Timeout.Infinite);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public Guid Id => Entry.Id;
    public string Name
    {
        get => Entry.Name;
        set
        {
            if (Entry.Name == value) return;
            _ = RenameAsync(value);
        }
    }
    private async Task RenameAsync(string name)
    {
        try
        {
            _owner.Playback.StopSound(Id);
            await Task.Run(() => _owner.Library.Rename(Entry.Id, name));
            Application.Current?.Dispatcher.BeginInvoke(() => OnChanged());
        }
        catch (Exception ex)
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _owner.SetNotice($"Não foi possível renomear: {ex.Message}");
                OnChanged();
            });
        }
    }
    public string Category
    {
        get => Entry.Category;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || Entry.Category == value) return;
            try { _owner.Playback.StopSound(Id); _owner.Library.MoveToCategory(Id, value); FlushSave(); OnChanged(); }
            catch (Exception ex) { _owner.SetNotice($"Não foi possível mover o áudio: {ex.Message}"); }
        }
    }
    public bool RouteMonitor { get => Entry.RouteMonitor; set { Entry.RouteMonitor = value; SaveAndStop(); OnChanged(); } }
    public bool RouteTransmission { get => Entry.RouteTransmission; set { Entry.RouteTransmission = value; SaveAndStop(); OnChanged(); } }
    public bool RouteA2 { get => Entry.RouteA2; set { Entry.RouteA2 = value; SaveAndStop(); OnChanged(); } }
    public bool RouteA3 { get => Entry.RouteA3; set { Entry.RouteA3 = value; SaveAndStop(); OnChanged(); } }
    public bool RouteB2 { get => Entry.RouteB2; set { Entry.RouteB2 = value; SaveAndStop(); OnChanged(); } }
    public bool Loop
    {
        get => Entry.Loop;
        set
        {
            if (Entry.Loop == value) return;
            try { Entry.Loop = value; _owner.Library.Save(); _owner.Playback.UpdateSound(Entry); OnChanged(); }
            catch (Exception ex) { _owner.SetNotice($"Não foi possível atualizar o loop: {ex.Message}"); }
        }
    }
    public float Volume { get => Entry.Volume; set { Entry.Volume = Math.Clamp(value, 0f, 1f); ScheduleSave(); _owner.Playback.UpdateSound(Entry); OnChanged(); } }
    public string Hotkey { get => Entry.Hotkey ?? string.Empty; set { Entry.Hotkey = value; ScheduleSave(); OnChanged(); _owner.RefreshHotkeys(); } }
    public bool IsPlaying => _owner.Playback.IsPlaying(Id);
    public void NotifyPlaying() => OnChanged(nameof(IsPlaying));
    public void FlushSave()
    {
        lock (_saveGate)
        {
            if (_disposed || !_savePending) return;
            _savePending = false;
            _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }
        try { _owner.Library.Save(); }
        catch (Exception ex)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => _owner.SetNotice($"Falha ao salvar: {ex.Message}"));
        }
    }
    public void Dispose()
    {
        FlushSave();
        lock (_saveGate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _saveTimer.Dispose();
    }
    private void ScheduleSave()
    {
        lock (_saveGate)
        {
            if (_disposed) return;
            _savePending = true;
            _saveTimer.Change(SaveDelayMs, Timeout.Infinite);
        }
    }
    private void SaveAndStop()
    {
        try { _owner.Library.Save(); _owner.Playback.StopSound(Id); OnChanged(nameof(IsPlaying)); }
        catch (Exception ex) { _owner.SetNotice($"Não foi possível salvar: {ex.Message}"); }
    }
    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
