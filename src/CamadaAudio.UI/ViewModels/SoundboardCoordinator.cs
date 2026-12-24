using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CamadaAudio.AudioEngine;
using CamadaAudio.Core;

namespace CamadaAudio.UI.ViewModels;

/// <summary>Soundboard flow: library import/remove/reload and playback of
/// sound clips through the shared <see cref="BusMixer"/> outputs.</summary>
public sealed class SoundboardCoordinator : IDisposable
{
    private readonly MainViewModel _vm;

    public SoundLibraryService Library { get; }
    public SoundPlaybackService Playback { get; }

    public SoundboardCoordinator(MainViewModel vm, BusMixer mixer)
    {
        _vm = vm;
        var libraryRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CamadaAudio", "Biblioteca");
        Library = new SoundLibraryService(libraryRoot);
        Playback = new SoundPlaybackService(mixer);
    }

    public void Reload()
    {
        foreach (var item in _vm.Sounds) item.Dispose();
        _vm.Sounds.Clear();
        foreach (var entry in Library.Snapshot()) _vm.Sounds.Add(new SoundItemViewModel(_vm, entry));
        _vm.Categories.Clear();
        foreach (var category in Library.CategorySnapshot()) _vm.Categories.Add(category);
        _vm.RefreshHotkeys();
    }

    public async void Import(string[] files, string category)
    {
        try
        {
            category = SoundLibraryService.SanitizeCategory(string.IsNullOrWhiteSpace(category) ? "Geral" : category);
            if (category.Length == 0) category = "Geral";
            _vm.Busy = true;
            try
            {
                var count = await Task.Run(() => Library.Import(files, category).Count);
                Application.Current?.Dispatcher.Invoke(Reload);
                _vm.SetNotice(count == 1 ? "1 áudio importado na biblioteca." : $"{count} áudios importados na biblioteca.");
            }
            finally { _vm.Busy = false; }
        }
        catch (Exception ex) { _vm.SetNotice($"Falha ao importar: {ex.Message}"); }
    }

    public void Play(SoundItemViewModel? item)
    {
        if (item is null) return;
        try
        {
            Playback.PruneFinished();
            var outputs = new Dictionary<AudioBusId, string>();
            if (!string.IsNullOrWhiteSpace(_vm.MonitorOutputId)) outputs[AudioBusId.A1] = _vm.MonitorOutputId!;
            if (!string.IsNullOrWhiteSpace(_vm.TransmissionOutputId)) outputs[AudioBusId.B1] = _vm.TransmissionOutputId!;
            if (_vm.SelectedA2Output is not null) outputs[AudioBusId.A2] = _vm.SelectedA2Output.Id;
            if (_vm.SelectedA3Output is not null) outputs[AudioBusId.A3] = _vm.SelectedA3Output.Id;
            if (_vm.SelectedB2Output is not null) outputs[AudioBusId.B2] = _vm.SelectedB2Output.Id;
            Playback.Play(item.Entry, outputs);
            item.NotifyPlaying();
        }
        catch (Exception ex) { _vm.SetNotice(ex.Message); }
    }

    public void Stop(SoundItemViewModel? item)
    {
        if (item is null) return;
        try
        {
            Playback.StopSound(item.Id);
            item.NotifyPlaying();
        }
        catch (Exception ex) { _vm.SetNotice($"Não foi possível parar: {ex.Message}"); }
    }

    public void StopAll()
    {
        try
        {
            Playback.StopAll();
            foreach (var item in _vm.Sounds) item.NotifyPlaying();
            _vm.SetNotice("Todos os áudios foram parados.");
        }
        catch (Exception ex) { _vm.SetNotice($"Não foi possível parar os áudios: {ex.Message}"); }
    }

    public async Task RemoveAsync(SoundItemViewModel? item)
    {
        if (item is null) return;
        var name = item.Name;
        var confirm = MessageBox.Show($"Remover \"{name}\" da biblioteca? O arquivo de áudio será excluído.",
            "Remover áudio", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        _vm.Busy = true;
        try
        {
            Playback.StopSound(item.Id);
            await Task.Run(() =>
            {
                Library.Remove(item.Id);
                item.Dispose();
            });
            Application.Current?.Dispatcher.Invoke(() => _vm.Sounds.Remove(item));
            _vm.SetNotice($"\"{name}\" removido da biblioteca.");
        }
        catch (Exception ex) { _vm.SetNotice($"Não foi possível remover: {ex.Message}"); }
        finally { _vm.Busy = false; }
    }

    public void Dispose() => Playback.Dispose();
}
