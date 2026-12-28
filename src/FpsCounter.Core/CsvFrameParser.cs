using System.Globalization;

namespace FpsCounter.Core;

/// <summary>
/// Reads PresentMon console CSV rows. Columns are found by name from the header line,
/// never by position, so a PresentMon update that adds, moves, or renames columns
/// degrades to "no data" instead of wrong numbers.
/// </summary>
public sealed class CsvFrameParser
{
    // First match wins. Newer PresentMon names first, older names after.
    private static readonly string[] FrameTimeNames = { "FrameTime", "MsBetweenPresents" };
    private static readonly string[] LatencyNames = { "DisplayLatency", "MsUntilDisplayed" };

    private readonly int _frameTimeCol = -1;
    private readonly int _latencyCol = -1;

    public bool HasFrameTime => _frameTimeCol >= 0;
    public bool HasLatency => _latencyCol >= 0;

    public CsvFrameParser(string headerLine)
    {
        var cols = (headerLine ?? "").Split(',');
        _frameTimeCol = Find(cols, FrameTimeNames);
        _latencyCol = Find(cols, LatencyNames);
    }

    public bool TryParse(string line, out double frameTimeMs, out double? latencyMs)
    {
        frameTimeMs = 0;
        latencyMs = null;
        if (!HasFrameTime || string.IsNullOrEmpty(line)) return false;

        var f = line.Split(',');
        if (f.Length <= _frameTimeCol) return false;
        if (!TryNumber(f[_frameTimeCol], out frameTimeMs) || !(frameTimeMs > 0)) return false;

        if (HasLatency && f.Length > _latencyCol && TryNumber(f[_latencyCol], out var lat) && lat >= 0)
            latencyMs = lat;
        return true;
    }

    private static bool TryNumber(string s, out double v) =>
        double.TryParse(s.AsSpan().Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
        && !double.IsNaN(v) && !double.IsInfinity(v);

    private static int Find(string[] cols, string[] names)
    {
        foreach (var name in names)
            for (int i = 0; i < cols.Length; i++)
                if (string.Equals(cols[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}

/// <summary>
/// Turns PresentMon's stdout lines into live stats. The first line is the header.
/// Time is built by adding up frame times, so nothing depends on which clock or unit
/// PresentMon uses for its own time column. Thread-safe.
/// </summary>
public sealed class FrameFeed
{
    public const double StaleAfterSec = 1.0;

    private readonly object _lock = new();
    private readonly FrameStats _stats = new();
    private CsvFrameParser? _parser;
    private double _clockSec;

    /// <summary>Set while no usable header has arrived; holds the last thing PresentMon printed instead (for example "access denied").</summary>
    public string? Error { get; private set; }

    public void OnLine(string? line)
    {
        if (line is null) return;
        lock (_lock)
        {
            if (_parser is null)
            {
                if (line.Trim().Length == 0) return; // blank lines before the header
                // Only a line that really is the header gets locked in. A banner or warning printed
                // first is remembered as the error (shown if no header ever comes) and skipped.
                var candidate = new CsvFrameParser(line);
                if (candidate.HasFrameTime) { _parser = candidate; Error = null; }
                else Error = line.Trim();
                return;
            }
            if (_parser.TryParse(line, out var ft, out var lat))
            {
                _clockSec += ft / 1000.0;
                _stats.Add(new FrameSample(_clockSec, ft, lat));
            }
        }
    }

    /// <param name="secondsSinceLastFrame">Wall-clock time since the last line arrived.</param>
    public StatsSnapshot Snapshot(double secondsSinceLastFrame)
    {
        if (secondsSinceLastFrame > StaleAfterSec) return default;
        lock (_lock) return _stats.Get(_clockSec);
    }

    public void Reset()
    {
        lock (_lock)
        {
            _stats.Clear();
            _parser = null;
            _clockSec = 0;
            Error = null;
        }
    }
}
