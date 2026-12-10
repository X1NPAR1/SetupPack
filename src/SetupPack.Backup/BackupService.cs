using System.Management;
using SetupPack.Core.Abstractions;

namespace SetupPack.Backup;

public sealed record BackupResult(bool Success, string Message, string? Path = null);

/// <summary>System restore points, .reg exports, driver export and installed-app export.</summary>
public sealed class BackupService(IProcessRunner runner, IRegistry registry)
{
    public static string BackupRoot => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SetupPack", "Backups");

    /// <summary>
    /// Creates a restore point. System Protection is enabled on the system drive when needed and the
    /// 24-hour creation limit is lifted through SystemRestorePointCreationFrequency.
    /// </summary>
    public async Task<BackupResult> CreateRestorePointAsync(string description, CancellationToken ct = default)
    {
        const string Key = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
        var previous = registry.Read(Key, "SystemRestorePointCreationFrequency");
        registry.Write(Key, "SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);
        try
        {
            var drive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
            await runner.RunAsync("powershell", $"-NoProfile -Command \"Enable-ComputerRestore -Drive '{drive}\\'\"", null, ct).ConfigureAwait(false);
            var result = await Task.Run(() => CreateViaWmi(description), ct).ConfigureAwait(false);
            return result == 0
                ? new BackupResult(true, "OK")
                : new BackupResult(false, $"SystemRestore.CreateRestorePoint returned {result}");
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return new BackupResult(false, ex.Message);
        }
        finally
        {
            if (previous.Exists)
            {
                registry.Write(Key, "SystemRestorePointCreationFrequency", previous.Value!, previous.Kind);
            }
            else
            {
                registry.DeleteValue(Key, "SystemRestorePointCreationFrequency");
            }
        }
    }

    public static List<(int Sequence, string Description, DateTime Created)> ListRestorePoints()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\default", "SELECT * FROM SystemRestore");
            return s.Get().Cast<ManagementObject>()
                .Select(o => (Convert.ToInt32(o["SequenceNumber"]), o["Description"]?.ToString() ?? string.Empty, ManagementDateTimeConverter.ToDateTime(o["CreationTime"].ToString())))
                .OrderByDescending(x => x.Item1).ToList();
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public async Task<BackupResult> ExportRegistryKeysAsync(IEnumerable<string> keys, string sessionId, CancellationToken ct = default)
    {
        var dir = System.IO.Path.Combine(BackupRoot, sessionId, "registry");
        Directory.CreateDirectory(dir);
        var n = 0;
        foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var file = System.IO.Path.Combine(dir, $"{n++:000}.reg");
            await runner.RunAsync("reg.exe", $"export \"{key}\" \"{file}\" /y", null, ct).ConfigureAwait(false);
        }

        return new BackupResult(true, $"{n} keys", dir);
    }

    public async Task<BackupResult> ExportDriversAsync(string sessionId, CancellationToken ct = default)
    {
        var dir = System.IO.Path.Combine(BackupRoot, sessionId, "drivers");
        Directory.CreateDirectory(dir);
        var r = await runner.RunAsync("pnputil.exe", $"/export-driver * \"{dir}\"", null, ct).ConfigureAwait(false);
        return new BackupResult(r.Success, r.Success ? "OK" : r.StdOut, dir);
    }

    public async Task<BackupResult> ExportAppListAsync(string sessionId, CancellationToken ct = default)
    {
        var dir = System.IO.Path.Combine(BackupRoot, sessionId);
        Directory.CreateDirectory(dir);
        var file = System.IO.Path.Combine(dir, "apps-winget.json");
        var r = await runner.RunAsync("winget", $"export -o \"{file}\" --accept-source-agreements --disable-interactivity", null, ct).ConfigureAwait(false);
        return new BackupResult(File.Exists(file), r.StdOut.Trim(), file);
    }

    private static int CreateViaWmi(string description)
    {
        using var cls = new ManagementClass(@"\\.\root\default", "SystemRestore", null);
        using var input = cls.GetMethodParameters("CreateRestorePoint");
        input["Description"] = description;
        input["RestorePointType"] = 12; // MODIFY_SETTINGS
        input["EventType"] = 100; // BEGIN_SYSTEM_CHANGE
        using var output = cls.InvokeMethod("CreateRestorePoint", input, null);
        return Convert.ToInt32(output["ReturnValue"]);
    }
}
