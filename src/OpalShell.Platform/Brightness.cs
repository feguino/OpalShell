using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// The brightness of the screens: a separate one through its cable (DDC/CI), and a laptop's own through Windows (WMI). Both are
/// slow, up to a few tenths of a second, and a screen can take its time: call them from a ShellWorker of their own.
/// </summary>
public static class Brightness
{
    /// <returns>0 to 100, or null if this screen's can't be changed by a program.</returns>
    /// <param name="own">Whether the PC's own screen may be meant. There is only one of those.</param>
    public static int? Read(Screen screen, bool own) => Ask(screen, (h, low, now, high) => (int)Math.Round(100.0 * (now - low) / (high - low))) ?? (own ? ReadOwn() : null);

    public static bool Set(Screen screen, int level, bool own) =>
        Ask(screen, (h, low, _, high) => SetMonitorBrightness(h, low + (uint)Math.Round((high - low) * Math.Clamp(level, 0, 100) / 100.0)) ? 1 : 0) == 1 || own && SetOwn(level);

    /// <summary>Asks up to three times: the cable's slow line drops an answer now and then.</summary>
    static int? Ask(Screen screen, Func<nint, uint, uint, uint, int> action)
    {
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) Thread.Sleep(80);
            if (AskOnce(screen, action) is { } answer) return answer;
        }
        return null;
    }

    static int? AskOnce(Screen screen, Func<nint, uint, uint, uint, int> action)
    {
        nint monitor = MonitorFromPoint(new POINT { X = screen.Area.X + screen.Area.Width / 2, Y = screen.Area.Y + screen.Area.Height / 2 }, 0);
        if (monitor == 0 || !GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) || count == 0) return null;
        var all = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, all)) return null;
        try
        {
            foreach (PhysicalMonitor one in all)
                if (GetMonitorBrightness(one.Handle, out uint low, out uint now, out uint high) && high > low) return action(one.Handle, low, Math.Clamp(now, low, high), high);
            return null;
        }
        finally { DestroyPhysicalMonitors(count, all); }
    }

    // ---------- the PC's own screen ----------

    static int? ReadOwn()
    {
        foreach (object panel in Query("SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE")) return Convert.ToInt32(Get(panel, "CurrentBrightness"));
        return null;
    }

    static bool SetOwn(int level)
    {
        foreach (object panel in Query("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE"))
        {
            Call(panel, "WmiSetBrightness", 0, Math.Clamp(level, 0, 100));
            return true;
        }
        return false;
    }

    /// <summary>Asks Windows' management service. A PC without a screen of its own gives an error instead of nothing.</summary>
    static List<object> Query(string what)
    {
        try
        {
            if (Type.GetTypeFromProgID("WbemScripting.SWbemLocator") is not { } type || Activator.CreateInstance(type) is not { } locator) return [];
            object service = Call(locator, "ConnectServer", ".", @"root\wmi")!;
            return ((IEnumerable)Call(service, "ExecQuery", what)!).OfType<object>().ToList(); // there can be an empty one where there is no such screen
        }
        catch (Exception ex) when (ex is COMException or TargetInvocationException or UnauthorizedAccessException) { return []; }
    }

    static object? Call(object it, string method, params object[] values) => it.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, it, values);
    static object? Get(object it, string property) => it.GetType().InvokeMember(property, BindingFlags.GetProperty, null, it, null);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    struct PhysicalMonitor { public nint Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }

    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [DllImport("dxva2")] static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, [Out] PhysicalMonitor[] all);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitors(uint count, PhysicalMonitor[] all);
    [DllImport("dxva2")] static extern bool GetMonitorBrightness(nint monitor, out uint low, out uint now, out uint high);
    [DllImport("dxva2")] static extern bool SetMonitorBrightness(nint monitor, uint level);
}
