using FpsCounter.Core;

namespace FpsCounter.Core.Tests;

public class CsvFrameParserTests
{
    private const string NewHeader =
        "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,AllowsTearing,PresentMode,FrameType,CPUStartTime,FrameTime,CPUBusy,CPUWait,GPULatency,GPUTime,GPUBusy,GPUWait,DisplayLatency,DisplayedTime";
    private const string OldHeader =
        "Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents,AllowsTearing,PresentMode,msUntilRenderComplete,msUntilDisplayed,msBetweenDisplayChange";

    [Fact]
    public void Parses_new_style_row()
    {
        var p = new CsvFrameParser(NewHeader);
        Assert.True(p.HasFrameTime);
        Assert.True(p.HasLatency);
        Assert.True(p.TryParse("game.exe,4242,0x1,DXGI,0,0,1,Hardware: Independent Flip,Application,12.5000,6.9444,3.1,3.8,1.2,5.0,4.9,0.1,21.3000,6.9", out var ft, out var lat));
        Assert.Equal(6.9444, ft, 3);
        Assert.Equal(21.3, lat!.Value, 3);
    }

    [Fact]
    public void Header_with_old_names_parses()
    {
        var p = new CsvFrameParser(OldHeader);
        Assert.True(p.TryParse("game.exe,4242,0x1,DXGI,0,0,0,3.25,0.2,8.3333,1,Composed: Flip,4.0,18.5,8.3", out var ft, out var lat));
        Assert.Equal(8.3333, ft, 3);
        Assert.Equal(18.5, lat!.Value, 3);
    }

    [Fact]
    public void Missing_latency_column_gives_null_latency()
    {
        var p = new CsvFrameParser("Application,CPUStartTime,FrameTime");
        Assert.False(p.HasLatency);
        Assert.True(p.TryParse("game.exe,1.0,10.0", out _, out var lat));
        Assert.Null(lat);
    }

    [Fact]
    public void Missing_frame_time_column_never_parses()
    {
        var p = new CsvFrameParser("Application,CPUStartTime,SomethingNew");
        Assert.False(p.HasFrameTime);
        Assert.False(p.TryParse("game.exe,1.0,10.0", out _, out _));
    }

    [Fact]
    public void NA_latency_is_null_but_row_still_counts()
    {
        var p = new CsvFrameParser("Application,CPUStartTime,FrameTime,DisplayLatency");
        Assert.True(p.TryParse("game.exe,1.0,10.0,NA", out _, out var lat));
        Assert.Null(lat);
        Assert.True(p.TryParse("game.exe,1.0,10.0,", out _, out lat));
        Assert.Null(lat);
    }

    [Fact]
    public void NA_or_zero_frame_time_is_rejected()
    {
        var p = new CsvFrameParser("Application,CPUStartTime,FrameTime,DisplayLatency");
        Assert.False(p.TryParse("game.exe,1.0,NA,20", out _, out _));
        Assert.False(p.TryParse("game.exe,1.0,0,20", out _, out _));
        Assert.False(p.TryParse("game.exe,1.0,-3,20", out _, out _));
    }

    [Fact]
    public void Short_or_garbage_lines_return_false()
    {
        var p = new CsvFrameParser(NewHeader);
        Assert.False(p.TryParse("", out _, out _));
        Assert.False(p.TryParse("abc", out _, out _));
        Assert.False(p.TryParse("game.exe,4242,0x1,DXGI", out _, out _));
        Assert.False(p.TryParse("warning: some events were lost", out _, out _));
        Assert.False(p.TryParse(NewHeader, out _, out _));
    }

    [Fact]
    public void Header_match_ignores_case_and_spaces()
    {
        var p = new CsvFrameParser(" application , cpustarttime , FRAMETIME ");
        Assert.True(p.HasFrameTime);
        Assert.True(p.TryParse("game.exe, 2.0 , 5.0 ", out var ft, out _));
        Assert.Equal(5.0, ft, 3);
    }

    [Fact]
    public void Garbage_header_does_not_throw()
    {
        var p = new CsvFrameParser("error: failed to start trace session (access denied)");
        Assert.False(p.HasFrameTime);
        Assert.False(p.TryParse("anything", out _, out _));
    }

    [Fact]
    public void Decimal_point_is_always_a_dot()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var p = new CsvFrameParser("Application,FrameTime");
            Assert.True(p.TryParse("game.exe,6.5", out var ft, out _));
            Assert.Equal(6.5, ft, 3);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }
}

public class FrameFeedTests
{
    private const string Header = "Application,FrameTime,DisplayLatency";

    private static FrameFeed Fed(int frames, string frameMs = "10.0", string lat = "20.0")
    {
        var f = new FrameFeed();
        f.OnLine(Header);
        for (int i = 0; i < frames; i++) f.OnLine($"game.exe,{frameMs},{lat}");
        return f;
    }

    [Fact]
    public void Feeds_frames_into_stats()
    {
        var r = Fed(200).Snapshot(secondsSinceLastFrame: 0.01);
        Assert.Equal(100.0, r.Fps!.Value, 1);
        Assert.Equal(100.0, r.Low1Fps!.Value, 1);
        Assert.Equal(20.0, r.LatencyMs!.Value, 1);
    }

    [Fact]
    public void No_frames_for_over_a_second_shows_no_data()
    {
        var r = Fed(200).Snapshot(secondsSinceLastFrame: 1.5);
        Assert.Null(r.Fps);
        Assert.Null(r.Low1Fps);
    }

    [Fact]
    public void Before_any_line_there_is_no_data()
    {
        Assert.Null(new FrameFeed().Snapshot(0).Fps);
    }

    [Fact]
    public void Unusable_header_is_reported()
    {
        var f = new FrameFeed();
        f.OnLine("error: failed to start trace session (access denied)");
        Assert.NotNull(f.Error);
        Assert.Contains("access denied", f.Error!);
        f.OnLine("game.exe,10.0,20.0");
        Assert.Null(f.Snapshot(0).Fps);
    }

    [Fact]
    public void Good_header_has_no_error_and_bad_rows_are_skipped()
    {
        var f = Fed(200);
        Assert.Null(f.Error);
        f.OnLine("warning: lost events");
        f.OnLine("");
        Assert.Equal(100.0, f.Snapshot(0.01).Fps!.Value, 1);
    }

    [Fact]
    public void Reset_forgets_header_and_frames()
    {
        var f = Fed(200);
        f.Reset();
        Assert.Null(f.Snapshot(0).Fps);
        f.OnLine("Application,msBetweenPresents");
        for (int i = 0; i < 60; i++) f.OnLine("game.exe,5.0");
        Assert.Equal(200.0, f.Snapshot(0.01).Fps!.Value, 1);
    }

    [Fact]
    public void Banner_or_warning_before_the_header_does_not_break_the_session()
    {
        var f = new FrameFeed();
        f.OnLine("PresentMon 2.6.0");
        f.OnLine("warning: something harmless");
        Assert.NotNull(f.Error);
        f.OnLine(Header);
        Assert.Null(f.Error);
        for (int i = 0; i < 60; i++) f.OnLine("game.exe,10.0,20.0");
        Assert.Equal(100.0, f.Snapshot(0.01).Fps!.Value, 1);
    }
}
