using System.Runtime.InteropServices;

namespace SetupPack.Detection;

public sealed record HdrDisplay(string Name, bool Supported, bool Enabled, long AdapterLuid, uint TargetId);

/// <summary>
/// Reads and switches Windows HDR ("Use HDR" in Settings › Display) per monitor through the same DisplayConfig API
/// the Settings app uses (DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO / SET_ADVANCED_COLOR_STATE).
/// </summary>
public static class HdrControl
{
    private const uint QdcOnlyActivePaths = 2;
    private const int GetTargetName = 2;
    private const int GetAdvancedColorInfo = 9;
    private const int SetAdvancedColorState = 10;

    /// <summary>Win32 error of the last failed DisplayConfig call (0 = none), for the log.</summary>
    public static string LastError { get; private set; } = string.Empty;

    public static List<HdrDisplay> List()
    {
        LastError = string.Empty;
        var list = new List<HdrDisplay>();
        try
        {
            if (GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out var np, out var nm) is var e1 and not 0)
            {
                LastError = "sizes " + e1;
                return list;
            }

            var paths = new PathInfo[np];
            var modes = new ModeInfo[nm];
            if (QueryDisplayConfig(QdcOnlyActivePaths, ref np, paths, ref nm, modes, IntPtr.Zero) is var e2 and not 0)
            {
                LastError = "query " + e2;
                return list;
            }

            foreach (var p in paths.Take((int)np))
            {
                var luid = p.TargetAdapter;
                var id = p.TargetId;
                var info = new AdvancedColorInfo { Header = Header(GetAdvancedColorInfo, Marshal.SizeOf<AdvancedColorInfo>(), luid, id) };
                if (DisplayConfigGetDeviceInfo(ref info) is var e3 and not 0)
                {
                    LastError = $"color {e3} (paths {np})";
                    continue;
                }

                var name = new TargetName { Header = Header(GetTargetName, Marshal.SizeOf<TargetName>(), luid, id) };
                var friendly = DisplayConfigGetDeviceInfo(ref name) == 0 && name.FriendlyName.Length > 0 ? name.FriendlyName : $"Display {list.Count + 1}";
                list.Add(new HdrDisplay(friendly, (info.Value & 1) != 0 && (info.Value & 8) == 0, (info.Value & 2) != 0, luid, id));
            }
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
        }

        return list;
    }

    /// <summary>Turns HDR on or off for one monitor. Returns false when Windows refuses (e.g. not supported).</summary>
    public static bool Set(HdrDisplay d, bool enable)
    {
        var s = new SetAdvancedColor { Header = Header(SetAdvancedColorState, Marshal.SizeOf<SetAdvancedColor>(), d.AdapterLuid, d.TargetId), Value = enable ? 1u : 0u };
        return DisplayConfigSetDeviceInfo(ref s) == 0;
    }

    private static DeviceInfoHeader Header(int type, int size, long luid, uint id) => new() { Type = type, Size = (uint)size, AdapterId = luid, Id = id };

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct DeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public long AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct AdvancedColorInfo
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public uint ColorEncoding;
        public uint BitsPerColorChannel;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SetAdvancedColor
    {
        public DeviceInfoHeader Header;
        public uint Value;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct TargetName
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DevicePath;
    }

    /// <summary>DISPLAYCONFIG_PATH_INFO (72 bytes); only the target adapter and id are read.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct PathInfo
    {
        [FieldOffset(20)]
        public long TargetAdapter;
        [FieldOffset(28)]
        public uint TargetId;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct ModeInfo
    {
        public uint InfoType;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PathInfo[] paths, ref uint numModes, [Out] ModeInfo[] modes, IntPtr topologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref AdvancedColorInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetName info);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigSetDeviceInfo(ref SetAdvancedColor info);
}
