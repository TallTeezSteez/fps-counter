using System.Text.RegularExpressions;

namespace FpsCounter.Core;

/// <summary>Matches process names against name patterns. Case-insensitive, ".exe" optional, * is a wildcard.</summary>
public sealed class SafeList
{
    private readonly List<Regex> _patterns = new();

    public SafeList(IEnumerable<string> patterns)
    {
        foreach (var raw in patterns ?? Array.Empty<string>())
        {
            var p = Normalize(raw);
            if (p.Length == 0) continue;
            var rx = "^" + Regex.Escape(p).Replace("\\*", ".*") + "$";
            _patterns.Add(new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }
    }

    public bool Matches(string? processName)
    {
        var n = Normalize(processName);
        if (n.Length == 0) return false;
        foreach (var p in _patterns)
            if (p.IsMatch(n)) return true;
        return false;
    }

    public bool AnyRunning(IEnumerable<string> processNames)
    {
        foreach (var n in processNames)
            if (Matches(n)) return true;
        return false;
    }

    public static string Normalize(string? name)
    {
        var n = (name ?? "").Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        return n;
    }
}
