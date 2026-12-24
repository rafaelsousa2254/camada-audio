using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CamadaAudio.UI.Audio;
using CamadaAudio.UI.Models;
using CamadaAudio.Core;
using NAudio.CoreAudioApi;

namespace CamadaAudio.UI.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly BusMixer _mixer;
    private readonly MicrophoneAudioEngine _engine;
    private AudioDevice? _selectedInput;
    private AudioDevice? _selectedMonitorOutput;
    private AudioDevice? _selectedTransmissionOutput;
    private string _status = "Carregando dispositivos WASAPI…";
    private string _statusDetail = "Escolha os barramentos que receberão o microfone.";
    private double _monitorLevel;
    private double _transmissionLevel;
    private double _inputGain;
    private bool _busy;
    private bool _systemCaptureEnabled;
    private AudioDevice? _selectedSystemOutput;
    private string? _toastMessage;
    private string _currentView = "Mesa";
    private string _importCategory = "Geral";
    private readonly DispatcherTimer _playbackTimer;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(ToastLifetimeMs) };
    private const int ToastLifetimeMs = 4000;

    public MainViewModel()
    {
        var libraryRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CamadaAudio", "Biblioteca");
        Library = new SoundLibraryService(libraryRoot);
        _mixer = new BusMixer();
        _mixer.Monitor.Volume = 0.8f;
        _mixer.Monitor.Routed = true;
        _engine = new MicrophoneAudioEngine(_mixer);
        Playback = new SoundPlaybackService(_mixer);
        RefreshCommand = new RelayCommand(async _ => await RefreshAsync(), _ => !Busy && !IsRunning);
        StartCommand = new RelayCommand(_ => Start(), CanStart);
        StopCommand = new RelayCommand(_ => Stop(), _ => IsRunning);
        DismissToastCommand = new RelayCommand(_ => ToastMessage = null);
        NavigateCommand = new RelayCommand(p => CurrentView = p as string ?? "Mesa");
        ImportSoundsCommand = new RelayCommand(_ => ImportSounds());
        PlaySoundCommand = new RelayCommand(p => PlaySound(p as SoundItemViewModel));
        StopSoundCommand = new RelayCommand(p => StopSound(p as SoundItemViewModel));
        StopAllCommand = new RelayCommand(_ => StopAllSounds());
        RemoveSoundCommand = new RelayCommand(async p => await RemoveSoundAsync(p as SoundItemViewModel));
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
        ReloadSounds();
        _engine.BusLevelChanged += (_, args) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (args.Bus == AudioBusId.Monitor) MonitorLevel = args.Level * 100;
            else TransmissionLevel = args.Level * 100;
        });
        _engine.Faulted += (_, message) => Application.Current?.Dispatcher.BeginInvoke(() => HandleFault(message));
        _ = RefreshAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public SoundLibraryService Library { get; }
    public SoundPlaybackService Playback { get; }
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
            OnChanged(nameof(ViewTitle));
            OnChanged(nameof(ViewSubtitle));
            OnChanged(nameof(ViewDescription));
        }
    }
    public bool IsMesaView => CurrentView == "Mesa";
    public bool IsBibliotecaView => CurrentView == "Biblioteca";
    public bool IsEfeitosView => CurrentView == "Efeitos";
    public string ViewTitle => IsBibliotecaView ? "BIBLIOTECA · SOUNDBOARD"
        : IsEfeitosView ? "VOZ E EFEITOS · PIPELINE"
        : "MESA DE SOM · CONSOLE";
    public string ViewSubtitle => IsBibliotecaView ? "Organize, roteie e dispare seus áudios."
        : IsEfeitosView ? "Gate, compressor, EQ e PAN no microfone."
        : "Do microfone até a transmissão, em tempo real.";
    public string ViewDescription => IsBibliotecaView
        ? "Importe arquivos e defina destinos, volume e loop por som."
        : IsEfeitosView
        ? "Processamento em tempo real aplicado só na voz, antes dos barramentos Monitor e Transmissão."
        : "Monitor e Transmissão operam com volume, mute e medidor independentes.";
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
    public double SystemVolume
    {
        get => _engine.SystemGain;
        set { _engine.SystemGain = (float)value; OnChanged(); }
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
    public string Status { get => _status; private set { _status = value; OnChanged(); } }
    public string StatusDetail { get => _statusDetail; private set { _statusDetail = value; OnChanged(); } }
    public double MonitorLevel { get => _monitorLevel; private set { _monitorLevel = value; OnChanged(); } }
    public double TransmissionLevel { get => _transmissionLevel; private set { _transmissionLevel = value; OnChanged(); } }
    public double InputGain { get => _inputGain; set { _inputGain = value; _engine.InputGainDb = (float)value; OnChanged(); } }
    public double MonitorVolume { get => _mixer.Monitor.Volume; set { _mixer.Monitor.Volume = (float)value; OnChanged(); } }
    public double TransmissionVolume { get => _mixer.Transmission.Volume; set { _mixer.Transmission.Volume = (float)value; OnChanged(); } }
    public bool MonitorRouted { get => _mixer.Monitor.Routed; set { _mixer.Monitor.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool TransmissionRouted { get => _mixer.Transmission.Routed; set { _mixer.Transmission.Routed = value; OnChanged(); UpdateCommands(); } }
    public bool MonitorMuted { get => _mixer.Monitor.Muted; set { _mixer.Monitor.Muted = value; OnChanged(); } }
    public bool TransmissionMuted { get => _mixer.Transmission.Muted; set { _mixer.Transmission.Muted = value; OnChanged(); } }
    public bool Busy { get => _busy; private set { _busy = value; OnChanged(); UpdateCommands(); } }
    public bool IsRunning => _engine.IsRunning;
    public bool DeviceSelectionEnabled => !IsRunning;
    public bool MonitorRouteEnabled => !IsRunning || SelectedMonitorOutput is not null;
    public bool TransmissionRouteEnabled => !IsRunning || SelectedTransmissionOutput is not null;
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

    private async Task RefreshAsync()
    {
        if (Busy) return;
        Busy = true;
        try
        {
            var devices = await Task.Run(() => (MicrophoneAudioEngine.Enumerate(DataFlow.Capture), MicrophoneAudioEngine.Enumerate(DataFlow.Render)));
            Inputs = devices.Item1; Outputs = devices.Item2;
            OnChanged(nameof(Inputs)); OnChanged(nameof(Outputs));
            SelectedInput = Inputs.FirstOrDefault(x => x.Id == SelectedInput?.Id) ?? Inputs.FirstOrDefault();
            SelectedMonitorOutput = Outputs.FirstOrDefault(x => x.Id == SelectedMonitorOutput?.Id) ?? Outputs.FirstOrDefault();
            SelectedTransmissionOutput = Outputs.FirstOrDefault(x => x.Id == SelectedTransmissionOutput?.Id)
                ?? Outputs.FirstOrDefault(x => x.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
                ?? Outputs.FirstOrDefault();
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
        (MonitorRouted || TransmissionRouted) &&
        (!MonitorRouted || SelectedMonitorOutput is not null) &&
        (!TransmissionRouted || SelectedTransmissionOutput is not null) &&
        (!SystemCaptureEnabled || SelectedSystemOutput is not null);

    private void Start()
    {
        if (SelectedInput is null) return;
        try
        {
            _engine.InputGainDb = (float)InputGain;
            var systemId = SystemCaptureEnabled ? SelectedSystemOutput?.Id : null;
            _engine.Start(SelectedInput.Id, SelectedMonitorOutput?.Id, SelectedTransmissionOutput?.Id, systemId);
            MonitorLevel = TransmissionLevel = 0;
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
        _engine.Stop(); MonitorLevel = TransmissionLevel = 0;
        Status = "Motor parado";
        StatusDetail = "Nenhum áudio está sendo capturado ou roteado.";
        ToastMessage = "Motor de áudio parado.";
        UpdateCommands();
    }

    private void HandleFault(string message)
    {
        _engine.Stop(); MonitorLevel = TransmissionLevel = 0;
        Status = "Áudio interrompido"; StatusDetail = message;
        ToastMessage = $"Alerta de áudio: {message}";
        UpdateCommands();
    }

    private void ReloadSounds()
    {
        foreach (var item in Sounds) item.Dispose();
        Sounds.Clear();
        foreach (var entry in Library.Snapshot()) Sounds.Add(new SoundItemViewModel(this, entry));
        Categories.Clear();
        foreach (var category in Library.CategorySnapshot()) Categories.Add(category);
    }

    private async void ImportSounds()
    {
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Multiselect = true,
                Filter = "Arquivos de áudio|*.wav;*.mp3;*.ogg;*.flac|WAV (*.wav)|*.wav|MP3 (*.mp3)|*.mp3|OGG (*.ogg)|*.ogg|FLAC (*.flac)|*.flac"
            };
            if (dialog.ShowDialog() != true || Busy) return;
            var files = dialog.FileNames;
            var category = SoundLibraryService.SanitizeCategory(string.IsNullOrWhiteSpace(ImportCategory) ? "Geral" : ImportCategory);
            if (category.Length == 0) category = "Geral";
            Busy = true;
            try
            {
                var count = await Task.Run(() => Library.Import(files, category).Count);
                Application.Current?.Dispatcher.Invoke(ReloadSounds);
                SetNotice(count == 1 ? "1 áudio importado na biblioteca." : $"{count} áudios importados na biblioteca.");
            }
            finally { Busy = false; }
        }
        catch (Exception ex) { SetNotice($"Falha ao importar: {ex.Message}"); }
    }

    private void PlaySound(SoundItemViewModel? item)
    {
        if (item is null) return;
        try
        {
            Playback.PruneFinished();
            Playback.Play(item.Entry, MonitorOutputId, TransmissionOutputId);
            item.NotifyPlaying();
        }
        catch (Exception ex) { SetNotice(ex.Message); }
    }

    private void StopSound(SoundItemViewModel? item)
    {
        if (item is null) return;
        try
        {
            Playback.StopSound(item.Id);
            item.NotifyPlaying();
        }
        catch (Exception ex) { SetNotice($"Não foi possível parar: {ex.Message}"); }
    }

    private void StopAllSounds()
    {
        try
        {
            Playback.StopAll();
            foreach (var item in Sounds) item.NotifyPlaying();
            SetNotice("Todos os áudios foram parados.");
        }
        catch (Exception ex) { SetNotice($"Não foi possível parar os áudios: {ex.Message}"); }
    }

    private async Task RemoveSoundAsync(SoundItemViewModel? item)
    {
        if (item is null) return;
        var name = item.Name;
        var confirm = MessageBox.Show($"Remover \"{name}\" da biblioteca? O arquivo de áudio será excluído.",
            "Remover áudio", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        Busy = true;
        try
        {
            Playback.StopSound(item.Id);
            await Task.Run(() =>
            {
                Library.Remove(item.Id);
                item.Dispose();
            });
            Application.Current?.Dispatcher.Invoke(() => Sounds.Remove(item));
            SetNotice($"\"{name}\" removido da biblioteca.");
        }
        catch (Exception ex) { SetNotice($"Não foi possível remover: {ex.Message}"); }
        finally { Busy = false; }
    }

    private void UpdateCommands()
    {
        (RefreshCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StartCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StopCommand as RelayCommand)?.RaiseCanExecuteChanged();
        OnChanged(nameof(IsRunning)); OnChanged(nameof(DeviceSelectionEnabled));
        OnChanged(nameof(MonitorRouteEnabled)); OnChanged(nameof(TransmissionRouteEnabled)); OnChanged(nameof(RunLabel));
    }
    public void SetNotice(string message) { Status = "Aviso"; StatusDetail = message; ToastMessage = message; }

    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    public void Dispose()
    {
        _playbackTimer.Stop();
        foreach (var item in Sounds) item.Dispose();
        Playback.Dispose();
        _engine.Dispose();
    }
}

public sealed class RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

