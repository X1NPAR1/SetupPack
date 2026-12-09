using System.Text.Json;
using SetupPack.Core.Abstractions;
using SetupPack.Core.Models;

namespace SetupPack.Tweaks;

/// <summary>Enable/disable a start-up program through Explorer\StartupApproved (journaled, revertible).</summary>
public static class StartupTweaks
{
    public static string StateHex(bool enabled) => (enabled ? "02" : "03") + new string('0', 22);

    public static TweakDefinition Build(string name, string approvedKey, string approvedValue, bool enable) => new()
    {
        Id = $"startup:{(enable ? "on" : "off")}:{approvedKey.ToLowerInvariant()}|{approvedValue.ToLowerInvariant()}",
        Category = "Startup",
        Name = new Localized($"Başlangıç: {name} {(enable ? "açık" : "kapalı")}", $"Startup: {name} {(enable ? "on" : "off")}"),
        Description = new Localized("Windows açılışında otomatik başlama durumu.", "Whether the program starts with Windows."),
        Risk = RiskLevel.Low,
        Actions =
        [
            new TweakAction
            {
                Type = TweakActionType.Registry,
                Path = approvedKey,
                Name = approvedValue,
                Value = JsonSerializer.SerializeToElement(StateHex(enable)),
                Kind = RegistryValueKind.Binary,
            },
        ],
    };
}
