using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CamadaAudio.Core;

namespace CamadaAudio.UI.ViewModels;

/// <summary>Profile persistence flow: SQLite store access, settings capture/apply
/// and user notices. The VM exposes only thin command forwards.</summary>
public sealed class ProfilesCoordinator
{
    private readonly MainViewModel _vm;
    public ProfileStore? Store { get; }
    public bool Available => Store is not null;
    public string? OpenError { get; }

    public ProfilesCoordinator(MainViewModel vm)
    {
        _vm = vm;
        try
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CamadaAudio", "perfil.db");
            Store = new ProfileStore(path);
        }
        catch (Exception ex)
        {
            Store = null;
            OpenError = ex.Message;
        }
    }

    public void Refresh(ObservableCollection<string> target)
    {
        if (Store is null) return;
        target.Clear();
        foreach (var name in Store.List()) target.Add(name);
    }

    public void Save(string? nameInput)
    {
        if (Store is null) { _vm.SetNotice("Banco de perfis indisponível."); return; }
        var name = ProfileStore.NormalizeName(nameInput);
        if (name is null) { _vm.SetNotice("Digite um nome para o perfil."); return; }
        try
        {
            Store.Save(name, Capture());
            Refresh(_vm.Profiles);
            _vm.SelectedProfile = name;
            _vm.SetNotice($"Perfil \"{name}\" salvo.");
        }
        catch (Exception ex) { _vm.SetNotice($"Não foi possível salvar o perfil: {ex.Message}"); }
    }

    public void Load()
    {
        if (Store is null || _vm.SelectedProfile is null) return;
        if (_vm.IsRunning) { _vm.SetNotice("Pare o motor antes de trocar de perfil."); return; }
        try
        {
            var settings = Store.Load(_vm.SelectedProfile);
            if (settings is null) { _vm.SetNotice("Perfil não encontrado."); return; }
            Apply(settings);
            _vm.SetNotice($"Perfil \"{_vm.SelectedProfile}\" carregado.");
        }
        catch (Exception ex) { _vm.SetNotice($"Não foi possível carregar o perfil: {ex.Message}"); }
    }

    public void Delete()
    {
        if (Store is null || _vm.SelectedProfile is null) return;
        var name = _vm.SelectedProfile;
        var confirm = MessageBox.Show($"Excluir o perfil \"{name}\"?", "Excluir perfil",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            Store.Delete(name);
            Refresh(_vm.Profiles);
            _vm.SelectedProfile = null;
            _vm.SetNotice($"Perfil \"{name}\" excluído.");
        }
        catch (Exception ex) { _vm.SetNotice($"Não foi possível excluir o perfil: {ex.Message}"); }
    }

    private ProfileSettings Capture() => new()
    {
        InputDeviceId = _vm.SelectedInput?.Id,
        MonitorOutputId = _vm.SelectedMonitorOutput?.Id,
        TransmissionOutputId = _vm.SelectedTransmissionOutput?.Id,
        SystemOutputId = _vm.SelectedSystemOutput?.Id,
        A2OutputId = _vm.SelectedA2Output?.Id,
        A3OutputId = _vm.SelectedA3Output?.Id,
        B2OutputId = _vm.SelectedB2Output?.Id,
        SystemCaptureEnabled = _vm.SystemCaptureEnabled,
        SpotifyCaptureEnabled = _vm.SpotifyCaptureEnabled,
        SystemVolume = (float)_vm.SystemVolume,
        SpotifyVolume = (float)_vm.SpotifyVolume,
        InputGainDb = (float)_vm.InputGain,
        MonitorVolume = (float)_vm.MonitorVolume,
        TransmissionVolume = (float)_vm.TransmissionVolume,
        A2Volume = (float)_vm.A2Volume,
        A3Volume = (float)_vm.A3Volume,
        B2Volume = (float)_vm.B2Volume,
        MonitorRouted = _vm.MonitorRouted,
        TransmissionRouted = _vm.TransmissionRouted,
        A2Routed = _vm.A2Routed,
        A3Routed = _vm.A3Routed,
        B2Routed = _vm.B2Routed,
        MonitorMuted = _vm.MonitorMuted,
        TransmissionMuted = _vm.TransmissionMuted,
        A2Muted = _vm.A2Muted,
        A3Muted = _vm.A3Muted,
        B2Muted = _vm.B2Muted,
        GateEnabled = _vm.GateEnabled,
        GateThresholdDb = (float)_vm.GateThresholdDb,
        CompressorEnabled = _vm.CompressorEnabled,
        CompressorThresholdDb = (float)_vm.CompressorThresholdDb,
        CompressorRatio = (float)_vm.CompressorRatio,
        EqEnabled = _vm.EqEnabled,
        EqLowGainDb = (float)_vm.EqLowGainDb,
        EqMidGainDb = (float)_vm.EqMidGainDb,
        EqHighGainDb = (float)_vm.EqHighGainDb,
        PanEnabled = _vm.PanEnabled,
        Pan = (float)_vm.Pan,
    };

    private void Apply(ProfileSettings settings)
    {
        _vm.SelectedInput = _vm.Inputs.FirstOrDefault(x => x.Id == settings.InputDeviceId) ?? _vm.SelectedInput;
        _vm.SelectedMonitorOutput = _vm.Outputs.FirstOrDefault(x => x.Id == settings.MonitorOutputId) ?? _vm.SelectedMonitorOutput;
        _vm.SelectedTransmissionOutput = _vm.Outputs.FirstOrDefault(x => x.Id == settings.TransmissionOutputId) ?? _vm.SelectedTransmissionOutput;
        _vm.SelectedSystemOutput = _vm.Outputs.FirstOrDefault(x => x.Id == settings.SystemOutputId) ?? _vm.SelectedSystemOutput;
        _vm.SelectedA2Output = _vm.Outputs.FirstOrDefault(x => x.Id == settings.A2OutputId) ?? _vm.SelectedA2Output;
        _vm.SelectedA3Output = _vm.Outputs.FirstOrDefault(x => x.Id == settings.A3OutputId) ?? _vm.SelectedA3Output;
        _vm.SelectedB2Output = _vm.Outputs.FirstOrDefault(x => x.Id == settings.B2OutputId) ?? _vm.SelectedB2Output;
        _vm.SystemCaptureEnabled = settings.SystemCaptureEnabled;
        _vm.SpotifyCaptureEnabled = settings.SpotifyCaptureEnabled;
        _vm.InputGain = settings.InputGainDb;
        _vm.MonitorVolume = settings.MonitorVolume;
        _vm.TransmissionVolume = settings.TransmissionVolume;
        _vm.A2Volume = settings.A2Volume;
        _vm.A3Volume = settings.A3Volume;
        _vm.B2Volume = settings.B2Volume;
        _vm.SystemVolume = settings.SystemVolume;
        _vm.SpotifyVolume = settings.SpotifyVolume;
        _vm.MonitorRouted = settings.MonitorRouted;
        _vm.TransmissionRouted = settings.TransmissionRouted;
        _vm.A2Routed = settings.A2Routed;
        _vm.A3Routed = settings.A3Routed;
        _vm.B2Routed = settings.B2Routed;
        _vm.MonitorMuted = settings.MonitorMuted;
        _vm.TransmissionMuted = settings.TransmissionMuted;
        _vm.A2Muted = settings.A2Muted;
        _vm.A3Muted = settings.A3Muted;
        _vm.B2Muted = settings.B2Muted;
        _vm.GateEnabled = settings.GateEnabled;
        _vm.GateThresholdDb = settings.GateThresholdDb;
        _vm.CompressorEnabled = settings.CompressorEnabled;
        _vm.CompressorThresholdDb = settings.CompressorThresholdDb;
        _vm.CompressorRatio = settings.CompressorRatio;
        _vm.EqEnabled = settings.EqEnabled;
        _vm.EqLowGainDb = settings.EqLowGainDb;
        _vm.EqMidGainDb = settings.EqMidGainDb;
        _vm.EqHighGainDb = settings.EqHighGainDb;
        _vm.PanEnabled = settings.PanEnabled;
        _vm.Pan = settings.Pan;
    }

    public void Dispose() => Store?.Dispose();
}
