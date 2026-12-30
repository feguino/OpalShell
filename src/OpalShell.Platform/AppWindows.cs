// The rules for which windows count as apps are adapted from MacDock (MIT, Copyright (c) 2026 gadgetcue):
// mac-dock/MacDock.cs, EnumerateRunningWindows, commit 592fb6f. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

public static class AppWindows
{
    public const string AppsFolder = @"shell:AppsFolder\";

    /// <summary>Open app windows, front-most first. May take a few milliseconds: call it off the UI thread.</summary>
    public static List<AppWindow> List()
    {
        var found = new List<AppWindow>();
        var targets = new Dictionary<uint, string?>();
        var name = new char[128];
        EnumWindows((h, _) =>
        {
            if (!IsAppWindow(h, name, out bool frame)) return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == Environment.ProcessId) return true;
            string? target;
            // Store apps share one host process; the frame window itself names the app.
            if (frame) target = WindowAppId(h) is { } id ? AppsFolder + id : null;
            else if (!targets.TryGetValue(pid, out target)) targets[pid] = target = ProcessTarget(pid);
            if (target != null) found.Add(new AppWindow(h, target));
            return true;
        }, 0);
        return found;
    }

    /// <summary>
    /// Where the windows are that a user would say are in the way: those of apps, and their dialogs. Not minimized ones, those on
    /// other virtual desktops, Windows' own panels, or OpalShell's. It asks no program anything, so it is quick.
    /// </summary>
    /// <param name="over">Only those that cover one of these. That is quicker still.</param>
    public static List<Box> Places(IReadOnlyList<Box>? over = null)
    {
        var places = new List<Box>();
        var name = new char[128];
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || ((uint)GetWindowLongW(h, GWL_EXSTYLE) & 0x20) != 0) return true; // WS_EX_TRANSPARENT: clicks go through it, such as a game overlay
            if (over != null && !(GetWindowRect(h, out RECT r) && CoversOne(new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)))) return true; // with its unseen border, so never too small
            if (!IsAppWindow(h, name, out bool frame, dialogs: true)) return true;
            if (!frame && new string(name, 0, GetClassNameW(h, name, name.Length)) is "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow") return true; // Start, search and the task view
            GetWindowThreadProcessId(h, out uint pid);
            if (pid != Environment.ProcessId && WindowPicture.PlaceOf(h) is { } place && (over == null || CoversOne(place))) places.Add(place);
            return true;
        }, 0);
        return places;

        bool CoversOne(Box place)
        {
            foreach (Box box in over) if (place.Covers(box)) return true;
            return false;
        }
    }

    /// <summary>The user is at the desktop. As quick as Places.</summary>
    /// <param name="before">What the answer was until now.</param>
    public static bool DesktopInUse(bool before)
    {
        nint front = GetForegroundWindow();
        GetWindowThreadProcessId(front, out uint pid);
        var name = new char[128];
        return DesktopUse.Now(before, pid == Environment.ProcessId, front == 0 ? null : new string(name, 0, GetClassNameW(front, name, name.Length)), () => Places().Count > 0);
    }

    /// <param name="dialogs">Also those that belong to another window.</param>
    static bool IsAppWindow(nint h, char[] name, out bool frame, bool dialogs = false)
    {
        frame = false;
        if (!IsWindowVisible(h)) return false;
        uint ex = (uint)GetWindowLongW(h, GWL_EXSTYLE), style = (uint)GetWindowLongW(h, GWL_STYLE);
        bool wantsButton = (ex & WS_EX_APPWINDOW) != 0, captioned = (style & WS_CAPTION) == WS_CAPTION;
        if ((ex & WS_EX_TOOLWINDOW) != 0 && !wantsButton) return false;
        bool titled = GetWindowTextLengthW(h) > 0;
        if (!titled && (!(wantsButton || captioned) || (ex & WS_EX_NOACTIVATE) != 0)) return false;
        if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return false;

        string cls = new(name, 0, GetClassNameW(h, name, name.Length));
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        frame = cls == "ApplicationFrameWindow";
        if (frame && !titled) return false;

        // Dialogs belong to their owner, unless the owner is hidden: then the dialog is the app's real main window.
        if (!wantsButton && GetWindow(h, 4) is var owner and not 0 && (IsWindowVisible(owner) || !captioned)) return dialogs && captioned;
        return true;
    }

    /// <summary>The program file a window belongs to, or null.</summary>
    internal static string? Program(nint window)
    {
        GetWindowThreadProcessId(window, out uint pid);
        return ProcessTarget(pid, storeId: false);
    }

    /// <summary>The name of the app a process belongs to, or null if Windows doesn't say. Slow: call it from ShellWorker.</summary>
    internal static string? NameOf(uint pid) => AppOf(pid)?.Name;

    /// <summary>The same, with what opens the app.</summary>
    internal static (string Target, string Name)? AppOf(uint pid)
    {
        for (int i = 0; i < 4 && ProcessTarget(pid, storeId: false) is { } part && Path.GetFileName(part).Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase); i++)
            if (Parent(pid) is > 0 and var parent) pid = parent; // the browser inside another app
        string? target = ProcessTarget(pid);
        if (target?.StartsWith(AppsFolder, StringComparison.Ordinal) == true && !ShellName.Exists(target)) target = ProcessTarget(pid, storeId: false);
        return target == null ? null : (target, ShellName.Of(target));
    }

    internal static bool IsRunning(uint pid)
    {
        nint p = OpenProcess(0x1000, false, pid);
        if (p == 0) return pid != 0 && Marshal.GetLastPInvokeError() == 5; // it is there, but not for us
        try { return GetExitCodeProcess(p, out uint code) && code == 259; } // STILL_ACTIVE
        finally { CloseHandle(p); }
    }

    static uint? Parent(uint pid)
    {
        nint p = OpenProcess(0x1000, false, pid);
        if (p == 0) return null;
        try
        {
            var about = new nint[6]; // PROCESS_BASIC_INFORMATION: the last one is the parent
            return NtQueryInformationProcess(p, 0, about, about.Length * nint.Size, out _) == 0 ? (uint)about[5] : null;
        }
        finally { CloseHandle(p); }
    }

    /// <param name="storeId">Give a Store app's ID instead of its file.</param>
    static string? ProcessTarget(uint pid, bool storeId = true)
    {
        nint p = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION: also works for elevated apps
        if (p == 0) return null;
        try
        {
            var buffer = new char[1024];
            int length = buffer.Length;
            if (storeId && GetApplicationUserModelId(p, ref length, buffer) == 0) return AppsFolder + new string(buffer, 0, length - 1);
            length = buffer.Length;
            return QueryFullProcessImageNameW(p, 0, buffer, ref length) ? new string(buffer, 0, length) : null;
        }
        finally { CloseHandle(p); }
    }

    static string? WindowAppId(nint h)
    {
        Guid iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(h, iid, out IPropertyStore? store) != 0 || store == null) return null;
        try { return Text(store, new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5); } // System.AppUserModel.ID
        finally { Marshal.ReleaseComObject(store); }
    }

    internal static string? Text(IPropertyStore store, Guid format, uint id) => Read(store, format, id, v => v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null); // VT_LPWSTR
    internal static int? Number(IPropertyStore store, Guid format, uint id) => Read(store, format, id, v => v.Type == 19 ? (int?)(int)v.Pointer : null); // VT_UI4

    static T? Read<T>(IPropertyStore store, Guid format, uint id, Func<PropVariant, T?> read)
    {
        PropVariant value = default;
        try { return store.GetValue(new PropertyKey { Format = format, Id = id }, out value) == 0 ? read(value) : default; }
        finally { PropVariantClear(ref value); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] internal struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] internal struct PropVariant { public ushort Type, R1, R2, R3; public nint Pointer, Second; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint i, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(nint h, in Guid iid, out IPropertyStore? store);
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVariant v);
    [DllImport("kernel32", SetLastError = true)] static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(nint process, out uint code);
    [DllImport("ntdll")] static extern int NtQueryInformationProcess(nint process, int kind, [Out] nint[] about, int size, out int written);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(nint process, ref int length, char[] id);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, uint flags, char[] name, ref int size);
}
