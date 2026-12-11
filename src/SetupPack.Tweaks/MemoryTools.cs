using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SetupPack.Tweaks;

public sealed record MemoryState(long FreeBytes, long StandbyBytes, long TotalBytes);

/// <summary>
/// Empties the standby list (cached file pages Windows keeps "just in case"). On some systems a full standby list makes
/// games stutter while Windows frees pages on demand. Uses NtSetSystemInformation(SystemMemoryListInformation,
/// MemoryPurgeStandbyList), the same call RAMMap and ISLC make; needs admin. No data is lost: the pages are a cache.
/// </summary>
public static class MemoryTools
{
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;

    /// <summary>
    /// Free and standby memory from the kernel's memory list counts (instant). Falls back to performance counters,
    /// which can take minutes to initialise on some PCs, only if the kernel query is refused.
    /// </summary>
    public static MemoryState Read()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        GlobalMemoryStatusEx(ref m);
        var info = new MemoryListInfo();
        var size = Marshal.SizeOf<MemoryListInfo>();
        var buf = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQuerySystemInformation(SystemMemoryListInformation, buf, size, out _) == 0)
            {
                info = Marshal.PtrToStructure<MemoryListInfo>(buf);
                var page = Environment.SystemPageSize;
                long standby = 0;
                for (var i = 0; i < 8; i++)
                {
                    standby += (long)info.PageCountByPriority[i];
                }

                return new MemoryState(((long)info.FreePageCount + (long)info.ZeroPageCount) * page, standby * page, (long)m.TotalPhys);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }

        // kernel query refused: available memory is free + standby, so report it all as free
        return new MemoryState((long)m.AvailPhys, 0, (long)m.TotalPhys);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryListInfo
    {
        public UIntPtr ZeroPageCount;
        public UIntPtr FreePageCount;
        public UIntPtr ModifiedPageCount;
        public UIntPtr ModifiedNoWritePageCount;
        public UIntPtr BadPageCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public UIntPtr[] PageCountByPriority;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public UIntPtr[] RepurposedPagesByPriority;
        public UIntPtr ModifiedPageCountPageFile;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr info, int length, out int returnLength);

    /// <summary>Returns true when Windows emptied the standby list (false without admin rights).</summary>
    public static bool PurgeStandby()
    {
        if (!EnablePrivilege("SeProfileSingleProcessPrivilege"))
        {
            return false;
        }

        var cmd = MemoryPurgeStandbyList;
        var h = GCHandle.Alloc(cmd, GCHandleType.Pinned);
        try
        {
            return NtSetSystemInformation(SystemMemoryListInformation, h.AddrOfPinnedObject(), sizeof(int)) == 0;
        }
        finally
        {
            h.Free();
        }
    }

    /// <summary>Purge decision for the automatic mode: only when free memory is low and there is standby memory to give back.</summary>
    public static bool ShouldPurge(MemoryState s, long thresholdBytes) => s.FreeBytes < thresholdBytes && s.StandbyBytes > thresholdBytes / 2;

    private static bool EnablePrivilege(string name)
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x20 | 0x8, out var token))
        {
            return false;
        }

        try
        {
            if (!LookupPrivilegeValue(null, name, out var luid))
            {
                return false;
            }

            var tp = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 2 };
            return AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges
    {
        public uint Count;
        public long Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int infoClass, IntPtr info, int length);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges state, uint len, IntPtr prev, IntPtr retLen);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx m);
}
