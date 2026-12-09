using SetupPack.Backup;
using SetupPack.Core.Abstractions;
using SetupPack.Core.Models;

namespace SetupPack.Tweaks;

public sealed record MachineContext(int Build, bool IsPro, bool IsLaptop);

public enum TweakOutcome
{
    Applied,
    AlreadyApplied,
    Incompatible,
    Failed,
    Reverted,
}

public sealed record PreviewLine(TweakDefinition Tweak, string Target, string Current, string New, bool AlreadyApplied);

public sealed record TweakResult(TweakDefinition Tweak, TweakOutcome Outcome, string Message, IReadOnlyList<PreviewLine> Changes);

/// <summary>
/// Applies tweaks with capture → journal → apply → verify per action. Revert replays the journal
/// newest-first and restores each captured previous state.
/// </summary>
public sealed class TweakEngine
{
    private readonly ChangeJournal _journal;
    private readonly Dictionary<TweakActionType, IActionHandler> _handlers;

    public TweakEngine(ChangeJournal journal, IRegistry registry, IServiceController services, IProcessRunner runner, IDisplay? display = null)
        : this(journal, new Dictionary<TweakActionType, IActionHandler>
        {
            [TweakActionType.Registry] = new RegistryHandler(registry),
            [TweakActionType.Service] = new ServiceHandler(services),
            [TweakActionType.PowerSetting] = new PowerSettingHandler(runner),
            [TweakActionType.PowerPlan] = new PowerPlanHandler(runner),
            [TweakActionType.Command] = new CommandHandler(runner),
            [TweakActionType.Dns] = new DnsHandler(runner),
            [TweakActionType.Display] = new DisplayHandler(display ?? new NoDisplay()),
        })
    {
    }

    public TweakEngine(ChangeJournal journal, Dictionary<TweakActionType, IActionHandler> handlers)
    {
        _journal = journal;
        _handlers = handlers;
    }

    public static string? Incompatibility(TweakDefinition t, MachineContext m)
    {
        if (m.Build < t.MinBuild || m.Build > t.MaxBuild)
        {
            return $"Build {m.Build} desteklenmiyor / not supported";
        }

        if (t.RequiresPro && !m.IsPro)
        {
            return "Pro/Enterprise gerekli / requires Pro";
        }

        if (t.DesktopOnly && m.IsLaptop)
        {
            return "Sadece masaüstü / desktop only";
        }

        return t.LaptopOnly && !m.IsLaptop ? "Sadece dizüstü / laptop only" : null;
    }

    public async Task<List<PreviewLine>> PreviewAsync(TweakDefinition t)
    {
        var lines = new List<PreviewLine>();
        foreach (var a in t.Actions)
        {
            var h = _handlers[a.Type];
            var current = await h.CaptureAsync(a).ConfigureAwait(false);
            var applied = await h.VerifyAsync(a).ConfigureAwait(false);
            lines.Add(new PreviewLine(t, h.Target(a), h.Display(a, current), NewText(a), applied));
        }

        return lines;
    }

    public async Task<TweakResult> ApplyAsync(TweakDefinition t, MachineContext m, string sessionId)
    {
        if (Incompatibility(t, m) is { } why)
        {
            return new TweakResult(t, TweakOutcome.Incompatible, why, []);
        }

        var changes = new List<PreviewLine>();
        var allAlready = true;
        long? pending = null;
        try
        {
            foreach (var a in t.Actions)
            {
                var h = _handlers[a.Type];
                if (await h.VerifyAsync(a).ConfigureAwait(false) && h.CanRevert(a))
                {
                    continue; // idempotent: nothing to change
                }

                allAlready = false;
                var previous = await h.CaptureAsync(a).ConfigureAwait(false);
                if (h.CanRevert(a))
                {
                    pending = _journal.Record(sessionId, t.Id, $"{a.Type}#{t.Actions.ToList().IndexOf(a)}", h.Target(a), previous, NewText(a));
                }

                await h.ApplyAsync(a).ConfigureAwait(false);
                if (!await h.VerifyAsync(a).ConfigureAwait(false))
                {
                    return new TweakResult(t, TweakOutcome.Failed, $"Doğrulama başarısız / verify failed: {h.Target(a)}", changes);
                }

                changes.Add(new PreviewLine(t, h.Target(a), h.Display(a, previous), NewText(a), false));
            }
        }
        catch (NotSupportedException ex) when (changes.Count == 0)
        {
            if (pending is { } id)
            {
                _journal.MarkReverted(id); // the hardware ignored the change: nothing to undo later
            }

            return new TweakResult(t, TweakOutcome.Incompatible, ex.Message, changes);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or IOException or System.Security.SecurityException or FormatException or NotSupportedException)
        {
            return new TweakResult(t, TweakOutcome.Failed, ex.Message, changes);
        }

        return new TweakResult(t, allAlready ? TweakOutcome.AlreadyApplied : TweakOutcome.Applied, "OK", changes);
    }

    /// <summary>Reverts journal entries (all, or for one tweak) newest-first.</summary>
    public async Task<List<TweakResult>> RevertAsync(IReadOnlyList<TweakDefinition> catalog, string? tweakId = null)
    {
        var results = new List<TweakResult>();
        foreach (var e in _journal.Active(tweakId))
        {
            var t = catalog.FirstOrDefault(x => x.Id == e.TweakId);
            var idx = int.Parse(e.ActionKind.Split('#')[1], System.Globalization.CultureInfo.InvariantCulture);
            if (t is null || idx >= t.Actions.Count)
            {
                continue;
            }

            var a = t.Actions[idx];
            try
            {
                await _handlers[a.Type].RestoreAsync(a, e.PreviousState).ConfigureAwait(false);
                _journal.MarkReverted(e.Id);
                results.Add(new TweakResult(t, TweakOutcome.Reverted, e.Target, []));
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or IOException or FormatException)
            {
                results.Add(new TweakResult(t, TweakOutcome.Failed, ex.Message, []));
            }
        }

        return results;
    }

    private static string NewText(TweakAction a) => a.Type switch
    {
        TweakActionType.Registry => a.Delete ? "(silinir / delete)" : a.ValueText,
        TweakActionType.Service => a.StartMode.ToString(),
        TweakActionType.PowerSetting => $"AC {a.Ac} / DC {a.Dc}",
        TweakActionType.PowerPlan => a.Plan!,
        TweakActionType.Dns => DnsHandler.ResolveServers(a.Servers!),
        TweakActionType.Display => a.Ac > 0 ? $"{a.Ac} Hz" : "max Hz",
        _ => "✓",
    };
}

/// <summary>Used when no display is supplied (tests, services): every display action fails cleanly.</summary>
internal sealed class NoDisplay : IDisplay
{
    public int CurrentHz => 0;

    public int MaxHz => 0;

    public bool SetHz(int hz) => false;
}

public static class DisplayTweaks
{
    /// <summary>Sets the primary display to its highest supported refresh rate (warning fix "display.maxrefresh").</summary>
    public static TweakDefinition MaxRefresh() => new()
    {
        Id = "display.maxrefresh",
        Category = "Display",
        Name = new Localized("Monitörü en yüksek yenileme hızına ayarla", "Set display to its highest refresh rate"),
        Description = new Localized("Windows bazen monitörü 60 Hz'de bırakır; desteklenen en yüksek Hz seçilir. Önceki değer geri alınabilir.", "Windows sometimes leaves the display at 60 Hz; the highest supported rate is selected. Revertible."),
        Risk = RiskLevel.Low,
        Actions = [new TweakAction { Type = TweakActionType.Display, Ac = 0 }],
    };
}
