using System.Runtime.InteropServices;
using System.Windows.Interop;
using CamadaAudio.Core;

namespace CamadaAudio.UI.Hotkeys;

/// <summary>Registers global hotkeys against the main window handle (RegisterHotKey).</summary>
public sealed class HotkeyManager : IDisposable
{
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly IntPtr _hwnd;
    private readonly HwndSource? _source;
    private readonly Dictionary<int, (Hotkey Key, Action Action)> _registered = [];
    private int _nextId = 1;
    private bool _disposed;

    public HotkeyManager(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    public int RegisteredCount => _registered.Count;

    public void UnregisterAll()
    {
        foreach (var id in _registered.Keys.ToArray())
        {
            UnregisterHotKey(_hwnd, id);
            _registered.Remove(id);
        }
    }

    public bool TryRegister(Hotkey key, Action action)
    {
        if (_disposed) return false;
        if (_registered.Values.Any(value => value.Key == key)) return false;
        var id = _nextId++;
        if (!RegisterHotKey(_hwnd, id, key.Modifiers, key.VirtualKey)) return false;
        _registered[id] = (key, action);
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _registered.TryGetValue(wParam.ToInt32(), out var entry))
        {
            handled = true;
            entry.Action();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        _source?.RemoveHook(WndProc);
    }
}
