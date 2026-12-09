using Microsoft.Win32;
using SetupPack.Core.Abstractions;
using Kind = SetupPack.Core.Abstractions.RegistryValueKind;
using NativeKind = Microsoft.Win32.RegistryValueKind;

namespace SetupPack.Core.Platform;

public sealed class WindowsRegistry : IRegistry
{
    public RegistryValueSnapshot Read(string keyPath, string valueName)
    {
        using var key = Open(keyPath, writable: false, create: false);
        var value = key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (key is null || value is null)
        {
            return RegistryValueSnapshot.Missing;
        }

        return new RegistryValueSnapshot(true, value, FromNative(key.GetValueKind(valueName)));
    }

    public void Write(string keyPath, string valueName, object value, Kind kind)
    {
        using var key = Open(keyPath, writable: true, create: true)
            ?? throw new InvalidOperationException($"Cannot open {keyPath}");
        key.SetValue(valueName, Coerce(value, kind), ToNative(kind));
    }

    public void DeleteValue(string keyPath, string valueName)
    {
        using var key = Open(keyPath, writable: true, create: false);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    public static (RegistryHive Hive, string SubKey) Split(string keyPath)
    {
        var idx = keyPath.IndexOf('\\', StringComparison.Ordinal);
        var root = idx < 0 ? keyPath : keyPath[..idx];
        var sub = idx < 0 ? string.Empty : keyPath[(idx + 1)..];
        var hive = root.ToUpperInvariant() switch
        {
            "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
            "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
            "HKCR" or "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
            "HKU" or "HKEY_USERS" => RegistryHive.Users,
            _ => throw new ArgumentException($"Unknown hive in {keyPath}", nameof(keyPath)),
        };
        return (hive, sub);
    }

    internal static object Coerce(object value, Kind kind) => kind switch
    {
        Kind.DWord => unchecked((int)Convert.ToUInt32(Convert.ToInt64(value.ToString(), System.Globalization.CultureInfo.InvariantCulture) & 0xFFFFFFFF)),
        Kind.QWord => Convert.ToInt64(value.ToString(), System.Globalization.CultureInfo.InvariantCulture),
        Kind.MultiString when value is string s => s.Split(';'),
        Kind.Binary when value is string hex => Convert.FromHexString(hex),
        _ => value.ToString() ?? string.Empty,
    };

    private static RegistryKey? Open(string keyPath, bool writable, bool create)
    {
        var (hive, sub) = Split(keyPath);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        return create ? root.CreateSubKey(sub, writable) : root.OpenSubKey(sub, writable);
    }

    private static NativeKind ToNative(Kind kind) => kind switch
    {
        Kind.DWord => NativeKind.DWord,
        Kind.QWord => NativeKind.QWord,
        Kind.ExpandString => NativeKind.ExpandString,
        Kind.Binary => NativeKind.Binary,
        Kind.MultiString => NativeKind.MultiString,
        _ => NativeKind.String,
    };

    private static Kind FromNative(NativeKind kind) => kind switch
    {
        NativeKind.DWord => Kind.DWord,
        NativeKind.QWord => Kind.QWord,
        NativeKind.ExpandString => Kind.ExpandString,
        NativeKind.Binary => Kind.Binary,
        NativeKind.MultiString => Kind.MultiString,
        _ => Kind.String,
    };
}
