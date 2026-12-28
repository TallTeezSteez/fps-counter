using System.Globalization;

namespace FpsCounter.Core;

/// <summary>PC stats that come from the hardware, not from any game. Null prints as "--".</summary>
public readonly record struct HardwareSnapshot(int? GpuTempC, int? GpuLoadPct, int? CpuLoadPct, double? VramUsedGb, double? RamUsedGb);

public enum Level { Normal, Warn, Bad }

public readonly record struct Line(string Text, Level Level);

public static class Display
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <param name="compact">Slim layout: the same numbers packed onto as few lines as possible.</param>
    public static IReadOnlyList<Line> Build(Mode mode, bool advanced, bool showFps, StatsSnapshot s, HardwareSnapshot h, bool compact = false)
    {
        var lines = new List<Line>(9);
        if (mode == Mode.Idle) return lines;
        if (compact) return BuildCompact(lines, mode, advanced, showFps, s, h);

        if (showFps)
        {
            var lowLevel = s.Low1Fps is double low ? (low < 30 ? Level.Bad : low < 60 ? Level.Warn : Level.Normal) : Level.Normal;
            var latLevel = s.LatencyMs is double lat ? (lat > 70 ? Level.Bad : lat > 40 ? Level.Warn : Level.Normal) : Level.Normal;
            lines.Add(new Line($"{Num(s.Fps, "0")} FPS", lowLevel));
            lines.Add(new Line($"{Num(s.Low1Fps, "0")} low", lowLevel));
            lines.Add(new Line($"{Num(s.LatencyMs, "0")} ms", latLevel));
        }

        // With no frame data to show (always on, nothing approved in front) the box falls back to PC stats.
        bool hardware = mode == Mode.SidePanel || advanced || !showFps;
        if (!hardware) return lines;

        if (mode == Mode.Overlay && showFps) lines.Add(new Line($"{Num(s.FrameTimeMs, "0.0")} ms frame", Level.Normal));

        var tempLevel = h.GpuTempC is int t ? (t >= 87 ? Level.Bad : t >= 80 ? Level.Warn : Level.Normal) : Level.Normal;
        lines.Add(new Line($"GPU {Int(h.GpuLoadPct)}%  {Int(h.GpuTempC)}°C", tempLevel));
        lines.Add(new Line($"CPU {Int(h.CpuLoadPct)}%", Level.Normal));
        lines.Add(new Line($"VRAM {Num(h.VramUsedGb, "0.0")} GB", Level.Normal));
        lines.Add(new Line($"RAM {Num(h.RamUsedGb, "0.0")} GB", Level.Normal));

        if (mode == Mode.Overlay && showFps && h.GpuLoadPct is int g)
            lines.Add(new Line(g >= 95 ? "Held back by: GPU" : "Held back by: CPU", Level.Normal));

        return lines;
    }

    private static List<Line> BuildCompact(List<Line> lines, Mode mode, bool advanced, bool showFps, StatsSnapshot s, HardwareSnapshot h)
    {
        if (showFps)
        {
            var lowLevel = s.Low1Fps is double low ? (low < 30 ? Level.Bad : low < 60 ? Level.Warn : Level.Normal) : Level.Normal;
            var latLevel = s.LatencyMs is double lat ? (lat > 70 ? Level.Bad : lat > 40 ? Level.Warn : Level.Normal) : Level.Normal;
            lines.Add(new Line($"{Num(s.Fps, "0")} FPS  {Num(s.Low1Fps, "0")} low  {Num(s.LatencyMs, "0")} ms",
                (Level)Math.Max((int)lowLevel, (int)latLevel)));
        }

        if (mode != Mode.SidePanel && !advanced && showFps) return lines;

        var tempLevel = h.GpuTempC is int t ? (t >= 87 ? Level.Bad : t >= 80 ? Level.Warn : Level.Normal) : Level.Normal;
        lines.Add(new Line($"GPU {Int(h.GpuLoadPct)}% {Int(h.GpuTempC)}°C  CPU {Int(h.CpuLoadPct)}%", tempLevel));
        lines.Add(new Line($"VRAM {Num(h.VramUsedGb, "0.0")}  RAM {Num(h.RamUsedGb, "0.0")} GB", Level.Normal));

        if (mode == Mode.Overlay && showFps)
        {
            string limit = h.GpuLoadPct is int g ? (g >= 95 ? "  limit: GPU" : "  limit: CPU") : "";
            lines.Add(new Line($"{Num(s.FrameTimeMs, "0.0")} ms{limit}", Level.Normal));
        }
        return lines;
    }

    /// <summary>
    /// Where a hand-placed box goes: the saved offset from its monitor's top-left corner,
    /// pulled back inside the monitor if the box would hang off an edge.
    /// </summary>
    public static (int X, int Y) ClampSpot(int offsetX, int offsetY, int areaLeft, int areaTop, int areaWidth, int areaHeight, int boxWidth, int boxHeight)
    {
        int x = Math.Clamp(offsetX, 0, Math.Max(0, areaWidth - boxWidth));
        int y = Math.Clamp(offsetY, 0, Math.Max(0, areaHeight - boxHeight));
        return (areaLeft + x, areaTop + y);
    }

    /// <summary>
    /// Which monitor the side panel goes on. It never lands on a monitor that has a window of an
    /// anti-cheat game on it. Order tried: the wanted monitor, the primary, then any other.
    /// Null means hide the panel. It fails closed: with one monitor, or when we could not work out
    /// which monitor the game is on (nothing blocked), the panel hides instead of guessing.
    /// </summary>
    public static int? PickSideMonitor(int wantedIndex, int monitorCount, IReadOnlyCollection<int> blockedMonitors, int primaryIndex)
    {
        if (monitorCount < 2 || blockedMonitors.Count == 0) return null;
        bool Ok(int i) => i >= 0 && i < monitorCount && !blockedMonitors.Contains(i);
        if (Ok(wantedIndex)) return wantedIndex;
        if (Ok(primaryIndex)) return primaryIndex;
        for (int i = 0; i < monitorCount; i++)
            if (Ok(i)) return i;
        return null;
    }

    private static string Num(double? v, string format) => v is double d ? d.ToString(format, Inv) : "--";
    private static string Int(int? v) => v is int i ? i.ToString(Inv) : "--";
}
