using System.Diagnostics;
using System.Runtime.CompilerServices;
using OpalShell.Core;
using OpalShell.Platform;
using OpalShell.SettingsUI;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>The Settings window, which runs as a second OpalShell.exe while it is open.</summary>
static class SettingsProcess
{
    public const string Argument = "--settings";

    /// <summary>Goes with Argument, to start at the part about the menu bar.</summary>
    public const string MenuBarArgument = "--menu-bar";

    /// <summary>Goes with Argument, to start at the desktop widgets.</summary>
    public const string WidgetsArgument = "--widgets";

    /// <summary>Goes with Argument, to start by looking for a new version.</summary>
    public const string UpdateArgument = "--update";

    /// <summary>Goes with Argument, to start by showing what is pinned to the taskbar.</summary>
    public const string TaskbarPinsArgument = "--taskbar-pins";

    public static void Open(string dataFolder, string? at = null)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!);
        foreach (string a in new[] { Argument, "--data", dataFolder }) start.ArgumentList.Add(a);
        if (at != null) start.ArgumentList.Add(at);
        Process.Start(start)?.Dispose();
    }

    /// <summary>Shows the window until it is closed.</summary>
    /// <param name="args">Of the program.</param>
    [MethodImpl(MethodImplOptions.NoInlining)] // or WPF would be loaded into the Dock along with the caller
    public static void Run(Preferences preferences, LanguageStore languages, IconPackStore packs, string[] args) =>
        SettingsWindow.Run(preferences, languages, packs, args.Contains(MenuBarArgument), args.Contains(WidgetsArgument), args.Contains(UpdateArgument), args.Contains(TaskbarPinsArgument), () => Tell(DockWindow.SettingsChanged, 0, 0),
            (measure, value) => Tell(DockWindow.TryOut, (nint)measure, (nint)Math.Round(value * 1000)), () => Tell(WM_CLOSE, 0, 0), Log.Write);

    static void Tell(uint message, nint w, nint l)
    {
        if (FindWindowW(DockWindow.ClassName, null) is not 0 and var dock) PostMessageW(dock, message, w, l);
    }

    /// <summary>The open Settings window, or 0.</summary>
    static nint Window
    {
        get
        {
            nint window = WindowMark.Find(SettingsWindow.Mark);
            if (window == 0) return 0;
            GetWindowThreadProcessId(window, out uint pid);
            try
            {
                using Process owner = Process.GetProcessById((int)pid);
                return owner.ProcessName == Path.GetFileNameWithoutExtension(Environment.ProcessPath) ? window : 0;
            }
            catch (ArgumentException) { return 0; } // it has just closed
        }
    }

    public static bool Close() => Window is not 0 and var window && PostMessageW(window, WM_CLOSE, 0, 0);

    /// <param name="args">Of the program that found it open.</param>
    public static void BringToFront(string[] args)
    {
        if (Window is not (not 0 and var window)) return;
        if (IsIconic(window)) ShowWindowAsync(window, SW_RESTORE);
        SetForegroundWindow(window);
        if (args.Contains(TaskbarPinsArgument)) PostMessageW(window, SettingsWindow.TaskbarPinsMessage, 0, 0);
    }
}
