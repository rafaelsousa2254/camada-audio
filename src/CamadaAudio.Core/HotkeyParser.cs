namespace CamadaAudio.Core;

/// <summary>Parsed global hotkey: Win32 MOD_* flags plus virtual-key code.</summary>
public readonly record struct Hotkey(uint Modifiers, uint VirtualKey)
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
}

/// <summary>Parses user hotkey text (e.g. "Ctrl+Shift+F5") into Win32 registration data.
/// Requires at least one modifier so plain keys are never stolen from other apps.</summary>
public static class HotkeyParser
{
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return false;

        uint modifiers = 0;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= Hotkey.ModControl; break;
                case "shift": modifiers |= Hotkey.ModShift; break;
                case "alt": modifiers |= Hotkey.ModAlt; break;
                case "win" or "windows": modifiers |= Hotkey.ModWin; break;
                default: return false;
            }
        }
        if (modifiers == 0) return false;
        if (!TryParseKey(parts[^1], out var virtualKey)) return false;
        hotkey = new Hotkey(modifiers, virtualKey);
        return true;
    }

    private static bool TryParseKey(string token, out uint virtualKey)
    {
        virtualKey = 0;
        if (token.Length == 1)
        {
            var c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                virtualKey = c;
                return true;
            }
            return false;
        }
        if (token.Length is >= 2 && char.ToUpperInvariant(token[0]) == 'F' &&
            int.TryParse(token.AsSpan(1), out var functionKey) && functionKey is >= 1 and <= 24)
        {
            virtualKey = 0x70u + (uint)(functionKey - 1);
            return true;
        }
        return false;
    }
}
