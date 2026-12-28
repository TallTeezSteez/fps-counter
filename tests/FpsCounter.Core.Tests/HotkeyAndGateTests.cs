using FpsCounter.Core;

namespace FpsCounter.Core.Tests;

public class HotkeyTests
{
    [Fact]
    public void Parses_ctrl_alt_letter()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+F", out var mods, out var vk));
        Assert.Equal(Hotkey.ModControl | Hotkey.ModAlt, mods);
        Assert.Equal(0x46u, vk);
    }

    [Fact]
    public void Parses_loose_spelling_function_keys_and_digits()
    {
        Assert.True(Hotkey.TryParse(" ctrl + shift + f9 ", out var mods, out var vk));
        Assert.Equal(Hotkey.ModControl | Hotkey.ModShift, mods);
        Assert.Equal(0x78u, vk);
        Assert.True(Hotkey.TryParse("Control+Win+7", out mods, out vk));
        Assert.Equal(Hotkey.ModControl | Hotkey.ModWin, mods);
        Assert.Equal(0x37u, vk);
        Assert.True(Hotkey.TryParse("Alt+F24", out _, out vk));
        Assert.Equal(0x87u, vk);
    }

    [Fact]
    public void Rejects_bad_or_unsafe_hotkeys()
    {
        foreach (var bad in new[] { "", "Banana", "F", "Ctrl+", "Ctrl+Alt", "Ctrl+F+G", "Ctrl+F25", "Ctrl+F0", "Shift+A", "Ctrl+??" })
            Assert.False(Hotkey.TryParse(bad, out _, out _), bad);
    }
}

public class RestartGateTests
{
    [Fact]
    public void First_try_is_allowed_then_blocked_for_five_seconds()
    {
        var g = new RestartGate();
        Assert.True(g.TryEnter(100.0));
        Assert.False(g.TryEnter(100.1));
        Assert.False(g.TryEnter(104.9));
        Assert.True(g.TryEnter(105.0));
        Assert.False(g.TryEnter(106.0));
    }
}
