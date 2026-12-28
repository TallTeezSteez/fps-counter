namespace FpsCounter.Core;

/// <summary>Parses "Ctrl+Alt+F" style hotkeys into the values Windows' RegisterHotKey wants.</summary>
public static class Hotkey
{
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8;

    /// <summary>
    /// Needs exactly one key (A-Z, 0-9, F1-F24) plus at least one of Ctrl/Alt/Win,
    /// so a hotkey can never swallow a plain key or a Shift+letter the game needs.
    /// </summary>
    public static bool TryParse(string? text, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        bool haveKey = false;
        foreach (var raw in text.Split('+'))
        {
            var part = raw.Trim().ToUpperInvariant();
            switch (part)
            {
                case "CTRL": case "CONTROL": modifiers |= ModControl; continue;
                case "ALT": modifiers |= ModAlt; continue;
                case "SHIFT": modifiers |= ModShift; continue;
                case "WIN": case "WINDOWS": modifiers |= ModWin; continue;
            }

            if (haveKey) return false; // two keys
            if (part.Length == 1 && (char.IsAsciiLetterUpper(part[0]) || char.IsAsciiDigit(part[0])))
            {
                virtualKey = part[0];
            }
            else if (part.Length is 2 or 3 && part[0] == 'F' && int.TryParse(part.AsSpan(1), out int n) && n is >= 1 and <= 24)
            {
                virtualKey = (uint)(0x70 + n - 1);
            }
            else return false;
            haveKey = true;
        }

        return haveKey && (modifiers & (ModControl | ModAlt | ModWin)) != 0;
    }
}

/// <summary>Stops a failing PresentMon from being restarted in a tight loop.</summary>
public sealed class RestartGate
{
    public const double MinSecondsBetweenTries = 5.0;
    private double _last = double.NegativeInfinity;

    public bool TryEnter(double nowSec)
    {
        if (nowSec - _last < MinSecondsBetweenTries) return false;
        _last = nowSec;
        return true;
    }

    public void Reset() => _last = double.NegativeInfinity;
}
