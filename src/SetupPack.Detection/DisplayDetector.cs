using System.Runtime.InteropServices;

namespace SetupPack.Detection;

/// <summary>Primary display through EnumDisplaySettings / ChangeDisplaySettings.</summary>
public sealed class WindowsDisplay : SetupPack.Core.Abstractions.IDisplay
{
    public int CurrentHz => DisplayDetector.Detect().FirstOrDefault()?.CurrentHz ?? 0;

    public int MaxHz => DisplayDetector.Detect().FirstOrDefault()?.MaxHz ?? 0;

    public bool SetHz(int hz) => DisplayDetector.SetPrimaryRefresh(hz);
}

/// <summary>Enumerates attached displays with current and maximum refresh rate at the current resolution.</summary>
public static class DisplayDetector
{
    private const int EnumCurrentSettings = -1;
    private const int AttachedToDesktop = 0x1;

    public static List<DisplayInfo> Detect()
    {
        var result = new List<DisplayInfo>();
        var device = new DisplayDevice { Cb = Marshal.SizeOf<DisplayDevice>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref device, 0); i++)
        {
            if ((device.StateFlags & AttachedToDesktop) != 0)
            {
                var current = NewMode();
                if (EnumDisplaySettings(device.DeviceName, EnumCurrentSettings, ref current))
                {
                    var max = current.DisplayFrequency;
                    var mode = NewMode();
                    for (var m = 0; EnumDisplaySettings(device.DeviceName, m, ref mode); m++)
                    {
                        if (mode.PelsWidth == current.PelsWidth && mode.PelsHeight == current.PelsHeight)
                        {
                            max = Math.Max(max, mode.DisplayFrequency);
                        }
                    }

                    var monitor = new DisplayDevice { Cb = Marshal.SizeOf<DisplayDevice>() };
                    var name = EnumDisplayDevices(device.DeviceName, 0, ref monitor, 0) ? monitor.DeviceString : device.DeviceString;
                    result.Add(new DisplayInfo(name, current.PelsWidth, current.PelsHeight, current.DisplayFrequency, max));
                }
            }

            device = new DisplayDevice { Cb = Marshal.SizeOf<DisplayDevice>() };
        }

        return result;
    }

    /// <summary>Sets the refresh rate of the primary display. Returns true on success.</summary>
    public static bool SetPrimaryRefresh(int hz)
    {
        var mode = NewMode();
        if (!EnumDisplaySettings(null, EnumCurrentSettings, ref mode))
        {
            return false;
        }

        mode.DisplayFrequency = hz;
        mode.Fields = 0x400000; // DM_DISPLAYFREQUENCY
        return ChangeDisplaySettings(ref mode, 0x1) == 0; // CDS_UPDATEREGISTRY
    }

    private static DevMode NewMode() => new() { Size = (short)Marshal.SizeOf<DevMode>() };

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? device, uint devNum, ref DisplayDevice displayDevice, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DevMode devMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettings(ref DevMode devMode, int flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public short SpecVersion;
        public short DriverVersion;
        public short Size;
        public short DriverExtra;
        public int Fields;
        public int PositionX;
        public int PositionY;
        public int DisplayOrientation;
        public int DisplayFixedOutput;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TTOption;
        public short Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FormName;
        public short LogPixels;
        public int BitsPerPel;
        public int PelsWidth;
        public int PelsHeight;
        public int DisplayFlags;
        public int DisplayFrequency;
        public int IcmMethod;
        public int IcmIntent;
        public int MediaType;
        public int DitherType;
        public int Reserved1;
        public int Reserved2;
        public int PanningWidth;
        public int PanningHeight;
    }
}
