namespace FpsCounter.Core;

/// <summary>
/// Rolling frame statistics. Every frame is counted; nothing is sampled.
/// FPS and latency cover the last 0.5 s, the 1% low covers the last 10 s.
/// Not thread-safe: callers lock around Add/Get.
/// </summary>
public sealed class FrameStats
{
    public const double LiveWindowSec = 0.5;
    public const double LowWindowSec = 10.0;
    public const int MinSamplesForLow = 100;

    private readonly Queue<FrameSample> _frames = new();
    private double[] _sortBuffer = new double[4096];

    public void Add(FrameSample s)
    {
        if (!(s.FrameTimeMs > 0) || double.IsInfinity(s.FrameTimeMs) || double.IsNaN(s.TimeSec)) return;
        _frames.Enqueue(s);
        Trim(s.TimeSec);
    }

    public void Clear() => _frames.Clear();

    public StatsSnapshot Get(double nowSec)
    {
        Trim(nowSec);
        if (_frames.Count == 0) return default;

        if (_sortBuffer.Length < _frames.Count) _sortBuffer = new double[_frames.Count * 2];

        double liveCutoff = nowSec - LiveWindowSec;
        double ftSum = 0, latSum = 0;
        int ftCount = 0, latCount = 0, n = 0;
        foreach (var f in _frames)
        {
            _sortBuffer[n++] = f.FrameTimeMs;
            if (f.TimeSec > liveCutoff)
            {
                ftSum += f.FrameTimeMs; ftCount++;
                if (f.LatencyMs is double l) { latSum += l; latCount++; }
            }
        }

        if (ftCount == 0) return default;

        double meanFt = ftSum / ftCount;
        double? low = null;
        if (n >= MinSamplesForLow)
        {
            Array.Sort(_sortBuffer, 0, n);
            int rank = (int)Math.Ceiling(0.99 * n); // nearest-rank 99th percentile, 1-based
            low = 1000.0 / _sortBuffer[rank - 1];
        }

        return new StatsSnapshot(
            Fps: 1000.0 / meanFt,
            Low1Fps: low,
            LatencyMs: latCount > 0 ? latSum / latCount : null,
            FrameTimeMs: meanFt);
    }

    private void Trim(double nowSec)
    {
        double cutoff = nowSec - LowWindowSec;
        while (_frames.Count > 0 && _frames.Peek().TimeSec <= cutoff) _frames.Dequeue();
    }
}
