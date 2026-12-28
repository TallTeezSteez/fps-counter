using FpsCounter.Core;

namespace FpsCounter.Core.Tests;

public class AlwaysOnTests
{
    private static readonly HardwareSnapshot Hw = new(GpuTempC: 65, GpuLoadPct: 99, CpuLoadPct: 40, VramUsedGb: 9.24, RamUsedGb: 27.96);

    [Fact]
    public void Always_on_with_nothing_approved_shows_the_box_without_measuring() =>
        Assert.Equal(new Decision(Mode.Overlay, null, false), ModeDecider.Decide(false, null, false, false, alwaysOn: true));

    [Fact]
    public void Always_on_never_measures_an_app_that_is_not_approved() =>
        Assert.Equal(new Decision(Mode.Overlay, null, false), ModeDecider.Decide(false, 1234, false, false, alwaysOn: true));

    [Fact]
    public void Always_on_with_an_approved_game_measures_it() =>
        Assert.Equal(new Decision(Mode.Overlay, 1234, true), ModeDecider.Decide(false, 1234, true, false, alwaysOn: true));

    [Fact]
    public void Always_on_alone_does_not_beat_the_safe_list()
    {
        Assert.Equal(new Decision(Mode.SidePanel, null, false), ModeDecider.Decide(true, 1234, true, false, alwaysOn: true));
        Assert.Equal(new Decision(Mode.SidePanel, null, false), ModeDecider.Decide(true, null, false, false, alwaysOn: true));
    }

    [Fact]
    public void The_owners_override_shows_over_anti_cheat_games()
    {
        Assert.Equal(new Decision(Mode.Overlay, 1234, true), ModeDecider.Decide(true, 1234, true, false, alwaysOn: false, showOverSafeList: true));
        Assert.Equal(new Decision(Mode.Overlay, null, false), ModeDecider.Decide(true, 1234, false, false, alwaysOn: true, showOverSafeList: true));
        Assert.Equal(new Decision(Mode.Idle, null, false), ModeDecider.Decide(true, 1234, false, false, alwaysOn: false, showOverSafeList: true));
    }

    [Fact]
    public void Both_switches_default_to_the_safe_behaviour()
    {
        var path = Path.Combine(Path.GetTempPath(), "fpscounter-tests-" + Guid.NewGuid().ToString("N"), "settings.json");
        var s = Settings.Load(path);
        Assert.True(s.AlwaysOn);
        Assert.True(s.MeasureEverything);
        Assert.False(s.ShowOverAntiCheatGames);
    }

    [Fact]
    public void Box_without_frame_data_shows_pc_stats_instead_of_nothing()
    {
        var slim = Display.Build(Mode.Overlay, false, false, default, Hw, compact: true);
        Assert.Equal(new List<string> { "GPU 99% 65°C  CPU 40%", "VRAM 9.2  RAM 28.0 GB" }, slim.Select(l => l.Text).ToList());
        var big = Display.Build(Mode.Overlay, false, false, default, Hw);
        Assert.Equal(new List<string> { "GPU 99%  65°C", "CPU 40%", "VRAM 9.2 GB", "RAM 28.0 GB" }, big.Select(l => l.Text).ToList());
    }
}
