using FpsCounter.Core;

namespace FpsCounter.Core.Tests;

public class FrameStatsTests
{
    // Adds frames back to back; returns the time of the last frame.
    private static double Add(FrameStats s, double startSec, IEnumerable<double> frameTimesMs, double? latency = null)
    {
        double t = startSec;
        foreach (var ft in frameTimesMs)
        {
            t += ft / 1000.0;
            s.Add(new FrameSample(t, ft, latency));
        }
        return t;
    }

    [Fact]
    public void Steady_100fps()
    {
        var s = new FrameStats();
        double now = Add(s, 0, Enumerable.Repeat(10.0, 200));
        var r = s.Get(now);
        Assert.Equal(100.0, r.Fps!.Value, 1);
        Assert.Equal(100.0, r.Low1Fps!.Value, 1);
        Assert.Equal(10.0, r.FrameTimeMs!.Value, 1);
    }

    [Fact]
    public void Stutter_shows_in_low_not_fps()
    {
        // 980 frames at 5 ms and 20 at 50 ms. The slow ones are early, so the last 0.5 s is all 5 ms.
        var frames = Enumerable.Range(0, 1000).Select(i => i % 40 == 0 && i < 800 ? 50.0 : 5.0).ToList();
        Assert.Equal(20, frames.Count(f => f == 50.0));
        var s = new FrameStats();
        double now = Add(s, 0, frames);
        var r = s.Get(now);
        Assert.Equal(200.0, r.Fps!.Value, 1);
        Assert.Equal(20.0, r.Low1Fps!.Value, 1);
    }

    [Fact]
    public void Empty_window_is_null()
    {
        var r = new FrameStats().Get(1.0);
        Assert.Null(r.Fps);
        Assert.Null(r.Low1Fps);
        Assert.Null(r.LatencyMs);
        Assert.Null(r.FrameTimeMs);
    }

    [Fact]
    public void Low_is_null_under_100_samples()
    {
        var s = new FrameStats();
        double now = Add(s, 0, Enumerable.Repeat(10.0, 50));
        var r = s.Get(now);
        Assert.NotNull(r.Fps);
        Assert.Null(r.Low1Fps);
    }

    [Fact]
    public void Stale_frames_drop_out()
    {
        var s = new FrameStats();
        Add(s, 0, Enumerable.Repeat(10.0, 100));
        var r = s.Get(20.0);
        Assert.Null(r.Fps);
        Assert.Null(r.Low1Fps);
    }

    [Fact]
    public void Latency_ignores_nulls()
    {
        var s = new FrameStats();
        s.Add(new FrameSample(1.00, 10, 20));
        s.Add(new FrameSample(1.01, 10, null));
        s.Add(new FrameSample(1.02, 10, 30));
        Assert.Equal(25.0, s.Get(1.02).LatencyMs!.Value, 1);
    }

    [Fact]
    public void Latency_is_null_when_no_frame_has_one()
    {
        var s = new FrameStats();
        s.Add(new FrameSample(1.00, 10, null));
        var r = s.Get(1.0);
        Assert.NotNull(r.Fps);
        Assert.Null(r.LatencyMs);
    }

    [Fact]
    public void Clear_empties_everything()
    {
        var s = new FrameStats();
        double now = Add(s, 0, Enumerable.Repeat(10.0, 200));
        s.Clear();
        Assert.Null(s.Get(now).Fps);
    }

    [Fact]
    public void Zero_or_negative_frame_times_are_ignored()
    {
        var s = new FrameStats();
        s.Add(new FrameSample(1.00, 0, null));
        s.Add(new FrameSample(1.01, -5, null));
        Assert.Null(s.Get(1.01).Fps);
    }
}
