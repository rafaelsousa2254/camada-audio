using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CamadaAudio.AudioEngine;
using CamadaAudio.UI.Hotkeys;
using CamadaAudio.Core;

namespace CamadaAudio.UI.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly BusMixer _mixer;
    private readonly MicrophoneAudioEngine _engine;
    private readonly SoundboardCoordinator _soundboard;
    private readonly ProfilesCoordinator _profiles;
    private AudioDevice? _selectedInput;
    private AudioDevice? _selectedMonitorOutput;
    private AudioDevice? _selectedTransmissionOutput;
    private AudioDevice? _selectedA2Output;
    private AudioDevice? _selectedA3Output;
    private AudioDevice? _selectedB2Output;
    private string _status = "Carregando dispositivos WASAPI…";
    private string _statusDetail = "Escolha os barramentos que receberão o microfone.";
    private double _monitorLevel;
    private double _transmissionLevel;
    private double _a2Level;
    private double _a3Level;
    private double _b2Level;
    private double _inputLevel;
    private double _inputGain;
    private bool _busy;
    private bool _systemCaptureEnabled;
    private bool _spotifyCaptureEnabled;
    private AudioDevice? _selectedSystemOutput;
    private string? _toastMessage;
    private string _currentView = "Mesa";
    private string _importCategory = "Geral";
    private string? _profileNameInput;
    private string? _selectedProfile;
    private HotkeyManager? _hotkeys;
    private readonly DispatcherTimer _playbackTimer;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(ToastLifetimeMs) };
    private const int ToastLifetimeMs = 4000;

    public MainViewModel()
    {
        _mixer = new BusMixer();
        _mixer.A1.Volume = 0.8f;
        _mixer.A1.Routed = true;
        _engine = new MicrophoneAudioEngine(_mixer);
        _soundboard = new SoundboardCoordinator(this, _mixer);
        _profiles = new ProfilesCoordinator(this);
        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(), _ => !Busy && !IsRunning);
        StartCommand = new RelayCommand(_ => Start(), CanStart);
        StopCommand = new RelayCommand(_ => Stop(), _ => IsRunning);
        DismissToastCommand = new RelayCommand(_ => ToastMessage = null);
        NavigateCommand = new RelayCommand(p => CurrentView = p as string ?? "Mesa");
        ImportSoundsCommand = new RelayCommand(_ => ImportSounds());
        PlaySoundCommand = new RelayCommand(p => _soundboard.Play(p as SoundItemViewModel));
        StopSoundCommand = new RelayCommand(p => _soundboard.Stop(p as SoundItemViewModel));
        StopAllCommand = new RelayCommand(_ => _soundboard.StopAll());
        RemoveSoundCommand = new RelayCommand(async p => await _soundboard.RemoveAsync(p as SoundItemViewModel));
        SaveProfileCommand = new RelayCommand(_ => _profiles.Save(ProfileNameInput), _ => _profiles.Available && !string.IsNullOrWhiteSpace(ProfileNameInput));
        LoadProfileCommand = new RelayCommand(_ => _profiles.Load(), _ => _profiles.Available && !Busy && !IsRunning && SelectedProfile is not null);
        DeleteProfileCommand = new RelayCommand(_ => _profiles.Delete(), _ => _profiles.Available && !Busy && !IsRunning && SelectedProfile is not null);
        if (!_profiles.Available)
        {
            Status = "Perfis indisponíveis";
            StatusDetail = $"Banco de perfis não pôde ser aberto: {_profiles.OpenError}";
        }
        else
        {
            _profiles.Refresh(Profiles);
        }
        _playbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _playbackTimer.Tick += (_, _) =>
        {
            var error = Playback.ConsumeError();
            if (error is not null) SetNotice($"Falha na reprodução: {error}");
            Playback.PruneFinished();
            foreach (var item in Sounds) item.NotifyPlaying();
        };
        _playbackTimer.Start();
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastMessage = null; };
        _soundboard.Reload();
        _engine.BusLevelChanged += (_, args) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (args.Bus == AudioBusId.A1) MonitorLevel = args.Level * 100;
            else if (args.Bus == AudioBusId.B1) TransmissionLevel = args.Level * 100;
            else if (args.Bus == AudioBusId.A2) A2Level = args.Level * 100;
            else if (args.Bus == AudioBusId.A3) A3Level = args.Level * 100;
            else if (args.Bus == AudioBusId.B2) B2Level = args.Level * 100;
        });
        _engine.InputLevelChanged += (_, level) =>
            Application.Current?.Dispatcher.BeginInvoke(() => InputLevel = level * 100);
        _engine.Faulted += (_, message) => Application.Current?.Dispatcher.BeginInvoke(() => HandleFault(message));
        _engine.RecoveryStarted += (_, reason) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            Status = "Recuperando dispositivo";
            StatusDetail = $"Aguardando o dispositivo de áudio voltar. {reason}";
            ToastMessage = StatusDetail;
            UpdateCommands();
        });
        _engine.RecoverySucceeded += (_, message) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            Status = "Dispositivo recuperado";
            StatusDetail = "O motor foi reiniciado automaticamente.";
            ToastMessage = message;
            UpdateCommands();
        });
        _engine.RecoveryFailed += (_, message) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            Status = "Recuperação falhou";
            StatusDetail = message;
            ToastMessage = message;
            UpdateCommands();
        });
        _ = RefreshAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public SoundLibraryService Library => _soundboard.Library;
    public SoundPlaybackService Playback => _soundboard.Playback;
    public ObservableCollection<SoundItemViewModel> Sounds { get; } = [];
    public ObservableCollection<string> Categories { get; } = [];
    public string CurrentView
    {
        get => _currentView;
        private set
        {
            if (_currentView == value) return;
            _currentView = value;
            OnChanged();
            OnChanged(nameof(IsMesaView));
            OnChanged(nameof(IsBibliotecaView));
            OnChanged(nameof(IsEfeitosView));
            OnChanged(nameof(IsPerfisView));
            OnChanged(nameof(ViewTitle));
            OnChanged(nameof(ViewSubtitle));
            OnChanged(nameof(ViewDescription));
        }
    }
    public bool IsMesaView => CurrentView == "Mesa";
    public bool IsBibliotecaView => CurrentView == "Biblioteca";
    public bool IsEfeitosView => CurrentView == "Efeitos";
    public bool IsPerfisView => CurrentView == "Perfis";
    public string ViewTitle => IsBibliotecaView ? "BIBLIOTECA · SOUNDBOARD"
        : IsEfeitosView ? "VOZ E EFEITOS · PIPELINE"
        : IsPerfisView ? "PERFIS · CONFIGURAÇÃO"
        : "MESA DE SOM · CONSOLE";
    public string ViewSubtitle => IsBibliotecaView ? "Organize, roteie e dispare seus áudios."
        : IsEfeitosView ? "Gate, compressor, EQ e PAN no microfone."
        : IsPerfisView ? "Salve e restaure a configuração da mesa."
        : "Do microfone até a transmissão, em tempo real.";
    public string ViewDescription => IsBibliotecaView
        ? "Importe arquivos e defina destinos, volume e loop por som."
        : IsEfeitosView
        ? "Processamento em tempo real aplicado só na voz, antes dos barramentos A1–A3 e B1–B2."
        : IsPerfisView
        ? "Perfis guardam dispositivos, volumes, roteamento e efeitos no SQLite."
        : "A1–A3 (físicos) e B1–B2 (virtuais) operam com volume, mute e medidor independentes.";
    public string ImportCategory { get => _importCategory; set { _importCategory = value; OnChanged(); } }
    public string? MonitorOutputId => SelectedMonitorOutput?.Id;
    public string? TransmissionOutputId => SelectedTransmissionOutput?.Id;
    public bool SystemCaptureEnabled
    {
        get => _systemCaptureEnabled;
        set { _systemCaptureEnabled = value; OnChanged(); UpdateCommands(); }
    }
    public AudioDevice? SelectedSystemOutput
    {
        get => _selectedSystemOutput;
        set { _selectedSystemOutput = value; OnChanged(); UpdateCommands(); }
    }
    public bool SpotifyCaptureEnabled
    {
        get => _spotifyCaptureEnabled;
        set { _spotifyCaptureEnabled = value; OnChanged(); UpdateCommands(); }
    }
    public double SystemVolume
    {
        get => _engine.SystemGain;
        set { _engine.SystemGain = (float)value; OnChanged(); }
    }
    public double SpotifyVolume
    {
        get => _engine.SpotifyGain;
        set { _engine.SpotifyGain = (float)value; OnChanged(); }
    }
    public bool GateEnabled { get => _engine.Pipeline.GateEnabled; set { _engine.Pipeline.GateEnabled = value; OnChanged(); } }
    public double GateThresholdDb { get => _engine.Pipeline.Gate.ThresholdDb; set { _engine.Pipeline.Gate.ThresholdDb = (float)value; OnChanged(); } }
    public bool CompressorEnabled { get => _engine.Pipeline.CompressorEnabled; set { _engine.Pipeline.CompressorEnabled = value; OnChanged(); } }
    public double CompressorThresholdDb { get => _engine.Pipeline.Compressor.ThresholdDb; set { _engine.Pipeline.Compressor.ThresholdDb = (float)value; OnChanged(); } }
    public double CompressorRatio { get => _engine.Pipeline.Compressor.Ratio; set { _engine.Pipeline.Compressor.Ratio = (float)value; OnChanged(); } }
    public bool EqEnabled { get => _engine.Pipeline.EqEnabled; set { _engine.Pipeline.EqEnabled = value; OnChanged(); } }
    public double EqLowGainDb { get => _engine.Pipeline.Eq.LowGainDb; set { _engine.Pipeline.Eq.LowGainDb = (float)value; OnChanged(); } }
    public double EqMidGainDb { get => _engine.Pipeline.Eq.MidGainDb; set { _engine.Pipeline.Eq.MidGainDb = (float)value; OnChanged(); } }
    public double EqHighGainDb { get => _engine.Pipeline.Eq.HighGainDb; set { _engine.Pipeline.Eq.HighGainDb = (float)value; OnChanged(); } }
    public bool PanEnabled { get => _engine.Pipeline.PanEnabled; set { _engine.Pipeline.PanEnabled = value; OnChanged(); } }
    public double Pan { get => _engine.Pipeline.Pan; set { _engine.Pipeline.Pan = (float)value; OnChanged(); } }
    public string? ToastMessage
    {
        get => _toastMessage;
        set
        {
            _toastMessage = value;
            OnChanged();
            OnChanged(nameof(HasToast));
            if (string.IsNullOrEmpty(value)) _toastTimer.Stop();
            else { _toastTimer.Stop(); _toastTimer.Start(); }
        }
    }
    public bool HasToast => !string.IsNullOrEmpty(ToastMessage);
    public ICommand DismissToastCommand { get; }
    public IReadOnlyList<AudioDevice> Inputs { get; private set; } = Array.Empty<AudioDevice>();
    public IReadOnlyList<AudioDevice> Outputs { get; private set; } = Array.Empty<AudioDevice>();
    public AudioDevice? SelectedInput { get => _selectedInput; set { _selectedInput = value; OnChanged(); UpdateCommands(); } }
    public AudioDevice? SelectedMonitorOutput { get => _selectedMonitorOutput; set { _selectedMonitorOutput = value; OnChanged(); OnChanged(nameof(MonitorOutputId)); OnChanged(nameof(MonitorRouteEnabled)); UpdateCommands(); } }
    public AudioDevice? SelectedTransmissionOutput { get => _selectedTransmissionOutput; set { _selectedTransmissionOutput = value; OnChanged(); OnChanged(nameof(TransmissionOutputId)); OnChanged(nameof(TransmissionRouteEnabled)); UpdateCommands(); } }
    public AudioDevice? SelectedA2Output { get => _selectedA2Output; set { _selectedA2Output = value; OnChanged(); OnChanged(nameof(A2RouteEnabled)); UpdateCommands(); } }
    public AudioDevice? SelectedA3Output { get => _selectedA3Output; set { _selectedA3Output = value; OnChanged(); OnChanged(nameof(A3RouteEnabled)); UpdateCommands(); } }
    public AudioDevice? SelectedB2Output { get => _selectedB2Output; set { _selectedB2Output = value; OnChanged(); OnChanged(nameof(B2RouteEnabled)); UpdateCommands(); } }
    public string Status { get => _status; private set { _status = value; OnChanged(); } }
    public string StatusDetail { get => _statusDetail; private set { _statusDetail = value; OnChanged(); } }
    public double MonitorLevel { get => _monitorLevel; private set { _monitorLevel = value; OnChanged(); } }
    public double TransmissionLevel { get => _transmissionLevel; private set { _transmissionLevel = value; OnChanged(); } }
    public double A2Level { get => _a2Level; private set { _a2Level = value; OnChanged(); } }
    public double A3Level { get => _a3Level; private set { _a3Level = value; OnChanged(); } }
    public double B2Level { get => _b2Level; private set { _b2Level = value; OnChanged(); } }
    public double InputLevel { get => _inputLevel; private set { _inputLevel = value; OnChanged(); } }
    public double InputGain { get => _inputGain; set { _inputGain = value; _engine.InputGainDb = (float)value; OnChanged(); } }
    public double MonitorVolume { get => _mixer.A1.Volume; set { _mixer.A1.Volume = (float)value; OnChanged(); } }
    public double TransmissionVolume { get => _mixer.B1.Volume; set { _mixer.B1.Volume = (float)value; OnChanged(); } }
    public bool MonitorRouted { get => _mixer.A1.Routed; set { _mixer.A1.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool TransmissionRouted { get => _mixer.B1.Routed; set { _mixer.B1.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool MonitorMuted { get => _mixer.A1.Muted; set { _mixer.A1.Muted = value; OnChanged(); } }
    public bool TransmissionMuted { get => _mixer.B1.Muted; set { _mixer.B1.Muted = value; OnChanged(); } }
    public double A2Volume { get => _mixer.A2.Volume; set { _mixer.A2.Volume = (float)value; OnChanged(); } }
    public double A3Volume { get => _mixer.A3.Volume; set { _mixer.A3.Volume = (float)value; OnChanged(); } }
    public double B2Volume { get => _mixer.B2.Volume; set { _mixer.B2.Volume = (float)value; OnChanged(); } }
    public bool A2Routed { get => _mixer.A2.Routed; set { _mixer.A2.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool A3Routed { get => _mixer.A3.Routed; set { _mixer.A3.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool B2Routed { get => _mixer.B2.Routed; set { _mixer.B2.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool A2Muted { get => _mixer.A2.Muted; set { _mixer.A2.Muted = value; OnChanged(); } }
    public bool A3Muted { get => _mixer.A3.Muted; set { _mixer.A3.Muted = value; OnChanged(); } }
    public bool B2Muted { get => _mixer.B2.Muted; set { _mixer.B2.Muted = value; OnChanged(); } }

    // Chips "ENVIAR PARA" do strip do microfone: quais barramentos recebem a captura.
    public bool MicRouteA1 { get => _engine.MicRoute.Has(AudioBusId.A1); set { _engine.MicRoute.Set(AudioBusId.A1, value); OnChanged(); UpdateCommands(); } }
    public bool MicRouteA2 { get => _engine.MicRoute.Has(AudioBusId.A2); set { _engine.MicRoute.Set(AudioBusId.A2, value); OnChanged(); UpdateCommands(); } }
    public bool MicRouteA3 { get => _engine.MicRoute.Has(AudioBusId.A3); set { _engine.MicRoute.Set(AudioBusId.A3, value); OnChanged(); UpdateCommands(); } }
    public bool MicRouteB1 { get => _engine.MicRoute.Has(AudioBusId.B1); set { _engine.MicRoute.Set(AudioBusId.B1, value); OnChanged(); UpdateCommands(); } }
    public bool MicRouteB2 { get => _engine.MicRoute.Has(AudioBusId.B2); set { _engine.MicRoute.Set(AudioBusId.B2, value); OnChanged(); UpdateCommands(); } }
    public bool Busy { get => _busy; internal set { _busy = value; OnChanged(); UpdateCommands(); } }
    public bool IsRunning => _engine.IsRunning;
    public bool DeviceSelectionEnabled => !IsRunning;
    public bool MonitorRouteEnabled => !IsRunning || SelectedMonitorOutput is not null;
    public bool TransmissionRouteEnabled => !IsRunning || SelectedTransmissionOutput is not null;
    public bool A2RouteEnabled => !IsRunning || SelectedA2Output is not null;
    public bool A3RouteEnabled => !IsRunning || SelectedA3Output is not null;
    public bool B2RouteEnabled => !IsRunning || SelectedB2Output is not null;
    public string RunLabel => IsRunning ? "MOTOR ATIVO" : "PARADO";
    public ICommand RefreshCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand ImportSoundsCommand { get; }
    public ICommand PlaySoundCommand { get; }
    public ICommand StopSoundCommand { get; }
    public ICommand StopAllCommand { get; }
    public ICommand RemoveSoundCommand { get; }
    public ICommand SaveProfileCommand { get; }
    public ICommand LoadProfileCommand { get; }
    public ICommand DeleteProfileCommand { get; }
    public ObservableCollection<string> Profiles { get; } = [];
    public string? SelectedProfile
    {
        get => _selectedProfile;
        set { _selectedProfile = value; OnChanged(); if (value is not null) ProfileNameInput = value; UpdateCommands(); }
    }
    public string? ProfileNameInput
    {
        get => _profileNameInput;
        set { _profileNameInput = value; OnChanged(); UpdateCommands(); }
    }

    private async Task RefreshAsync()
    {
        if (Busy) return;
        Busy = true;
        try
        {
            var devices = await Task.Run(() => (MicrophoneAudioEngine.Enumerate(DeviceFlow.Capture), MicrophoneAudioEngine.Enumerate(DeviceFlow.Render)));
            Inputs = devices.Item1; Outputs = devices.Item2;
            OnChanged(nameof(Inputs)); OnChanged(nameof(Outputs));
            SelectedInput = Inputs.FirstOrDefault(x => x.Id == SelectedInput?.Id) ?? Inputs.FirstOrDefault();
            SelectedMonitorOutput = Outputs.FirstOrDefault(x => x.Id == SelectedMonitorOutput?.Id) ?? Outputs.FirstOrDefault();
            SelectedTransmissionOutput = Outputs.FirstOrDefault(x => x.Id == SelectedTransmissionOutput?.Id)
                ?? Outputs.FirstOrDefault(x => x.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
                ?? Outputs.FirstOrDefault();
            SelectedA2Output = Outputs.FirstOrDefault(x => x.Id == SelectedA2Output?.Id);
            SelectedA3Output = Outputs.FirstOrDefault(x => x.Id == SelectedA3Output?.Id);
            SelectedB2Output = Outputs.FirstOrDefault(x => x.Id == SelectedB2Output?.Id);
            SelectedSystemOutput = Outputs.FirstOrDefault(x => x.Id == SelectedSystemOutput?.Id)
                ?? SelectedMonitorOutput ?? Outputs.FirstOrDefault();
            Status = Inputs.Count == 0 || Outputs.Count == 0 ? "Dispositivo não encontrado" : "Dispositivos prontos";
            StatusDetail = $"{Inputs.Count} entrada(s) e {Outputs.Count} saída(s) WASAPI ativa(s).";
            ToastMessage = StatusDetail;
        }
        catch (Exception ex) { Status = "Falha ao enumerar dispositivos"; StatusDetail = ex.Message; ToastMessage = StatusDetail; }
        finally { Busy = false; }
    }

    private bool CanStart(object? _) => !Busy && !IsRunning && SelectedInput is not null &&
        (MonitorRouted || TransmissionRouted || A2Routed || A3Routed || B2Routed) &&
        (!MonitorRouted || SelectedMonitorOutput is not null) &&
        (!TransmissionRouted || SelectedTransmissionOutput is not null) &&
        (!A2Routed || SelectedA2Output is not null) &&
        (!A3Routed || SelectedA3Output is not null) &&
        (!B2Routed || SelectedB2Output is not null) &&
        (MicRouteA1 || MicRouteA2 || MicRouteA3 || MicRouteB1 || MicRouteB2) &&
        (!SystemCaptureEnabled || SelectedSystemOutput is not null);

    private void Start()
    {
        if (SelectedInput is null) return;
        try
        {
            _engine.InputGainDb = (float)InputGain;
            var systemId = SystemCaptureEnabled ? SelectedSystemOutput?.Id : null;
            var spotifyId = SpotifyCaptureEnabled ? (SelectedSystemOutput?.Id ?? Outputs.FirstOrDefault()?.Id) : null;
            var outputs = new Dictionary<AudioBusId, string>();
            if (!string.IsNullOrWhiteSpace(MonitorOutputId)) outputs[AudioBusId.A1] = MonitorOutputId!;
            if (!string.IsNullOrWhiteSpace(TransmissionOutputId)) outputs[AudioBusId.B1] = TransmissionOutputId!;
            if (SelectedA2Output is not null) outputs[AudioBusId.A2] = SelectedA2Output.Id;
            if (SelectedA3Output is not null) outputs[AudioBusId.A3] = SelectedA3Output.Id;
            if (SelectedB2Output is not null) outputs[AudioBusId.B2] = SelectedB2Output.Id;
            _engine.Start(SelectedInput.Id, outputs, systemId, spotifyId);
            MonitorLevel = TransmissionLevel = A2Level = A3Level = B2Level = InputLevel = 0;
            Status = "Roteamento ativo";
            StatusDetail = systemId is null
                ? $"Microfone: {SelectedInput.Name}. Cada barramento possui saída e controles independentes."
                : $"Microfone: {SelectedInput.Name}. Áudio do sistema (loopback) incluído no mix.";
            ToastMessage = "Motor de áudio iniciado com sucesso!";
            UpdateCommands();
        }
        catch (Exception ex) { Status = "Não foi possível iniciar o motor"; StatusDetail = ex.Message; ToastMessage = StatusDetail; }
    }

    private void Stop()
    {
        _engine.Stop(); MonitorLevel = TransmissionLevel = A2Level = A3Level = B2Level = InputLevel = 0;
        Status = "Motor parado";
        StatusDetail = "Nenhum áudio está sendo capturado ou roteado.";
        ToastMessage = "Motor de áudio parado.";
        UpdateCommands();
    }

    private void HandleFault(string message)
    {
        _engine.Stop(); MonitorLevel = TransmissionLevel = A2Level = A3Level = B2Level = InputLevel = 0;
        Status = "Áudio interrompido"; StatusDetail = message;
        ToastMessage = $"Alerta de áudio: {message}";
        UpdateCommands();
    }

    private void ImportSounds()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true,
            Filter = "Arquivos de áudio|*.wav;*.mp3;*.ogg;*.flac|WAV (*.wav)|*.wav|MP3 (*.mp3)|*.mp3|OGG (*.ogg)|*.ogg|FLAC (*.flac)|*.flac"
        };
        if (dialog.ShowDialog() != true || Busy) return;
        _soundboard.Import(dialog.FileNames, ImportCategory);
    }

    private void UpdateCommands()
    {
        (RefreshCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StartCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StopCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (SaveProfileCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (LoadProfileCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (DeleteProfileCommand as RelayCommand)?.RaiseCanExecuteChanged();
        OnChanged(nameof(IsRunning)); OnChanged(nameof(DeviceSelectionEnabled));
        OnChanged(nameof(MonitorRouteEnabled)); OnChanged(nameof(TransmissionRouteEnabled));
        OnChanged(nameof(A2RouteEnabled)); OnChanged(nameof(A3RouteEnabled)); OnChanged(nameof(B2RouteEnabled));
        OnChanged(nameof(RunLabel));
    }
    public void SetNotice(string message) { Status = "Aviso"; StatusDetail = message; ToastMessage = message; }

    public void AttachHotkeys(HotkeyManager manager)
    {
        _hotkeys = manager;
        RefreshHotkeys();
    }

    public void RefreshHotkeys()
    {
        if (_hotkeys is null) return;
        _hotkeys.UnregisterAll();
        var failed = 0;
        foreach (var item in Sounds)
        {
            if (!HotkeyParser.TryParse(item.Hotkey, out var key)) continue;
            var captured = item;
            if (!_hotkeys.TryRegister(key, () =>
                    Application.Current?.Dispatcher.BeginInvoke(() => _soundboard.Play(captured))))
                failed++;
        }
        if (failed > 0) SetNotice($"{failed} atalho(s) não puderam ser registrados (em uso por outro aplicativo).");
    }

    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    public void Dispose()
    {
        _playbackTimer.Stop();
        foreach (var item in Sounds) item.Dispose();
        _soundboard.Dispose();
        _engine.Dispose();
        _profiles.Dispose();
    }
}

