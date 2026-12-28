namespace FpsCounter.Core;

/// <summary>One frame as reported by PresentMon.</summary>
/// <param name="TimeSec">When the frame happened, in seconds on PresentMon's clock.</param>
/// <param name="FrameTimeMs">Time since the previous frame, in milliseconds.</param>
/// <param name="LatencyMs">Frame start to on-screen, in milliseconds. Null when PresentMon has no value.</param>
public readonly record struct FrameSample(double TimeSec, double FrameTimeMs, double? LatencyMs);

/// <summary>What the counter shows. Null means "no data" and prints as "--".</summary>
public readonly record struct StatsSnapshot(double? Fps, double? Low1Fps, double? LatencyMs, double? FrameTimeMs);
