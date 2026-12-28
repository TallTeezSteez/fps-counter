using FpsCounter.Core;

namespace FpsCounter.Core.Tests;

public class CompactDisplayTests
{
    private static readonly HardwareSnapshot Hw = new(GpuTempC: 65, GpuLoadPct: 99, CpuLoadPct: 40, VramUsedGb: 9.24, RamUsedGb: 27.96);
    private static List<string> Text(IReadOnlyList<Line> lines) => lines.Select(l => l.Text).ToList();

    [Fact]
    public void Compact_simple_view_is_one_line()
    {
        var lines = Display.Build(Mode.Overlay, false, true, new StatsSnapshot(144.4, 98.2, 21.4, 6.9), Hw, compact: true);
        Assert.Equal(new List<string> { "144 FPS  98 low  21 ms" }, Text(lines));
    }

    [Fact]
    public void Compact_no_data_prints_dashes()
    {
        var lines = Display.Build(Mode.Overlay, false, true, default, default, compact: true);
        Assert.Equal(new List<string> { "-- FPS  -- low  -- ms" }, Text(lines));
    }

    [Fact]
    public void Compact_advanced_view_is_four_lines()
    {
        var lines = Display.Build(Mode.Overlay, true, true, new StatsSnapshot(144, 98, 21, 6.94), Hw, compact: true);
        Assert.Equal(new List<string>
        {
            "144 FPS  98 low  21 ms", "GPU 99% 65°C  CPU 40%", "VRAM 9.2  RAM 28.0 GB", "6.9 ms  limit: GPU"
        }, Text(lines));
    }

    [Fact]
    public void Compact_limit_is_cpu_when_gpu_has_room_and_left_out_when_unknown()
    {
        var cpu = Display.Build(Mode.Overlay, true, true, new StatsSnapshot(144, 98, 21, 6.94), Hw with { GpuLoadPct = 50 }, compact: true);
        Assert.Equal("6.9 ms  limit: CPU", cpu[^1].Text);
        var unknown = Display.Build(Mode.Overlay, true, true, new StatsSnapshot(144, 98, 21, 6.94), Hw with { GpuLoadPct = null }, compact: true);
        Assert.Equal("6.9 ms", unknown[^1].Text);
    }

    [Fact]
    public void Compact_side_panel_shows_pc_stats_only()
    {
        var lines = Display.Build(Mode.SidePanel, false, false, new StatsSnapshot(144, 98, 21, 6.9), Hw, compact: true);
        Assert.Equal(new List<string> { "GPU 99% 65°C  CPU 40%", "VRAM 9.2  RAM 28.0 GB" }, Text(lines));
    }

    [Fact]
    public void Compact_line_takes_the_worst_level()
    {
        Level L(double low, double lat) => Display.Build(Mode.Overlay, false, true, new StatsSnapshot(200, low, lat, 5), default, compact: true)[0].Level;
        Assert.Equal(Level.Normal, L(100, 10));
        Assert.Equal(Level.Warn, L(100, 50));
        Assert.Equal(Level.Bad, L(20, 50));
        Assert.Equal(Level.Bad, L(100, 90));
        var hot = Display.Build(Mode.SidePanel, false, false, default, Hw with { GpuTempC = 90 }, compact: true);
        Assert.Equal(Level.Bad, hot[0].Level);
    }

    [Fact]
    public void Compact_idle_shows_nothing() =>
        Assert.Equal(0, Display.Build(Mode.Idle, true, true, default, Hw, compact: true).Count);
}

public class MoveTests
{
    [Fact]
    public void Corners_cycle_clockwise_and_wrap()
    {
        Assert.Equal("TopRight", Settings.NextCorner("TopLeft"));
        Assert.Equal("BottomRight", Settings.NextCorner("TopRight"));
        Assert.Equal("BottomLeft", Settings.NextCorner("BottomRight"));
        Assert.Equal("TopLeft", Settings.NextCorner("BottomLeft"));
        Assert.Equal("TopLeft", Settings.NextCorner("nonsense"));
    }

    [Fact]
    public void New_settings_default_to_slim_with_no_custom_spot()
    {
        var path = Path.Combine(Path.GetTempPath(), "fpscounter-tests-" + Guid.NewGuid().ToString("N"), "settings.json");
        var s = Settings.Load(path);
        Assert.True(s.Compact);
        Assert.Null(s.CustomX);
        Assert.Null(s.CustomY);
        Assert.Equal("Ctrl+Alt+M", s.HotkeyMove);
    }

    [Fact]
    public void Old_settings_file_without_the_new_lines_gets_the_defaults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fpscounter-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ \"Corner\": \"TopLeft\", \"AdvancedView\": true }");
        var s = Settings.Load(path);
        Assert.True(s.Compact);
        Assert.Equal("Ctrl+Alt+M", s.HotkeyMove);
        Assert.True(s.AdvancedView);
    }

    [Fact]
    public void Half_a_custom_spot_is_dropped()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fpscounter-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ \"CustomX\": 300 }");
        var s = Settings.Load(path);
        Assert.Null(s.CustomX);
        Assert.Null(s.CustomY);
    }

    [Fact]
    public void Custom_spot_is_kept_inside_the_monitor()
    {
        // area 2560x1440 at (0,0), box 200x30
        Assert.Equal((300, 400), Display.ClampSpot(300, 400, 0, 0, 2560, 1440, 200, 30));
        Assert.Equal((2360, 1410), Display.ClampSpot(9999, 9999, 0, 0, 2560, 1440, 200, 30));
        Assert.Equal((0, 0), Display.ClampSpot(-50, -50, 0, 0, 2560, 1440, 200, 30));
        // a monitor to the left of the main one: offsets are relative to that monitor
        Assert.Equal((-1080 + 100, 50), Display.ClampSpot(100, 50, -1080, 0, 1080, 1920, 200, 30));
        // box bigger than the monitor: pin to the top-left
        Assert.Equal((0, 0), Display.ClampSpot(10, 10, 0, 0, 100, 20, 200, 30));
    }
}
