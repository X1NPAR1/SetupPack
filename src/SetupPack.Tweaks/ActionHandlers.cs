using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SetupPack.Core.Abstractions;
using SetupPack.Core.Models;

namespace SetupPack.Tweaks;

/// <summary>Captures, applies, verifies and restores one kind of <see cref="TweakAction"/>.</summary>
public interface IActionHandler
{
    string Describe(TweakAction a);

    Task<string> CaptureAsync(TweakAction a);

    Task ApplyAsync(TweakAction a);

    Task<bool> VerifyAsync(TweakAction a);

    Task RestoreAsync(TweakAction a, string previous);

    string Display(TweakAction a, string state);

    string Target(TweakAction a);

    bool CanRevert(TweakAction a) => true;
}

public sealed class RegistryHandler(IRegistry registry) : IActionHandler
{
    private sealed record Snap(bool Exists, string? Value, RegistryValueKind Kind);

    public string Describe(TweakAction a) => $@"{a.Path}\{a.Name}";

    public string Target(TweakAction a) => Describe(a);

    public Task<string> CaptureAsync(TweakAction a)
    {
        var s = registry.Read(a.Path!, a.Name!);
        var value = s.Value switch
        {
            null => null,
            byte[] b => Convert.ToHexString(b),
            string[] m => string.Join(";", m),
            int i => unchecked((uint)i).ToString(CultureInfo.InvariantCulture),
            _ => Convert.ToString(s.Value, CultureInfo.InvariantCulture),
        };
        return Task.FromResult(JsonSerializer.Serialize(new Snap(s.Exists, value, s.Kind)));
    }

    public Task ApplyAsync(TweakAction a)
    {
        if (a.Delete)
        {
            registry.DeleteValue(a.Path!, a.Name!);
        }
        else
        {
            registry.Write(a.Path!, a.Name!, a.ValueText, a.Kind);
        }

        return Task.CompletedTask;
    }

    public Task<bool> VerifyAsync(TweakAction a)
    {
        var s = registry.Read(a.Path!, a.Name!);
        if (a.Delete)
        {
            return Task.FromResult(!s.Exists);
        }

        var ok = s.Exists && Normalize(s.Value, a.Kind) == Normalize(a.ValueText, a.Kind);
        return Task.FromResult(ok);
    }

    public Task RestoreAsync(TweakAction a, string previous)
    {
        var snap = JsonSerializer.Deserialize<Snap>(previous)!;
        if (!snap.Exists)
        {
            registry.DeleteValue(a.Path!, a.Name!);
        }
        else
        {
            registry.Write(a.Path!, a.Name!, snap.Value ?? string.Empty, snap.Kind);
        }

        return Task.CompletedTask;
    }

    public string Display(TweakAction a, string state)
    {
        if (state.StartsWith('{'))
        {
            var snap = JsonSerializer.Deserialize<Snap>(state)!;
            return snap.Exists ? snap.Value ?? string.Empty : "(yok)";
        }

        return state;
    }

    private static string Normalize(object? v, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.DWord => unchecked((uint)Convert.ToInt64(v is int i ? (uint)i : Convert.ToInt64(Convert.ToString(v, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture))).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.Binary when v is byte[] b => Convert.ToHexString(b),
        RegistryValueKind.MultiString when v is string[] m => string.Join(";", m),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty,
    };
}

public sealed class ServiceHandler(IServiceController services) : IActionHandler
{
    public string Describe(TweakAction a) => $"Service {a.Service} → {a.StartMode}";

    public string Target(TweakAction a) => a.Service!;

    public Task<string> CaptureAsync(TweakAction a) =>
        Task.FromResult(services.Exists(a.Service!) ? services.GetStartMode(a.Service!).ToString() : "Missing");

    public Task ApplyAsync(TweakAction a)
    {
        if (services.Exists(a.Service!))
        {
            services.SetStartMode(a.Service!, a.StartMode);
        }

        return Task.CompletedTask;
    }

    public Task<bool> VerifyAsync(TweakAction a) =>
        Task.FromResult(!services.Exists(a.Service!) || services.GetStartMode(a.Service!) == a.StartMode);

    public Task RestoreAsync(TweakAction a, string previous)
    {
        if (previous != "Missing" && services.Exists(a.Service!))
        {
            services.SetStartMode(a.Service!, Enum.Parse<ServiceStartMode>(previous));
        }

        return Task.CompletedTask;
    }

    public string Display(TweakAction a, string state) => state;
}

public sealed partial class PowerSettingHandler(IProcessRunner runner) : IActionHandler
{
    public string Describe(TweakAction a) => $"powercfg {a.Subgroup}/{a.Setting} AC={a.Ac} DC={a.Dc}";

    public string Target(TweakAction a) => $"{a.Subgroup}/{a.Setting}";

    public async Task<string> CaptureAsync(TweakAction a)
    {
        var (ac, dc) = await ReadAsync(a).ConfigureAwait(false);
        return $"{ac},{dc}";
    }

    public async Task ApplyAsync(TweakAction a) => await WriteAsync(a, a.Ac, a.Dc).ConfigureAwait(false);

    public async Task<bool> VerifyAsync(TweakAction a)
    {
        var (ac, dc) = await ReadAsync(a).ConfigureAwait(false);
        return ac == a.Ac && dc == a.Dc;
    }

    public async Task RestoreAsync(TweakAction a, string previous)
    {
        var p = previous.Split(',');
        await WriteAsync(a, int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture)).ConfigureAwait(false);
    }

    public string Display(TweakAction a, string state) => $"AC {state.Replace(",", " / DC ", StringComparison.Ordinal)}";

    /// <summary>The last two hex values in powercfg /q output are the current AC and DC index (language independent).</summary>
    public static (int Ac, int Dc) ParseQuery(string output)
    {
        var values = HexRegex().Matches(output).Select(m => int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToList();
        if (values.Count < 2)
        {
            // The setting does not exist on this hardware/edition (e.g. core parking on some VMs).
            throw new NotSupportedException("Power setting not available on this system");
        }

        return (values[^2], values[^1]);
    }

    private async Task<(int, int)> ReadAsync(TweakAction a)
    {
        var r = await runner.RunAsync("powercfg", $"/qh SCHEME_CURRENT {a.Subgroup} {a.Setting}").ConfigureAwait(false);
        return ParseQuery(r.StdOut);
    }

    private async Task WriteAsync(TweakAction a, int ac, int dc)
    {
        await runner.RunAsync("powercfg", $"/setacvalueindex SCHEME_CURRENT {a.Subgroup} {a.Setting} {ac}").ConfigureAwait(false);
        await runner.RunAsync("powercfg", $"/setdcvalueindex SCHEME_CURRENT {a.Subgroup} {a.Setting} {dc}").ConfigureAwait(false);
        await runner.RunAsync("powercfg", "/setactive SCHEME_CURRENT").ConfigureAwait(false);
    }

    [GeneratedRegex(@":\s*0x([0-9a-fA-F]+)\s*$", RegexOptions.Multiline)]
    private static partial Regex HexRegex();
}

public sealed partial class PowerPlanHandler(IProcessRunner runner) : IActionHandler
{
    public const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    public const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    public string Describe(TweakAction a) => $"Power plan → {a.Plan}";

    public string Target(TweakAction a) => "active power plan";

    public async Task<string> CaptureAsync(TweakAction a) => await ActiveAsync().ConfigureAwait(false);

    public async Task ApplyAsync(TweakAction a)
    {
        var guid = await ResolveAsync(a.Plan!).ConfigureAwait(false);
        await runner.RunAsync("powercfg", $"/setactive {guid}").ConfigureAwait(false);
    }

    public async Task<bool> VerifyAsync(TweakAction a)
    {
        var active = await ActiveAsync().ConfigureAwait(false);
        var list = await runner.RunAsync("powercfg", "/list").ConfigureAwait(false);
        return a.Plan switch
        {
            "ultimate" => NameOf(list.StdOut, active).Length > 0 && (active == Ultimate || await IsDuplicateOfAsync(active, list.StdOut).ConfigureAwait(false)),
            _ => active.Equals(await ResolveAsync(a.Plan!).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase),
        };
    }

    public async Task RestoreAsync(TweakAction a, string previous) =>
        await runner.RunAsync("powercfg", $"/setactive {previous}").ConfigureAwait(false);

    public string Display(TweakAction a, string state) => state;

    public static string ParseGuid(string text) => GuidRegex().Match(text) is { Success: true } m ? m.Value.ToLowerInvariant() : string.Empty;

    private async Task<string> ActiveAsync() =>
        ParseGuid((await runner.RunAsync("powercfg", "/getactivescheme").ConfigureAwait(false)).StdOut);

    /// <summary>Ultimate Performance is hidden on many editions; duplicate it once and reuse the copy.</summary>
    private async Task<string> ResolveAsync(string plan)
    {
        switch (plan)
        {
            case "high":
                return High;
            case "balanced":
                return Balanced;
            case "ultimate":
                var list = (await runner.RunAsync("powercfg", "/list").ConfigureAwait(false)).StdOut;
                foreach (Match m in GuidRegex().Matches(list))
                {
                    var g = m.Value.ToLowerInvariant();
                    if (g == Ultimate || await IsDuplicateOfAsync(g, list).ConfigureAwait(false))
                    {
                        return g;
                    }
                }

                var dup = await runner.RunAsync("powercfg", $"/duplicatescheme {Ultimate}").ConfigureAwait(false);
                return ParseGuid(dup.StdOut);
            default:
                return plan;
        }
    }

    private static Task<bool> IsDuplicateOfAsync(string guid, string list)
    {
        var name = NameOf(list, guid);
        return Task.FromResult(name.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) || name.Contains("Nihai", StringComparison.OrdinalIgnoreCase));
    }

    private static string NameOf(string list, string guid)
    {
        var line = list.Split('\n').FirstOrDefault(l => l.Contains(guid, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        var m = Regex.Match(line, @"\(([^)]+)\)");
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();
}

/// <summary>Runs explicit PowerShell snippets. Only snippets from the signed catalog are executed.</summary>
public sealed class CommandHandler(IProcessRunner runner) : IActionHandler
{
    public string Describe(TweakAction a) => a.Apply ?? string.Empty;

    public string Target(TweakAction a) => a.Apply ?? string.Empty;

    public bool CanRevert(TweakAction a) => a.Revert is not null;

    public async Task<string> CaptureAsync(TweakAction a)
    {
        if (a.Check is not null && !(await PsAsync(a.Check).ConfigureAwait(false)).Trim().Equals("True", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("Not available on this hardware");
        }

        return a.Verify is null ? string.Empty : (await PsAsync(a.Verify).ConfigureAwait(false)).Trim();
    }

    /// <summary>A script may print SETUPPACK_UNSUPPORTED when the hardware ignored the change.</summary>
    public async Task ApplyAsync(TweakAction a)
    {
        if ((await PsAsync(a.Apply!).ConfigureAwait(false)).Contains("SETUPPACK_UNSUPPORTED", StringComparison.Ordinal))
        {
            throw new NotSupportedException("Not supported by this hardware");
        }
    }

    public async Task<bool> VerifyAsync(TweakAction a) =>
        a.Verify is null || (await PsAsync(a.Verify).ConfigureAwait(false)).Trim().Equals("True", StringComparison.OrdinalIgnoreCase);

    public async Task RestoreAsync(TweakAction a, string previous)
    {
        if (a.Revert is not null)
        {
            await PsAsync(a.Revert).ConfigureAwait(false);
        }
    }

    public string Display(TweakAction a, string state) => state;

    private async Task<string> PsAsync(string script)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes("$ProgressPreference='SilentlyContinue';" + script));
        var r = await runner.RunAsync("powershell", $"-NoProfile -NonInteractive -EncodedCommand {encoded}").ConfigureAwait(false);
        return r.StdOut;
    }
}

/// <summary>Primary display refresh rate. Ac = target Hz, 0 = highest supported. Previous Hz is journaled.</summary>
public sealed class DisplayHandler(IDisplay display) : IActionHandler
{
    public string Describe(TweakAction a) => $"Refresh rate → {Target(a)}";

    public string Target(TweakAction a) => "primary display refresh rate";

    public Task<string> CaptureAsync(TweakAction a) => Task.FromResult(display.CurrentHz.ToString(CultureInfo.InvariantCulture));

    public Task ApplyAsync(TweakAction a)
    {
        var hz = a.Ac > 0 ? a.Ac : display.MaxHz;
        if (!display.SetHz(hz))
        {
            throw new InvalidOperationException($"Display rejected {hz} Hz");
        }

        return Task.CompletedTask;
    }

    public Task<bool> VerifyAsync(TweakAction a)
    {
        var target = a.Ac > 0 ? a.Ac : display.MaxHz;
        return Task.FromResult(target > 0 && display.CurrentHz == target);
    }

    public Task RestoreAsync(TweakAction a, string previous)
    {
        display.SetHz(int.Parse(previous, CultureInfo.InvariantCulture));
        return Task.CompletedTask;
    }

    public string Display(TweakAction a, string state) => state + " Hz";
}

/// <summary>Sets IPv4 DNS servers on all connected physical adapters and restores the previous per-adapter config.</summary>
public sealed class DnsHandler(IProcessRunner runner) : IActionHandler
{
    public static string ResolveServers(string servers) => servers.ToLowerInvariant() switch
    {
        "cloudflare" => "1.1.1.1,1.0.0.1",
        "google" => "8.8.8.8,8.8.4.4",
        "quad9" => "9.9.9.9,149.112.112.112",
        _ => servers,
    };

    public string Describe(TweakAction a) => $"DNS → {ResolveServers(a.Servers!)}";

    public string Target(TweakAction a) => "DNS (IPv4)";

    /// <summary>Connected physical adapters that actually have an IPv4 DNS client (VPN/virtual NICs without one are skipped).</summary>
    private const string Adapters =
        "Get-NetAdapter -Physical | ? Status -eq 'Up' | ? { Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -EA SilentlyContinue }";

    public async Task<string> CaptureAsync(TweakAction a)
    {
        var state = (await PsAsync(
            Adapters + " | % { " +
            "$key = 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\' + $_.InterfaceGuid; " +
            "$static = (Get-ItemProperty $key -Name NameServer -EA SilentlyContinue).NameServer; " +
            "\"$($_.ifIndex)=$static\" }").ConfigureAwait(false)).Trim().Replace("\r\n", "|", StringComparison.Ordinal);
        return state.Length == 0 ? throw new NotSupportedException("No network adapter with IPv4 DNS") : state;
    }

    public async Task ApplyAsync(TweakAction a) => await PsAsync(
        $"{Adapters} | % {{ Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('{ResolveServers(a.Servers!).Replace(",", "','", StringComparison.Ordinal)}') }}").ConfigureAwait(false);

    public async Task<bool> VerifyAsync(TweakAction a)
    {
        var first = ResolveServers(a.Servers!).Split(',')[0];
        var r = (await PsAsync($"({Adapters} | % {{ (Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4).ServerAddresses[0] }}) -join ','").ConfigureAwait(false)).Trim();
        return r.Length > 0 && r.Split(',').All(s => s == first);
    }

    public async Task RestoreAsync(TweakAction a, string previous)
    {
        foreach (var part in previous.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            var servers = kv.Length > 1 ? kv[1].Trim() : string.Empty;
            var cmd = string.IsNullOrEmpty(servers)
                ? $"Set-DnsClientServerAddress -InterfaceIndex {kv[0]} -ResetServerAddresses"
                : $"Set-DnsClientServerAddress -InterfaceIndex {kv[0]} -ServerAddresses ('{servers.Replace(",", "','", StringComparison.Ordinal).Replace(" ", "','", StringComparison.Ordinal)}')";
            await PsAsync(cmd).ConfigureAwait(false);
        }
    }

    public string Display(TweakAction a, string state) => string.IsNullOrWhiteSpace(state.Split('=').LastOrDefault()) ? "DHCP (otomatik)" : state;

    private async Task<string> PsAsync(string script)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        return (await runner.RunAsync("powershell", $"-NoProfile -NonInteractive -EncodedCommand {encoded}").ConfigureAwait(false)).StdOut;
    }
}
