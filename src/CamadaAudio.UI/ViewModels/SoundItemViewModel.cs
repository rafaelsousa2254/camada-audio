using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using CamadaAudio.Core;

namespace CamadaAudio.UI.ViewModels;

public sealed class SoundItemViewModel : INotifyPropertyChanged
{
    private const int SaveDelayMs = 400;
    private readonly MainViewModel _owner;
    private readonly Timer _saveTimer;
    private readonly object _saveGate = new();
    private bool _savePending;

    public SoundEntry Entry { get; }
    public SoundItemViewModel(MainViewModel owner, SoundEntry entry)
    {
        _owner = owner;
        Entry = entry;
        _saveTimer = new Timer(_ => FlushSave(), null, Timeout.Infinite, Timeout.Infinite);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public Guid Id => Entry.Id;
    public string FileName => Path.GetFileName(Entry.FilePath);
    public string Name
    {
        get => Entry.Name;
        set
        {
            if (Entry.Name == value) return;
            try { _owner.Library.Rename(Entry.Id, value); OnChanged(); OnChanged(nameof(FileName)); }
            catch (Exception ex) { _owner.SetNotice($"Não foi possível renomear: {ex.Message}"); }
        }
    }
    public string Category
    {
        get => Entry.Category;
        set
        {
            if (Entry.Category == value) return;
            try { _owner.Playback.StopSound(Id); _owner.Library.MoveToCategory(Id, value); FlushSave(); OnChanged(); OnChanged(nameof(FileName)); }
            catch (Exception ex) { _owner.SetNotice($"Não foi possível mover o áudio: {ex.Message}"); }
        }
    }
    public bool RouteMonitor { get => Entry.RouteMonitor; set { Entry.RouteMonitor = value; SaveAndStop(); OnChanged(); } }
    public bool RouteTransmission { get => Entry.RouteTransmission; set { Entry.RouteTransmission = value; SaveAndStop(); OnChanged(); } }
    public bool Loop { get => Entry.Loop; set { Entry.Loop = value; _owner.Library.Save(); _owner.Playback.UpdateSound(Entry); OnChanged(); } }
    public float Volume { get => Entry.Volume; set { Entry.Volume = Math.Clamp(value, 0f, 1f); ScheduleSave(); _owner.Playback.UpdateSound(Entry); OnChanged(); } }
    public string Hotkey { get => Entry.Hotkey ?? string.Empty; set { Entry.Hotkey = value; ScheduleSave(); OnChanged(); } }
    public bool IsPlaying => _owner.Playback.IsPlaying(Id);
    public void NotifyPlaying() => OnChanged(nameof(IsPlaying));
    public void FlushSave()
    {
        lock (_saveGate)
        {
            if (!_savePending) return;
            _savePending = false;
            _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }
        try { _owner.Library.Save(); }
        catch (Exception ex)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => _owner.SetNotice($"Falha ao salvar: {ex.Message}"));
        }
    }
    private void ScheduleSave()
    {
        lock (_saveGate)
        {
            _savePending = true;
            _saveTimer.Change(SaveDelayMs, Timeout.Infinite);
        }
    }
    private void SaveAndStop() { _owner.Library.Save(); _owner.Playback.StopSound(Id); OnChanged(nameof(IsPlaying)); }
    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
