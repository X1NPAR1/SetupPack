using System.Runtime.InteropServices;

namespace SetupPack.Detection;

/// <summary>RtlGetVersion is not affected by app compatibility shims, unlike GetVersionEx.</summary>
internal static partial class NativeVersion
{
    public static bool TryGetBuild(out int build)
    {
        var info = new OsVersionInfoEx { Size = Marshal.SizeOf<OsVersionInfoEx>() };
        if (RtlGetVersion(ref info) == 0)
        {
            build = info.BuildNumber;
            return true;
        }

        build = 0;
        return false;
    }

    [DllImport("ntdll.dll")]
    private static extern int RtlGetVersion(ref OsVersionInfoEx info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OsVersionInfoEx
    {
        public int Size;
        public int MajorVersion;
        public int MinorVersion;
        public int BuildNumber;
        public int PlatformId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string CsdVersion;
        public ushort ServicePackMajor;
        public ushort ServicePackMinor;
        public ushort SuiteMask;
        public byte ProductType;
        public byte Reserved;
    }
}
