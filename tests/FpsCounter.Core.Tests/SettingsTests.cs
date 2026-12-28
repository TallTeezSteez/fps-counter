using FpsCounter.Core;

namespace FpsCounter.Core.Tests;

public class SettingsTests
{
    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "fpscounter-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void Missing_file_gives_defaults_and_writes_file()
    {
        var path = Path.Combine(TempDir(), "sub", "settings.json");
        var s = Settings.Load(path);
        Assert.Equal("TopLeft", s.Corner);
        Assert.Equal(1.0, s.Scale, 3);
        Assert.Equal(1, s.SideMonitorIndex);
        Assert.False(s.AdvancedView);
        Assert.False(s.FpsOnSidePanel);
        Assert.Equal("Ctrl+Alt+F", s.HotkeyToggle);
        Assert.Equal("Ctrl+Alt+G", s.HotkeyView);
        Assert.True(s.SafeList.Count > 10);
        Assert.Equal(0, s.ApprovedGames.Count);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Invalid_json_gives_defaults_and_keeps_the_bad_file()
    {
        var dir = TempDir();
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ \"Corner\": \"TopRight\", oops");
        var s = Settings.Load(path);
        Assert.Equal("TopLeft", s.Corner);
        Assert.True(File.Exists(Path.Combine(dir, "settings.bad.json")));
        Assert.Contains("oops", File.ReadAllText(Path.Combine(dir, "settings.bad.json")));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Unknown_keys_ignored_and_missing_keys_take_defaults()
    {
        var path = Path.Combine(TempDir(), "settings.json");
        File.WriteAllText(path, "{ \"Corner\": \"BottomRight\", \"Mystery\": 5, }");
        var s = Settings.Load(path);
        Assert.Equal("BottomRight", s.Corner);
        Assert.Equal("Ctrl+Alt+F", s.HotkeyToggle);
        Assert.True(s.SafeList.Count > 10);
    }

    [Fact]
    public void Null_lists_and_silly_values_are_repaired()
    {
        var path = Path.Combine(TempDir(), "settings.json");
        File.WriteAllText(path, "{ \"SafeList\": null, \"ApprovedGames\": null, \"Scale\": -4, \"Corner\": \"Middle\", \"SideMonitorIndex\": -2 }");
        var s = Settings.Load(path);
        Assert.True(s.SafeList.Count > 10);
        Assert.Equal(0, s.ApprovedGames.Count);
        Assert.Equal(1.0, s.Scale, 3);
        Assert.Equal("TopLeft", s.Corner);
        Assert.Equal(1, s.SideMonitorIndex);
    }

    [Fact]
    public void An_emptied_safe_list_is_refilled()
    {
        // Emptying the safe list by accident must not turn the protection off.
        var path = Path.Combine(TempDir(), "settings.json");
        File.WriteAllText(path, "{ \"SafeList\": [] }");
        Assert.True(Settings.Load(path).SafeList.Count > 10);
    }

    [Fact]
    public void A_file_that_is_busy_is_left_alone()
    {
        // An editor holding the file for a moment must not wipe the user's settings.
        var dir = TempDir();
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ \"Corner\": \"BottomRight\" }");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var s = Settings.Load(path);
            Assert.Equal("TopLeft", s.Corner);
        }
        Assert.Contains("BottomRight", File.ReadAllText(path));
        Assert.False(File.Exists(Path.Combine(dir, "settings.bad.json")));
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        var path = Path.Combine(TempDir(), "settings.json");
        var s = Settings.Load(path);
        s.AdvancedView = true;
        s.ApprovedGames.Add("Cyberpunk2077");
        s.Save(path);
        var t = Settings.Load(path);
        Assert.True(t.AdvancedView);
        Assert.Equal(new List<string> { "Cyberpunk2077" }, t.ApprovedGames);
    }
}

public class SafeListTests
{
    private static SafeList Default() => new(Settings.DefaultSafeList);

    [Fact]
    public void Known_anti_cheat_games_match()
    {
        var s = Default();
        foreach (var name in new[] { "cod", "COD.exe", "cod24-cod.exe", "ModernWarfare", "BlackOpsColdWar", "bf6", "bf2042.exe",
                     "EscapeFromTarkov", "EscapeFromTarkov_BE", "RainbowSix", "RainbowSix_BE.exe", "VALORANT-Win64-Shipping",
                     "League of Legends.exe", "LeagueClientUx", "BEService_x64", "EasyAntiCheat_EOS", "EAAntiCheat.GameServiceLauncher" })
            Assert.True(s.Matches(name), name);
    }

    [Fact]
    public void Everyday_programs_do_not_match()
    {
        var s = Default();
        foreach (var name in new[] { "Code", "Code.exe", "codium", "codex", "bfsvc", "notepad", "explorer", "Cyberpunk2077", "", "  " })
            Assert.False(s.Matches(name), name);
    }

    [Fact]
    public void AnyRunning_checks_every_name()
    {
        var s = Default();
        Assert.True(s.AnyRunning(new[] { "notepad", "EscapeFromTarkov" }));
        Assert.False(s.AnyRunning(new[] { "notepad", "explorer" }));
        Assert.False(s.AnyRunning(Array.Empty<string>()));
    }

    [Fact]
    public void User_patterns_work_with_or_without_exe()
    {
        var s = new SafeList(new[] { "MyGame.exe", "  other*  ", "", "a.b+c" });
        Assert.True(s.Matches("mygame"));
        Assert.True(s.Matches("MYGAME.EXE"));
        Assert.True(s.Matches("OtherThing"));
        Assert.True(s.Matches("a.b+c"));
        Assert.False(s.Matches("aXb+c"));
        Assert.False(s.Matches("mygame2"));
    }
}

public class ModeDeciderTests
{
    [Fact]
    public void Nothing_running_is_idle() =>
        Assert.Equal(new Decision(Mode.Idle, null, false), ModeDecider.Decide(false, null, false, false));

    [Fact]
    public void Approved_game_gets_the_overlay() =>
        Assert.Equal(new Decision(Mode.Overlay, 1234, true), ModeDecider.Decide(false, 1234, true, false));

    [Fact]
    public void Unapproved_game_gets_nothing() =>
        Assert.Equal(new Decision(Mode.Idle, null, false), ModeDecider.Decide(false, 1234, false, false));

    [Fact]
    public void Safe_list_beats_foreground_game() =>
        Assert.Equal(new Decision(Mode.SidePanel, null, false), ModeDecider.Decide(true, 1234, true, false));

    [Fact]
    public void Safe_list_with_no_game_window_is_still_side_panel() =>
        Assert.Equal(new Decision(Mode.SidePanel, null, false), ModeDecider.Decide(true, null, false, false));

    [Fact]
    public void Side_panel_fps_only_when_switched_on_and_a_game_window_exists()
    {
        Assert.Equal(new Decision(Mode.SidePanel, 999, true), ModeDecider.Decide(true, 999, false, true));
        Assert.Equal(new Decision(Mode.SidePanel, null, false), ModeDecider.Decide(true, null, false, true));
    }
}

public class DisplayTests
{
    private static readonly HardwareSnapshot Hw = new(GpuTempC: 65, GpuLoadPct: 99, CpuLoadPct: 40, VramUsedGb: 9.24, RamUsedGb: 27.96);
    private static List<string> Text(IReadOnlyList<Line> lines) => lines.Select(l => l.Text).ToList();

    [Fact]
    public void Simple_view_text()
    {
        var lines = Display.Build(Mode.Overlay, false, true, new StatsSnapshot(144.4, 98.2, 21.4, 6.9), Hw);
        Assert.Equal(new List<string> { "144 FPS", "98 low", "21 ms" }, Text(lines));
    }

    [Fact]
    public void No_data_prints_dashes()
    {
        var lines = Display.Build(Mode.Overlay, false, true, default, default);
        Assert.Equal(new List<string> { "-- FPS", "-- low", "-- ms" }, Text(lines));
        Assert.True(lines.All(l => l.Level == Level.Normal));
    }

    [Fact]
    public void Advanced_view_has_nine_lines()
    {
        var lines = Display.Build(Mode.Overlay, true, true, new StatsSnapshot(144, 98, 21, 6.94), Hw);
        Assert.Equal(new List<string>
        {
            "144 FPS", "98 low", "21 ms", "6.9 ms frame", "GPU 99%  65°C", "CPU 40%", "VRAM 9.2 GB", "RAM 28.0 GB", "Held back by: GPU"
        }, Text(lines));
    }

    [Fact]
    public void Held_back_by_cpu_when_gpu_has_room_and_hidden_when_unknown()
    {
        var cpu = Display.Build(Mode.Overlay, true, true, default, Hw with { GpuLoadPct = 94 });
        Assert.Equal("Held back by: CPU", cpu[^1].Text);
        var unknown = Display.Build(Mode.Overlay, true, true, default, Hw with { GpuLoadPct = null, GpuTempC = null });
        Assert.Equal(8, unknown.Count);
        Assert.Equal("GPU --%  --°C", unknown[4].Text);
    }

    [Fact]
    public void Side_panel_shows_pc_stats_only()
    {
        var lines = Display.Build(Mode.SidePanel, false, false, new StatsSnapshot(144, 98, 21, 6.9), Hw);
        Assert.Equal(new List<string> { "GPU 99%  65°C", "CPU 40%", "VRAM 9.2 GB", "RAM 28.0 GB" }, Text(lines));
        Assert.False(lines.Any(l => l.Text.Contains("FPS")));
    }

    [Fact]
    public void Side_panel_with_fps_switch_puts_frames_on_top()
    {
        var lines = Display.Build(Mode.SidePanel, false, true, new StatsSnapshot(144, 98, 21, 6.9), Hw);
        Assert.Equal(7, lines.Count);
        Assert.Equal("144 FPS", lines[0].Text);
    }

    [Fact]
    public void Idle_shows_nothing() =>
        Assert.Equal(0, Display.Build(Mode.Idle, true, true, default, Hw).Count);

    private static Level LowLevel(double low) =>
        Display.Build(Mode.Overlay, false, true, new StatsSnapshot(200, low, 10, 5), default)[1].Level;
    private static Level LatLevel(double lat) =>
        Display.Build(Mode.Overlay, false, true, new StatsSnapshot(200, 100, lat, 5), default)[2].Level;
    private static Level TempLevel(int t) =>
        Display.Build(Mode.SidePanel, false, false, default, Hw with { GpuTempC = t })[0].Level;

    [Fact]
    public void Level_boundaries()
    {
        Assert.Equal(Level.Bad, LowLevel(29)); Assert.Equal(Level.Warn, LowLevel(30));
        Assert.Equal(Level.Warn, LowLevel(59)); Assert.Equal(Level.Normal, LowLevel(60));
        Assert.Equal(Level.Normal, LatLevel(40)); Assert.Equal(Level.Warn, LatLevel(41));
        Assert.Equal(Level.Warn, LatLevel(70)); Assert.Equal(Level.Bad, LatLevel(71));
        Assert.Equal(Level.Normal, TempLevel(79)); Assert.Equal(Level.Warn, TempLevel(80));
        Assert.Equal(Level.Warn, TempLevel(86)); Assert.Equal(Level.Bad, TempLevel(87));
    }

    [Fact]
    public void Fps_line_takes_the_low_lines_level()
    {
        var lines = Display.Build(Mode.Overlay, false, true, new StatsSnapshot(200, 25, 10, 5), default);
        Assert.Equal(Level.Bad, lines[0].Level);
    }
}

public class SideMonitorTests
{
    private static int[] B(params int[] blocked) => blocked;

    [Fact]
    public void Picks_the_wanted_monitor_when_it_exists_and_the_game_is_elsewhere() =>
        Assert.Equal(1, Display.PickSideMonitor(1, 3, B(0), 0));

    [Fact]
    public void Never_picks_a_monitor_with_a_game_window_on_it()
    {
        Assert.Equal(0, Display.PickSideMonitor(1, 3, B(1), 0));
        Assert.Equal(2, Display.PickSideMonitor(1, 3, B(0, 1), 0));
        Assert.Null(Display.PickSideMonitor(1, 3, B(0, 1, 2), 0));
    }

    [Fact]
    public void Missing_monitor_falls_back_to_primary_then_any_other()
    {
        Assert.Equal(0, Display.PickSideMonitor(5, 3, B(1), 0));
        Assert.Equal(1, Display.PickSideMonitor(5, 3, B(0), 0));
    }

    [Fact]
    public void Single_monitor_always_hides()
    {
        Assert.Null(Display.PickSideMonitor(0, 1, B(0), 0));
        Assert.Null(Display.PickSideMonitor(0, 1, B(), 0));
    }

    [Fact]
    public void Unknown_game_monitor_hides_the_panel()
    {
        // If we cannot tell which monitor the anti-cheat game is on, we do not guess.
        Assert.Null(Display.PickSideMonitor(2, 3, B(), 0));
        Assert.Null(Display.PickSideMonitor(1, 2, B(), 0));
    }
}
