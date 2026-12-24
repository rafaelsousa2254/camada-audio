using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using CamadaAudio.UI.Hotkeys;
using CamadaAudio.UI.ViewModels;

namespace CamadaAudio.UI;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;

    private readonly MainViewModel _viewModel = new();
    private HotkeyManager? _hotkeys;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => ApplyDarkTitleBar();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            _hotkeys = new HotkeyManager(hwnd);
            _viewModel.AttachHotkeys(_hotkeys);
        };
    }

    private void ApplyDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var on = 1;
        if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref on, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref on, sizeof(int));
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _hotkeys?.Dispose();
        _viewModel.Dispose();
    }
}
