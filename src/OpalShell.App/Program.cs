using System.Runtime.InteropServices;
using OpalShell.App;
using OpalShell.Core;
using OpalShell.Platform;
using static OpalShell.Platform.Native;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is [TaskbarHider.GuardArgument, var id])
        {
            Log.Guard(() => TaskbarHider.Guard(int.Parse(id)));
            return 0;
        }
        if (args.Contains(TaskbarHider.RestoreArgument))
        {
            Log.Guard(TaskbarHider.RestoreNow);
            return 0;
        }
        if (args.Contains("--quit"))
        {
            nint running = FindWindowW(DockWindow.ClassName, null);
            bool asked = SettingsProcess.Close();
            return (running != 0 && PostMessageW(running, WM_CLOSE, 0, 0)) || asked ? 0 : 1;
        }
        if (args is [IconProcess.Argument, var dockId, "--data", var folder])
        {
            Log.Guard(() => IconProcess.Run(int.Parse(dockId), new AppIcons(Packs(folder))));
            return 0;
        }
        bool settings = args.Contains(SettingsProcess.Argument);
        using var single = new Mutex(true, settings ? @"Local\OpalShell.Settings" : @"Local\OpalShell", out bool first);
        // Opening OpalShell again while the Dock is running shows its settings.
        using var second = first || settings ? null : new Mutex(true, @"Local\OpalShell.Settings", out first);
        if (!first) { SettingsProcess.BringToFront(); return 0; }
        settings |= second != null;
        if (!settings) SurfaceFactory.Prepare();
        try
        {
            // "--data <folder>" uses other settings, for testing.
            string data = Array.IndexOf(args, "--data") is >= 0 and var i && i + 1 < args.Length ? Path.GetFullPath(args[i + 1])
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpalShell");
            var preferences = new Preferences(data, Path.Combine(AppContext.BaseDirectory, "themes"), () => WindowsMode.IsLight, Log.Write);

            var languages = new LanguageStore(Path.Combine(AppContext.BaseDirectory, "languages"), Path.Combine(data, "languages"), () => System.Globalization.CultureInfo.CurrentUICulture, Log.Write);
            Words.Current = languages.Load(preferences.Language);
            var packs = Packs(data);

            if (settings)
            {
                SettingsProcess.Run(preferences, languages, packs, args.Contains(SettingsProcess.MenuBarArgument));
                return 0;
            }

            // The compositor needs a dispatcher queue on this thread. It lives as long as the process.
            var options = new OpalShell.Platform.DispatcherQueueOptions { Size = 12, ThreadType = 2, ApartmentType = 0 };
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out _));

            DockGroup.UseFont(preferences.Font);
            using var docks = new DockGroup(preferences, new AppIcons(packs), languages);
            Log.Write($"started in {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms");
            while (GetMessageW(out var message, 0, 0, 0) > 0)
            {
                TranslateMessage(message); // turns key presses into letters
                DispatchMessageW(message);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            return 1;
        }
    }

    static IconPackStore Packs(string data) => new(Path.Combine(AppContext.BaseDirectory, "icons"), Path.Combine(data, "icons"), Log.Write);
}
