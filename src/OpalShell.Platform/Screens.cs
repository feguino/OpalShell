using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

public static class Screens
{
    /// <summary>The connected screens, by number. Can be empty for a moment while they are being changed.</summary>
    public static IReadOnlyList<Screen> List()
    {
        var found = new List<Screen>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfoW(monitor, ref info)) return true;
            var device = new DISPLAY_DEVICE { Size = Marshal.SizeOf<DISPLAY_DEVICE>() };
            bool known = EnumDisplayDevicesW(info.Device, 0, ref device, 1) && device.Id != ""; // 1: the ID of this very screen
            int number = int.TryParse(info.Device.AsSpan(info.Device.LastIndexOf('Y') + 1), out int n) ? n : found.Count + 1; // \\.\DISPLAY2
            found.Add(new(known ? device.Id : info.Device, number, ToBox(info.Monitor), ToBox(info.Work), (info.Flags & 1) != 0));
            return true;
        }, 0);
        return found.OrderBy(s => s.Number).ToList();
    }

    /// <summary>1 for 100%.</summary>
    public static double ScaleOf(Screen screen)
    {
        nint monitor = Native.MonitorFromPoint(new POINT { X = screen.Area.X + screen.Area.Width / 2, Y = screen.Area.Y + screen.Area.Height / 2 }, 2);
        return GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
    }

    static Box ToBox(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    delegate bool MonitorProc(nint monitor, nint dc, nint area, nint l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX { public int Size; public RECT Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public uint State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("shcore")] static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint monitor, ref MONITORINFOEX info);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint index, ref DISPLAY_DEVICE found, uint flags);
}
