using System.Runtime.InteropServices;
using Lifestone.Client.Preferences;

namespace Lifestone.Game.Preferences;

/// <summary>
/// The display adapter's modes for the Config tab's resolution menu (docs/retail-ui.md section 21.8.1): retail asked Direct3D for the adapter's modes (<c>Device::InitializeDisplayPreferences</c>, 11.6096
/// 0x0043B2D0); <c>user32!EnumDisplaySettingsW</c> lists the same modes, one call per index until it returns false, of the display the window is on (<c>MonitorFromWindow</c> and
/// <c>GetMonitorInfoW</c> name it), the screen the window code measures with <c>DisplayServer.ScreenGetSize</c>. Read-only queries: they change no display setting. Windows only; another host lists
/// none and the menu holds the current size alone.
/// </summary>
public static class Win32DisplayModes
{
    /// <summary>The most modes asked for (a bound on the loop; a display lists a few hundred at most).</summary>
    private const int MaxModes = 4096;

    /// <summary>The flag that makes <c>MonitorFromWindow</c> fall back to the primary display (winuser.h <c>MONITOR_DEFAULTTOPRIMARY</c>).</summary>
    private const uint MonitorDefaultToPrimary = 1;

    /// <summary>
    /// The modes of the display <paramref name="window"/> (a native window handle; 0 for none) is on, or of the primary display when the window's cannot be named; an empty list when the host is not
    /// Windows or the call gives none. <paramref name="device"/> is the display's name, or null for the primary.
    /// </summary>
    public static IReadOnlyList<AdapterMode> List(nint window, out string? device)
    {
        device = null;
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        device = DeviceOf(window);
        var modes = new List<AdapterMode>();
        var mode = new DevMode { dmSize = (ushort)Marshal.SizeOf<DevMode>() };
        for (var i = 0; i < MaxModes && EnumDisplaySettingsW(device, i, ref mode); i++)
        {
            modes.Add(new AdapterMode((int)mode.dmPelsWidth, (int)mode.dmPelsHeight, (int)mode.dmBitsPerPel, (int)mode.dmDisplayFrequency));
        }

        return modes;
    }

    private static string? DeviceOf(nint window)
    {
        if (window == 0)
        {
            return null;
        }

        var monitor = MonitorFromWindow(window, MonitorDefaultToPrimary);
        var info = new MonitorInfoEx { cbSize = (uint)Marshal.SizeOf<MonitorInfoEx>() };
        return monitor != 0 && GetMonitorInfoW(monitor, ref info) && !string.IsNullOrEmpty(info.szDevice) ? info.szDevice : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string? deviceName, int modeNum, ref DevMode devMode);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfoEx info);

    /// <summary><c>MONITORINFOEXW</c> (winuser.h): the monitor's rectangles, flags and device name.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public uint cbSize;
        public int rcMonitorLeft;
        public int rcMonitorTop;
        public int rcMonitorRight;
        public int rcMonitorBottom;
        public int rcWorkLeft;
        public int rcWorkTop;
        public int rcWorkRight;
        public int rcWorkBottom;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    /// <summary>The display fields of <c>DEVMODEW</c> (wingdi.h); the printer union is laid out as its display variant.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
        public uint dmICMMethod;
        public uint dmICMIntent;
        public uint dmMediaType;
        public uint dmDitherType;
        public uint dmReserved1;
        public uint dmReserved2;
        public uint dmPanningWidth;
        public uint dmPanningHeight;
    }
}
