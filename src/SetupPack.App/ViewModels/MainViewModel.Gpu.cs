using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SetupPack.Performance;

namespace SetupPack.App.ViewModels;

/// <summary>Live GPU temperature, load, VRAM and fan on the FPS page, refreshed every 2 s while the page is open.</summary>
public partial class MainViewModel
{
    private DispatcherTimer? _gpuTimer;
    private Task? _gpuRead;

    [ObservableProperty]
    private string _gpuTempText = "—";

    [ObservableProperty]
    private string _gpuLoadText = "—";

    [ObservableProperty]
    private string _gpuVramText = "—";

    [ObservableProperty]
    private string _gpuFanText = "—";

    [ObservableProperty]
    private string _gpuSensorNote = string.Empty;

    private void StartGpuSensors()
    {
        _gpuTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _gpuTimer.Tick += async (_, _) =>
        {
            if (Page == "Performance")
            {
                await RefreshGpuAsync();
            }
        };
        _gpuTimer.Start();
    }

    /// <summary>Reads the sensors once; a call made while a read is running waits for that read instead of starting another.</summary>
    public Task RefreshGpuAsync() => _gpuRead is { IsCompleted: false } ? _gpuRead : _gpuRead = ReadGpuAsync();

    private async Task ReadGpuAsync()
    {
        var (r, load) = await Task.Run(() => (GpuSensors.Read(), SystemSampler.GpuUtilization()));
        GpuTempText = r.TempC > 0 ? $"{r.TempC:0} °C" : Loc.T("Gpu.NA");
        GpuLoadText = Loc.Pct(load);
        GpuVramText = r.VramTotalBytes > 0 ? $"{r.VramUsedBytes / 1073741824.0:0.0} / {r.VramTotalBytes / 1073741824.0:0} GB" : Loc.T("Gpu.NA");
        GpuFanText = r.FanRpm > 0 ? $"{r.FanRpm:0} rpm" : r.TempC > 0 ? Loc.T("Gpu.FanStopped") : Loc.T("Gpu.NA");
        GpuSensorNote = Loc.T(r.TempC > 0 ? "Gpu.Note" : "Gpu.NoteNoTemp");
    }
}
