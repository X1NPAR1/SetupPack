namespace SetupPack.Core.Abstractions;

/// <summary>Registry access behind an interface so tweaks can be unit tested.</summary>
public interface IRegistry
{
    /// <summary>Reads a value. Path like "HKLM\SOFTWARE\...".</summary>
    RegistryValueSnapshot Read(string keyPath, string valueName);

    void Write(string keyPath, string valueName, object value, RegistryValueKind kind);

    void DeleteValue(string keyPath, string valueName);
}

public enum RegistryValueKind
{
    String,
    DWord,
    QWord,
    ExpandString,
    Binary,
    MultiString,
}

public sealed record RegistryValueSnapshot(bool Exists, object? Value, RegistryValueKind Kind)
{
    public static RegistryValueSnapshot Missing { get; } = new(false, null, RegistryValueKind.DWord);

    public string Display => Exists ? Value switch
    {
        byte[] b => Convert.ToHexString(b),
        string[] s => string.Join(";", s),
        _ => Value?.ToString() ?? string.Empty,
    } : "(yok / not set)";
}
