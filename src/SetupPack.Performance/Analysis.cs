namespace SetupPack.Performance;

/// <summary>One-second sample of system metrics during a game session.</summary>
public sealed record MetricSample(
    double Seconds,
    double Fps,
    double CpuTotal,
    double CpuMaxCore,
    double GpuUtil,
    double GpuTempC,
    double CpuTempC,
    double CpuClockMhz,
    double VramUsedPct,
    double RamUsedPct,
    double DiskActivePct,
    bool Stutter,
    string TopProcess = "",
    double TopProcessCpu = 0);

public sealed record SessionContext(
    string Game,
    int DisplayHz,
    bool OnBattery,
    bool PowerSaverPlan,
    bool GameOnHdd,
    bool RamXmpOff,
    int GpuDriverAgeDays);

public enum FindingKind
{
    CpuBottleneck,
    GpuBottleneck,
    ThermalThrottling,
    VramOverflow,
    RamPressure,
    BackgroundProcess,
    DiskBottleneck,
    RefreshMismatch,
    PowerPlan,
    OldDriver,
}

public sealed record Finding(FindingKind Kind, double Confidence, string Tr, string En, string EvidenceTr, string EvidenceEn, string? FixTweakId = null)
{
    public string Text => Core.Models.Localized.Language == "en" ? En : Tr;

    public string Evidence => Core.Models.Localized.Language == "en" ? EvidenceEn : EvidenceTr;
}

/// <summary>Explainable rule engine: every finding carries the numbers that triggered it.</summary>
public static class Analyzer
{
    public static List<Finding> Analyze(IReadOnlyList<MetricSample> s, FrameStats stats, SessionContext ctx)
    {
        var f = new List<Finding>();
        if (s.Count < 5)
        {
            return f;
        }

        double Share(Func<MetricSample, bool> p) => s.Count(p) / (double)s.Count;

        var cpuBound = Share(x => x.GpuUtil < 80 && x.CpuMaxCore > 92);
        if (cpuBound > 0.3)
        {
            f.Add(new(FindingKind.CpuBottleneck, Math.Min(1, cpuBound + 0.2),
                "İşlemci darboğazı: GPU tam kullanılamıyor.", "CPU bottleneck: the GPU is under-utilised.",
                $"Sürenin %{cpuBound * 100:0}'inde GPU < %80 iken en yoğun çekirdek > %92.", $"{cpuBound * 100:0}% of the time GPU < 80% while the busiest core > 92%."));
        }

        var gpuBound = Share(x => x.GpuUtil > 95);
        if (gpuBound > 0.6 && stats.AvgFps < Math.Max(ctx.DisplayHz, 60))
        {
            f.Add(new(FindingKind.GpuBottleneck, gpuBound,
                "Ekran kartı darboğazı: grafik ayarlarını düşürün veya DLSS/FSR kullanın.", "GPU bottleneck: lower graphics settings or enable DLSS/FSR.",
                $"Sürenin %{gpuBound * 100:0}'inde GPU > %95, ortalama {stats.AvgFps:0} FPS < {ctx.DisplayHz} Hz.", $"GPU > 95% for {gpuBound * 100:0}% of the time, average {stats.AvgFps:0} FPS < {ctx.DisplayHz} Hz."));
        }

        var maxClock = s.Max(x => x.CpuClockMhz);
        var hot = s.Where(x => x.CpuTempC >= 90 || x.GpuTempC >= 85).ToList();
        if (hot.Count > s.Count * 0.1 && maxClock > 0 && hot.Average(x => x.CpuClockMhz) < maxClock * 0.85)
        {
            f.Add(new(FindingKind.ThermalThrottling, 0.8,
                "Termal kısıtlama: sıcaklık yüzünden saat hızı düşüyor. Soğutmayı ve toz durumunu kontrol edin.", "Thermal throttling: clocks drop because of heat. Check cooling and dust.",
                $"Sıcak anlarda (CPU ≥ 90 °C / GPU ≥ 85 °C) ortalama saat {hot.Average(x => x.CpuClockMhz):0} MHz, en yüksek {maxClock:0} MHz.", $"While hot (CPU ≥ 90 °C / GPU ≥ 85 °C) average clock {hot.Average(x => x.CpuClockMhz):0} MHz vs max {maxClock:0} MHz."));
        }

        var vramFull = s.Where(x => x.VramUsedPct > 95).ToList();
        if (vramFull.Count > s.Count * 0.2 && vramFull.Count(x => x.Stutter) > vramFull.Count * 0.15)
        {
            f.Add(new(FindingKind.VramOverflow, 0.75,
                "Ekran kartı belleği (VRAM) doluyor: doku kalitesini bir kademe düşürün.", "VRAM is full: lower texture quality one step.",
                $"VRAM > %95 olan anların %{vramFull.Count(x => x.Stutter) * 100.0 / vramFull.Count:0}'inde takılma var.", $"{vramFull.Count(x => x.Stutter) * 100.0 / vramFull.Count:0}% of VRAM > 95% moments stutter."));
        }

        if (Share(x => x.RamUsedPct > 90) > 0.3 || ctx.RamXmpOff)
        {
            f.Add(new(FindingKind.RamPressure, ctx.RamXmpOff ? 0.9 : 0.6,
                ctx.RamXmpOff ? "RAM nominal hızının altında çalışıyor: BIOS'tan XMP/EXPO'yu açın." : "RAM yetersiz: arka plan uygulamalarını kapatın.",
                ctx.RamXmpOff ? "RAM runs below its rated speed: enable XMP/EXPO in BIOS." : "Low on RAM: close background apps.",
                $"RAM > %90 süresi: %{Share(x => x.RamUsedPct > 90) * 100:0}.", $"Time with RAM > 90%: {Share(x => x.RamUsedPct > 90) * 100:0}%."));
        }

        // Background process whose CPU spikes coincide with stutters.
        var stutters = s.Where(x => x.Stutter && x.TopProcess.Length > 0).ToList();
        var culprit = stutters.GroupBy(x => x.TopProcess).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (culprit is not null && stutters.Count >= 3 && culprit.Count() >= stutters.Count * 0.5 && culprit.Average(x => x.TopProcessCpu) > 10)
        {
            f.Add(new(FindingKind.BackgroundProcess, culprit.Count() / (double)stutters.Count,
                $"Takılmaların çoğu {culprit.Key} arka planda yüksek CPU kullanırken oluyor.", $"Most stutters happen while {culprit.Key} uses high CPU in the background.",
                $"{stutters.Count} takılmanın {culprit.Count()}'inde {culprit.Key} ortalama %{culprit.Average(x => x.TopProcessCpu):0} CPU kullanıyordu.", $"In {culprit.Count()} of {stutters.Count} stutters {culprit.Key} averaged {culprit.Average(x => x.TopProcessCpu):0}% CPU."));
        }

        var diskStutter = s.Where(x => x.Stutter && x.DiskActivePct > 95).ToList();
        if (diskStutter.Count >= 3 && (ctx.GameOnHdd || diskStutter.Count > stutters.Count * 0.5))
        {
            f.Add(new(FindingKind.DiskBottleneck, ctx.GameOnHdd ? 0.85 : 0.6,
                ctx.GameOnHdd ? "Oyun HDD'de: SSD'ye taşımak takılmaları azaltır." : "Disk %100 dolulukta takılmalar oluyor.",
                ctx.GameOnHdd ? "Game is on an HDD: moving it to an SSD reduces stutter." : "Stutters happen while the disk is 100% busy.",
                $"{diskStutter.Count} takılma disk aktifliği > %95 iken.", $"{diskStutter.Count} stutters with disk activity > 95%."));
        }

        if (ctx.DisplayHz <= 60 && stats.AvgFps > 65)
        {
            f.Add(new(FindingKind.RefreshMismatch, 0.7,
                "Monitör 60 Hz'de: yenileme hızını yükseltin (destekliyorsa).", "Display runs at 60 Hz: raise the refresh rate if supported.",
                $"Ortalama {stats.AvgFps:0} FPS ama ekran {ctx.DisplayHz} Hz.", $"Average {stats.AvgFps:0} FPS but the display is {ctx.DisplayHz} Hz.", "display.maxrefresh"));
        }
        else if (ctx.DisplayHz > 0 && Math.Abs(stats.AvgFps - ctx.DisplayHz) < 1.5 && stats.MaxFps < ctx.DisplayHz + 3)
        {
            f.Add(new(FindingKind.RefreshMismatch, 0.5,
                "FPS ekran yenileme hızına kilitli (V-Sync). Daha düşük gecikme için VRR + FPS sınırı kullanın.", "FPS is locked to refresh rate (V-Sync). Use VRR + an FPS cap for lower latency.",
                $"Ortalama {stats.AvgFps:0} FPS ≈ {ctx.DisplayHz} Hz.", $"Average {stats.AvgFps:0} FPS ≈ {ctx.DisplayHz} Hz."));
        }

        if (ctx.OnBattery || ctx.PowerSaverPlan)
        {
            f.Add(new(FindingKind.PowerPlan, 0.9,
                "Pilde veya güç tasarrufu planındasınız: şarja takın / güç planını değiştirin.", "On battery or power saver: plug in / change power plan.",
                ctx.OnBattery ? "Oturum pilde çalıştı." : "Güç tasarrufu planı etkindi.", ctx.OnBattery ? "Session ran on battery." : "Power saver plan was active.", "power.high"));
        }

        if (ctx.GpuDriverAgeDays > 180)
        {
            f.Add(new(FindingKind.OldDriver, 0.5,
                "Ekran kartı sürücüsü eski: güncelleyin.", "GPU driver is old: update it.",
                $"Sürücü {ctx.GpuDriverAgeDays} günlük.", $"Driver is {ctx.GpuDriverAgeDays} days old."));
        }

        return f.OrderByDescending(x => x.Confidence).ToList();
    }
}
