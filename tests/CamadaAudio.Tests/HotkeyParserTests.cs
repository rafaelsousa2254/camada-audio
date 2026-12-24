using CamadaAudio.Core;
using Xunit;

namespace CamadaAudio.Tests;

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Shift+F5", Hotkey.ModControl | Hotkey.ModShift, 0x74u)]
    [InlineData("ctrl+alt+a", Hotkey.ModControl | Hotkey.ModAlt, 0x41u)]
    [InlineData("Alt+9", Hotkey.ModAlt, 0x39u)]
    [InlineData("Win+Z", Hotkey.ModWin, 0x5Au)]
    [InlineData("Shift+F12", Hotkey.ModShift, 0x7Bu)]
    [InlineData("Ctrl + Shift + P", Hotkey.ModControl | Hotkey.ModShift, 0x50u)]
    [InlineData("control+f1", Hotkey.ModControl, 0x70u)]
    public void ParsesValidHotkeys(string text, uint expectedModifiers, uint expectedVirtualKey)
    {
        Assert.True(HotkeyParser.TryParse(text, out var hotkey));
        Assert.Equal(expectedModifiers, hotkey.Modifiers);
        Assert.Equal(expectedVirtualKey, hotkey.VirtualKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("F5")]           // sem modificador: não pode roubar tecla simples
    [InlineData("A")]
    [InlineData("Ctrl+")]        // sem tecla
    [InlineData("+F5")]          // sem modificador real
    [InlineData("Foo+Z")]        // modificador desconhecido
    [InlineData("Ctrl+Esc")]     // tecla fora do conjunto suportado
    [InlineData("Ctrl+gato")]
    [InlineData("Ctrl+Shift")]   // só modificadores, sem tecla final
    public void RejectsInvalidHotkeys(string? text)
    {
        Assert.False(HotkeyParser.TryParse(text, out _));
    }

    [Fact]
    public void F24IsHighestSupportedFunctionKey()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+F24", out var f24));
        Assert.Equal(0x87u, f24.VirtualKey);
        Assert.False(HotkeyParser.TryParse("Ctrl+F25", out _));
    }
}
