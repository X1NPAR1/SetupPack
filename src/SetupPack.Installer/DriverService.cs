using System.Management;
using System.Text;
using System.Text.Json;
using SetupPack.Core.Abstractions;

namespace SetupPack.Installer;

public sealed record ProblemDevice(string Name, string DeviceId, string Class, int ErrorCode)
{
    /// <summary>Code 28 = no driver installed, 1/10/18/31/39/43 = driver broken or failed to start.</summary>
    public bool MissingDriver => ErrorCode == 28;

    public string Reason(string lang) => ErrorCode switch
    {
        28 => lang == "en" ? "No driver installed" : "Sürücü yüklü değil",
        22 => lang == "en" ? "Device disabled" : "Aygıt devre dışı",
        43 => lang == "en" ? "Device stopped (code 43)" : "Aygıt durdu (kod 43)",
        _ => lang == "en" ? $"Driver problem (code {ErrorCode})" : $"Sürücü sorunu (kod {ErrorCode})",
    };
}

public sealed record DriverUpdate(string UpdateId, string Title, string Manufacturer, string DriverClass, string Model, string Date, double SizeMb);

public sealed record GpuDriverAdvice(string Vendor, string AppId, string OfficialUrl, string Tr, string En);

/// <summary>
/// DriverPack-style driver handling, using only official sources: devices with problems come from
/// WMI, driver updates come from Windows Update (Microsoft-signed, WHQL), GPU vendor tools from winget.
/// </summary>
public sealed class DriverService(IProcessRunner runner)
{
    public static List<ProblemDevice> ProblemDevices()
    {
        var list = new List<ProblemDevice>();
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, DeviceID, PNPClass, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
            foreach (var o in s.Get().Cast<ManagementObject>())
            {
                var code = Convert.ToInt32(o["ConfigManagerErrorCode"]);
                if (code == 22 || code == 45)
                {
                    continue; // disabled by user / not connected: not a driver problem
                }

                list.Add(new ProblemDevice(o["Name"]?.ToString() ?? o["DeviceID"]?.ToString() ?? "?", o["DeviceID"]?.ToString() ?? string.Empty, o["PNPClass"]?.ToString() ?? "?", code));
            }
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
        }

        return list;
    }

    public static GpuDriverAdvice? AdviceFor(string vendor) => vendor switch
    {
        "NVIDIA" => new("NVIDIA", "nvidiaapp", "https://www.nvidia.com/drivers",
            "NVIDIA ekran kartı algılandı: NVIDIA App ile güncel Game Ready sürücüsü kurulur.", "NVIDIA GPU detected: NVIDIA App installs the latest Game Ready driver."),
        "AMD" => new("AMD", "amdadrenalin", "https://www.amd.com/support/download/drivers.html",
            "AMD ekran kartı algılandı: AMD Software Adrenalin ile güncel sürücü kurulur.", "AMD GPU detected: AMD Software Adrenalin installs the latest driver."),
        "Intel" => new("Intel", "intelarc", "https://www.intel.com/content/www/us/en/support/detect.html",
            "Intel grafik algılandı: Intel Driver & Support Assistant ile güncel sürücü kurulur.", "Intel graphics detected: Intel Driver & Support Assistant installs the latest driver."),
        _ => null,
    };

    private const string SearchScript = """
        $ErrorActionPreference='Stop'
        $s = New-Object -ComObject Microsoft.Update.Session
        $s.ClientApplicationID = 'SetupPack'
        $r = $s.CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver' and IsHidden=0")
        $out = foreach ($u in $r.Updates) { [pscustomobject]@{
          UpdateId = $u.Identity.UpdateID; Title = $u.Title; Manufacturer = "$($u.DriverManufacturer)";
          DriverClass = "$($u.DriverClass)"; Model = "$($u.DriverModel)";
          Date = $(if ($u.DriverVerDate) { $u.DriverVerDate.ToString('yyyy-MM-dd') } else { '' });
          SizeMb = [math]::Round($u.MaxDownloadSize / 1MB, 1) } }
        ConvertTo-Json -InputObject @($out) -Compress
        """;

    /// <summary>Searches Windows Update for applicable, not-installed driver updates (read-only).</summary>
    public async Task<List<DriverUpdate>> SearchWindowsUpdateAsync(CancellationToken ct = default)
    {
        var r = await runner.RunAsync("powershell", "-NoProfile -NonInteractive -EncodedCommand " + Encode(SearchScript), null, ct).ConfigureAwait(false);
        if (!r.Success)
        {
            throw new InvalidOperationException("Windows Update: " + r.StdErr.Trim());
        }

        return ParseUpdates(r.StdOut);
    }

    public static List<DriverUpdate> ParseUpdates(string json)
    {
        json = json.Trim();
        if (json.Length == 0)
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<DriverUpdate>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
    }

    /// <summary>Downloads and installs the given Windows Update driver updates. Requires elevation.</summary>
    public async Task<(int Installed, bool RebootRequired, string Log)> InstallWindowsUpdateAsync(IEnumerable<string> updateIds, CancellationToken ct = default)
    {
        var ids = string.Join(",", updateIds.Select(i => $"'{i.Replace("'", string.Empty, StringComparison.Ordinal)}'"));
        var script = $$"""
            $ErrorActionPreference='Stop'
            $want = @({{ids}})
            $s = New-Object -ComObject Microsoft.Update.Session
            $s.ClientApplicationID = 'SetupPack'
            $r = $s.CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver'")
            $c = New-Object -ComObject Microsoft.Update.UpdateColl
            foreach ($u in $r.Updates) { if ($want -contains $u.Identity.UpdateID) { [void]$c.Add($u) } }
            if ($c.Count -eq 0) { '0|False'; exit }
            $d = $s.CreateUpdateDownloader(); $d.Updates = $c; [void]$d.Download()
            $i = $s.CreateUpdateInstaller(); $i.Updates = $c; $res = $i.Install()
            $ok = 0; for ($k = 0; $k -lt $c.Count; $k++) { if ($res.GetUpdateResult($k).ResultCode -eq 2) { $ok++ } }
            "$ok|$($res.RebootRequired)"
            """;
        var r = await runner.RunAsync("powershell", "-NoProfile -NonInteractive -EncodedCommand " + Encode(script), null, ct).ConfigureAwait(false);
        var last = r.StdOut.Trim().Split('\n').LastOrDefault()?.Trim() ?? "0|False";
        var parts = last.Split('|');
        return (int.TryParse(parts[0], out var n) ? n : 0, parts.Length > 1 && parts[1].Equals("True", StringComparison.OrdinalIgnoreCase), r.StdOut + r.StdErr);
    }

    private static string Encode(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
}
