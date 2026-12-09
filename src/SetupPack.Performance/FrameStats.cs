namespace SetupPack.Performance;

public sealed record FrameStats(
    int Frames,
    double AvgFps,
    double Low1Fps,
    double Low01Fps,
    double MinFps,
    double MaxFps,
    double MedianFrameMs,
    double FrameTimeStdDevMs,
    int Stutters)
{
    public static FrameStats Empty { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>
    /// Computes statistics from frame times (ms). 1% / 0.1% low use the industry-standard definition:
    /// the average FPS of the slowest 1% / 0.1% of frames. A stutter is a frame longer than 2× the median.
    /// </summary>
    public static FrameStats From(IReadOnlyList<double> frameTimesMs)
    {
        var valid = frameTimesMs.Where(f => f > 0 && f < 5000).ToArray();
        if (valid.Length == 0)
        {
            return Empty;
        }

        var sorted = valid.OrderByDescending(f => f).ToArray(); // slowest first
        var totalMs = valid.Sum();
        var avg = valid.Length * 1000.0 / totalMs;
        var median = Percentile(valid.OrderBy(f => f).ToArray(), 0.5);
        var mean = totalMs / valid.Length;
        var std = Math.Sqrt(valid.Sum(f => (f - mean) * (f - mean)) / valid.Length);
        return new FrameStats(
            valid.Length,
            avg,
            LowFps(sorted, 0.01),
            LowFps(sorted, 0.001),
            1000.0 / sorted[0],
            1000.0 / sorted[^1],
            median,
            std,
            valid.Count(f => f > median * 2));
    }

    private static double LowFps(double[] slowestFirst, double fraction)
    {
        var n = Math.Max(1, (int)Math.Ceiling(slowestFirst.Length * fraction));
        return n * 1000.0 / slowestFirst.Take(n).Sum();
    }

    private static double Percentile(double[] ascending, double p)
    {
        var idx = (ascending.Length - 1) * p;
        var lo = (int)Math.Floor(idx);
        var hi = (int)Math.Ceiling(idx);
        return ascending[lo] + ((ascending[hi] - ascending[lo]) * (idx - lo));
    }
}
