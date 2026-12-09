namespace SetupPack.Performance;

public sealed record MetricDelta(string Key, double Before, double After, bool HigherIsBetter)
{
    public double ChangePercent => Before == 0 ? 0 : (After - Before) * 100 / Before;

    public bool Improved => HigherIsBetter ? After > Before : After < Before;
}

/// <summary>Before/after comparison of two game sessions (e.g. before and after optimizing).</summary>
public static class SessionCompare
{
    public static List<MetricDelta> Compare(GameSession before, GameSession after) =>
    [
        new("avg", before.Stats.AvgFps, after.Stats.AvgFps, true),
        new("low1", before.Stats.Low1Fps, after.Stats.Low1Fps, true),
        new("low01", before.Stats.Low01Fps, after.Stats.Low01Fps, true),
        new("frametime", before.Stats.MedianFrameMs, after.Stats.MedianFrameMs, false),
        new("stutters_per_min", PerMinute(before), PerMinute(after), false),
    ];

    /// <summary>Stutters per minute, so sessions of different length are comparable.</summary>
    public static double PerMinute(GameSession s) => s.Duration.TotalMinutes <= 0 ? 0 : s.Stats.Stutters / s.Duration.TotalMinutes;

    public static string Summary(IReadOnlyList<MetricDelta> d, string lang)
    {
        var avg = d.First(x => x.Key == "avg");
        var low = d.First(x => x.Key == "low1");
        return lang == "en"
            ? $"Average FPS {Sign(avg.ChangePercent)}%, 1% low {Sign(low.ChangePercent)}%."
            : $"Ortalama FPS %{Sign(avg.ChangePercent)}, %1 low %{Sign(low.ChangePercent)}.";
    }

    private static string Sign(double v) => (v >= 0 ? "+" : string.Empty) + v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
}
