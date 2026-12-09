namespace SetupPack.Core.Models;

public enum RiskLevel
{
    Low,
    Medium,
    High,
}

/// <summary>Turkish/English text pair used by catalog entries.</summary>
public sealed record Localized(string Tr, string En)
{
    public static string Language { get; set; } = "tr";

    public string Text => Language == "en" ? En : Tr;

    public override string ToString() => Text;
}
