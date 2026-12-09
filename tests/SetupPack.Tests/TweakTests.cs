using System.Text.RegularExpressions;
using FluentAssertions;
using SetupPack.Backup;
using SetupPack.Core.Abstractions;
using SetupPack.Core.Models;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public sealed class FakeRegistry : IRegistry
{
    public Dictionary<string, (object Value, RegistryValueKind Kind)> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public RegistryValueSnapshot Read(string keyPath, string valueName) =>
        Values.TryGetValue($"{keyPath}|{valueName}", out var v) ? new RegistryValueSnapshot(true, v.Value, v.Kind) : RegistryValueSnapshot.Missing;

    public void Write(string keyPath, string valueName, object value, RegistryValueKind kind) =>
        Values[$"{keyPath}|{valueName}"] = (Core.Platform.WindowsRegistry.Coerce(value, kind), kind);

    public void DeleteValue(string keyPath, string valueName) => Values.Remove($"{keyPath}|{valueName}");
}

public sealed class FakeServices : IServiceController
{
    public Dictionary<string, ServiceStartMode> Modes { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DiagTrack"] = ServiceStartMode.Automatic,
        ["Fax"] = ServiceStartMode.Manual,
        ["MapsBroker"] = ServiceStartMode.AutomaticDelayed,
        ["WerSvc"] = ServiceStartMode.Manual,
    };

    public bool Exists(string serviceName) => Modes.ContainsKey(serviceName);

    public ServiceStartMode GetStartMode(string serviceName) => Modes[serviceName];

    public void SetStartMode(string serviceName, ServiceStartMode mode) => Modes[serviceName] = mode;
}

/// <summary>Simulates powercfg's per-setting AC/DC values and the active scheme.</summary>
public sealed partial class FakePowercfg : IProcessRunner
{
    public Dictionary<string, (int Ac, int Dc)> Settings { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string Active { get; set; } = "381b4222-f694-41f0-9685-ff5bb260df2e";

    public List<string> Plans { get; } = ["381b4222-f694-41f0-9685-ff5bb260df2e (Balanced)", "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c (High performance)"];

    public Task<ProcessResult> RunAsync(string fileName, string arguments, Action<string>? onOutput = null, CancellationToken cancellationToken = default)
    {
        var a = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string Ok(string s) => s;
        var output = a[0] switch
        {
            "/qh" => Query(a[2], a[3]),
            "/setacvalueindex" => Set(a[2], a[3], ac: int.Parse(a[4])),
            "/setdcvalueindex" => Set(a[2], a[3], dc: int.Parse(a[4])),
            "/setactive" when a[1] != "SCHEME_CURRENT" => Ok(Active = a[1]),
            "/getactivescheme" => $"Power Scheme GUID: {Active}  (x)",
            "/list" => string.Join("\n", Plans.Select(p => "Power Scheme GUID: " + p)),
            "/duplicatescheme" => Duplicate(),
            _ => string.Empty,
        };
        return Task.FromResult(new ProcessResult(0, output, string.Empty));
    }

    private string Duplicate()
    {
        const string g = "11111111-2222-3333-4444-555555555555";
        Plans.Add($"{g} (Ultimate Performance)");
        return $"Power Scheme GUID: {g}  (Ultimate Performance)";
    }

    private string Query(string sub, string setting)
    {
        var (ac, dc) = Settings.TryGetValue($"{sub}/{setting}", out var v) ? v : (5, 5);
        return $"  Power Setting GUID: x\n    Minimum Possible Setting: 0x00000000\n    Maximum Possible Setting: 0x00000064\n    Current AC Power Setting Index: 0x{ac:x8}\n    Current DC Power Setting Index: 0x{dc:x8}\n";
    }

    private string Set(string sub, string setting, int? ac = null, int? dc = null)
    {
        var (oa, od) = Settings.TryGetValue($"{sub}/{setting}", out var v) ? v : (5, 5);
        Settings[$"{sub}/{setting}"] = (ac ?? oa, dc ?? od);
        return string.Empty;
    }
}

public class TweakTests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
    private readonly ChangeJournal _journal;
    private readonly FakeRegistry _reg = new();
    private readonly FakeServices _svc = new();
    private readonly FakePowercfg _power = new();
    private readonly TweakEngine _engine;
    private readonly TweakCatalog _catalog = TweakCatalog.Load(Path.Combine(InstallerTests.CatalogDir, "tweaks.json"));

    public TweakTests()
    {
        _journal = new ChangeJournal(_db);
        _engine = new TweakEngine(_journal, _reg, _svc, _power);
        _reg.Write(@"HKCU\Control Panel\Mouse", "MouseSpeed", "1", RegistryValueKind.String);
        _reg.Write(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 20, RegistryValueKind.DWord);
        _reg.Write(@"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2, RegistryValueKind.DWord);
    }

    private static readonly MachineContext Desktop = new(22631, true, false);

    private IEnumerable<TweakDefinition> SimulatedTweaks => _catalog.Tweaks
        .Where(t => t.Actions.All(a => a.Type is TweakActionType.Registry or TweakActionType.Service or TweakActionType.PowerSetting or TweakActionType.PowerPlan));

    [Fact]
    public void Catalog_is_valid()
    {
        _catalog.Tweaks.Select(t => t.Id).Should().OnlyHaveUniqueItems();
        _catalog.Tweaks.Should().HaveCountGreaterThan(30);
        _catalog.Tweaks.Should().OnlyContain(t => t.Actions.Count > 0 && t.Name.Tr.Length > 0 && t.Name.En.Length > 0 && t.Description.Tr.Length > 20);
        _catalog.Tweaks.Where(t => t.Risk == RiskLevel.High).Should().OnlyContain(t => t.Expert, "high risk tweaks must be expert-only");
        _catalog.Tweaks.SelectMany(t => t.Profiles).Distinct().Should().BeSubsetOf(_catalog.Profiles.Select(p => p.Id));
        _catalog.ForProfile("performance", expert: false).Should().NotContain(t => t.Expert);
        var all = string.Join(" ", _catalog.Tweaks.SelectMany(t => t.Actions).Select(a => $"{a.Path} {a.Name} {a.Service} {a.Apply}"));
        all.Should().NotContainAny("WinDefend", "wuauserv\" -startMode", "DisableAntiSpyware", "DisableRealtimeMonitoring", "NoAutoUpdate");
    }

    [Fact]
    public async Task Every_simulated_tweak_round_trips_to_original_state()
    {
        var beforeReg = new Dictionary<string, (object, RegistryValueKind)>(_reg.Values);
        var beforeSvc = new Dictionary<string, ServiceStartMode>(_svc.Modes);
        var beforeActive = _power.Active;
        var tweaks = SimulatedTweaks.ToList();
        tweaks.Should().HaveCountGreaterThan(25);

        foreach (var t in tweaks)
        {
            var r = await _engine.ApplyAsync(t, Desktop with { IsLaptop = t.LaptopOnly }, "s1");
            r.Outcome.Should().BeOneOf([TweakOutcome.Applied, TweakOutcome.AlreadyApplied], t.Id + ": " + r.Message);
        }

        var reverted = await _engine.RevertAsync(_catalog.Tweaks);
        reverted.Should().OnlyContain(r => r.Outcome == TweakOutcome.Reverted);
        _journal.Active().Should().BeEmpty();

        _reg.Values.Keys.Should().BeEquivalentTo(beforeReg.Keys);
        foreach (var (k, v) in beforeReg)
        {
            _reg.Values[k].Should().Be(v, k);
        }

        _svc.Modes.Should().BeEquivalentTo(beforeSvc);
        _power.Active.Should().Be(beforeActive);
        _power.Settings.Values.Should().OnlyContain(v => v.Ac == 5 && v.Dc == 5);
    }

    [Fact]
    public async Task Applying_twice_is_idempotent()
    {
        var t = _catalog.Tweaks.Single(x => x.Id == "game.dvr");
        (await _engine.ApplyAsync(t, Desktop, "s")).Outcome.Should().Be(TweakOutcome.Applied);
        (await _engine.ApplyAsync(t, Desktop, "s")).Outcome.Should().Be(TweakOutcome.AlreadyApplied);
        _journal.Active().Should().HaveCount(2, "second apply must not journal again");
    }

    [Fact]
    public async Task Incompatible_tweaks_are_skipped()
    {
        var widgets = _catalog.Tweaks.Single(x => x.Id == "privacy.widgets");
        (await _engine.ApplyAsync(widgets, new MachineContext(19045, true, false), "s")).Outcome.Should().Be(TweakOutcome.Incompatible);
        var ultimate = _catalog.Tweaks.Single(x => x.Id == "power.ultimate");
        (await _engine.ApplyAsync(ultimate, new MachineContext(22631, true, true), "s")).Outcome.Should().Be(TweakOutcome.Incompatible);
        _journal.Active().Should().BeEmpty();
    }

    [Fact]
    public async Task Ultimate_plan_is_created_once_and_reverted()
    {
        var t = _catalog.Tweaks.Single(x => x.Id == "power.ultimate");
        (await _engine.ApplyAsync(t, Desktop, "s")).Outcome.Should().Be(TweakOutcome.Applied);
        _power.Active.Should().Be("11111111-2222-3333-4444-555555555555");
        _power.Plans.Should().HaveCount(3);
        await _engine.RevertAsync(_catalog.Tweaks, "power.ultimate");
        _power.Active.Should().Be("381b4222-f694-41f0-9685-ff5bb260df2e");
    }

    [Fact]
    public async Task Preview_shows_current_and_new_values()
    {
        var t = _catalog.Tweaks.Single(x => x.Id == "input.mouseaccel");
        var lines = await _engine.PreviewAsync(t);
        lines.Should().HaveCount(3);
        lines[0].Current.Should().Be("1");
        lines[0].New.Should().Be("0");
        lines[1].Current.Should().Be("(yok)");
    }

    [Fact]
    public void Powercfg_parser_reads_last_two_values_in_any_language()
    {
        const string tr = "    Geçerli AC Güç Ayarı Dizini: 0x00000064\n    Geçerli DC Güç Ayarı Dizini: 0x00000005\n";
        PowerSettingHandler.ParseQuery("Olası En Düşük Ayar: 0x00000000\n" + tr).Should().Be((100, 5));
    }

    [Fact]
    public void Dns_presets()
    {
        DnsHandler.ResolveServers("cloudflare").Should().Be("1.1.1.1,1.0.0.1");
        DnsHandler.ResolveServers("8.8.8.8").Should().Be("8.8.8.8");
    }

    public void Dispose()
    {
        _journal.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(_db);
        GC.SuppressFinalize(this);
    }
}
