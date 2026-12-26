using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Hides the Windows taskbar on every screen and brings it back. The user's own setting is written to a file before
/// anything is changed, so that any OpalShell process can undo it later.
/// </summary>
public static class Taskbar
{
    static readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpalShell", "taskbar.txt");

    /// <summary>Hides it. Hiding automatically is switched on as well, because that is what frees its space for windows.</summary>
    /// <returns>False when nothing was changed.</returns>
    public static bool Hide()
    {
        nint main = Main;
        if (main == 0) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // A file that is still there holds the user's real setting. What Windows reports now would be ours.
        uint flags = Read()?.Flags ?? (uint)Send(4, main, 0); // ABM_GETSTATE
        File.WriteAllText(file, new TaskbarState(flags, Environment.ProcessId).ToString());
        Apply(main, flags | TaskbarState.AutoHide);
        KeepHidden();
        return true;
    }

    /// <summary>Hides it again if Windows has shown it.</summary>
    public static void KeepHidden()
    {
        foreach (nint window in Windows()) if (IsWindowVisible(window)) ShowWindowAsync(window, SW_HIDE);
    }

    /// <summary>Explorer has restarted, and its new taskbar knows nothing of this.</summary>
    public static void HideAgain()
    {
        if (Main is not 0 and var main) Apply(main, (Read()?.Flags ?? 0) | TaskbarState.AutoHide);
        KeepHidden();
    }

    /// <summary>Puts the taskbar back as it was. Does nothing if OpalShell hasn't hidden it.</summary>
    /// <param name="owner">Only if this process hid it.</param>
    /// <returns>False when it can't be done yet, because Explorer isn't running.</returns>
    public static bool Restore(int? owner = null)
    {
        if (Read() is not { } before || owner is { } id && before.Owner != id) return true;
        if (Main is not (not 0 and var main)) return false;
        Show();
        Apply(main, before.Flags);
        File.Delete(file);
        return true;
    }

    /// <summary>Shows it, whoever has hidden it.</summary>
    public static void Show()
    {
        foreach (nint window in Windows()) ShowWindowAsync(window, 8); // SW_SHOWNA
    }

    static TaskbarState? Read()
    {
        try { return TaskbarState.Parse(File.ReadAllText(file)); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    static void Apply(nint main, uint flags) => Send(10, main, (nint)flags); // ABM_SETSTATE

    static nuint Send(uint message, nint window, nint value)
    {
        var data = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Hwnd = window, L = value };
        return SHAppBarMessage(message, ref data);
    }

    internal const string ClassName = "Shell_TrayWnd";

    /// <summary>Explorer's own, not the one a TrayHost makes.</summary>
    internal static nint Main
    {
        get
        {
            nint found = 0;
            while ((found = FindWindowExW(0, found, ClassName, null)) != 0)
            {
                GetWindowThreadProcessId(found, out uint owner);
                if (owner != Environment.ProcessId && AppWindows.Program(found) is { } program && Path.GetFileName(program).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return found;
            }
            return 0;
        }
    }

    /// <summary>The main taskbar, and the ones on other screens.</summary>
    static IEnumerable<nint> Windows()
    {
        if (Main is not 0 and var main) yield return main;
        nint other = 0;
        while ((other = FindWindowExW(0, other, "Shell_SecondaryTrayWnd", null)) != 0) yield return other;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string cls, string? title);
}
