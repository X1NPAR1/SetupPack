using Microsoft.Win32;
using SetupPack.Core.Abstractions;

namespace SetupPack.Core.Platform;

/// <summary>Reads the service start type from the SCM registry key and changes it through sc.exe.</summary>
public sealed class WindowsServiceController : IServiceController
{
    private const string Root = @"SYSTEM\CurrentControlSet\Services\";

    public bool Exists(string serviceName)
    {
        using var key = Registry.LocalMachine.OpenSubKey(Root + serviceName);
        return key?.GetValue("Start") is not null;
    }

    public ServiceStartMode GetStartMode(string serviceName)
    {
        using var key = Registry.LocalMachine.OpenSubKey(Root + serviceName)
            ?? throw new InvalidOperationException($"Service {serviceName} not found");
        var start = (int)(key.GetValue("Start") ?? 3);
        var delayed = (int)(key.GetValue("DelayedAutostart") ?? 0);
        return start == 2 && delayed == 1 ? ServiceStartMode.AutomaticDelayed : (ServiceStartMode)start;
    }

    public void SetStartMode(string serviceName, ServiceStartMode mode)
    {
        var arg = mode switch
        {
            ServiceStartMode.Automatic => "auto",
            ServiceStartMode.AutomaticDelayed => "delayed-auto",
            ServiceStartMode.Manual => "demand",
            ServiceStartMode.Disabled => "disabled",
            ServiceStartMode.Boot => "boot",
            _ => "system",
        };
        var result = ProcessRunner.RunSync("sc.exe", $"config \"{serviceName}\" start= {arg}");
        if (!result.Success)
        {
            throw new InvalidOperationException($"sc config {serviceName} failed: {result.StdOut}{result.StdErr}");
        }
    }
}
