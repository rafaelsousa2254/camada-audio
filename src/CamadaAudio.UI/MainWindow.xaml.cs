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
        ThemeService.Changed += (_, _) => ApplyTitleBarTheme();
        Loaded += async (_, _) =>
        {
            ThemeService.Initialize();
            ThemeToggle.IsChecked = ThemeService.IsLight;
            ApplyTitleBarTheme();
            await StartEyeAnimationAsync();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            _hotkeys = new HotkeyManager(hwnd);
            _viewModel.AttachHotkeys(_hotkeys);
            // Aplicado aqui (antes do primeiro paint): DWM ignora a troca de cor da caption depois.
            ApplyTitleBarTheme();
        };
    }

    private void ThemeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (ThemeToggle.IsChecked is { } light) ThemeService.Set(light);
    }

    private void ApplyTitleBarTheme()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var light = ThemeService.IsLight;
        var dark = light ? 0 : 1;
        if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));
        // attr20=0 volta ao tema do sistema (escuro) neste Windows: fixamos caption/texto na mão.
        // COLORREF = 0x00BBGGRR.
        var caption = light ? 0x00FFFFFF : 0x00000000;
        DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));
        var text = light ? 0x00000000 : 0x00FFFFFF;
        DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
        // SWP_NOSIZE|NOMOVE|NOZORDER|NOACTIVATE|FRAMECHANGED: obriga o DWM a repintar a caption.
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0037);
    }

    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private async Task StartEyeAnimationAsync()
    {
        try
        {
            await EyeWebView.EnsureCoreWebView2Async();
            EyeWebView.CoreWebView2.NavigateToString(EyeAnimationPage.Build());
        }
        catch (Exception ex)
        {
            // Sem WebView2 (runtime ausente) o widget simplesmente não aparece.
            EyeWidget.Visibility = Visibility.Collapsed;
            System.Diagnostics.Debug.WriteLine($"EyeAnimation indisponível: {ex.Message}");
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _hotkeys?.Dispose();
        _viewModel.Dispose();
        try { EyeWebView.Dispose(); } catch { /* widget pode ter colapsado */ }
    }
}
