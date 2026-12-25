using System.Runtime.InteropServices;
using System.Text.Json;
using OpalShell.App;
using OpalShell.Core;
using static OpalShell.Platform.Native;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--quit"))
        {
            nint running = FindWindowW(DockWindow.ClassName, null);
            return running != 0 && PostMessageW(running, WM_CLOSE, 0, 0) ? 0 : 1;
        }
        using var single = new Mutex(true, @"Local\OpalShell", out bool first);
        if (!first) return 0;
        try
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpalShell");
            Settings settings = Settings.Load(Path.Combine(data, "settings.json"), Log.Write);

            // The compositor needs a dispatcher queue on this thread. It lives as long as the process.
            var options = new OpalShell.Platform.DispatcherQueueOptions { Size = 12, ThreadType = 2, ApartmentType = 0 };
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out _));

            using var dock = new DockWindow(LoadTheme(settings.Theme), settings.Pins.Select(Environment.ExpandEnvironmentVariables));
            Log.Write($"started in {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms");
            while (GetMessageW(out var message, 0, 0, 0) > 0) DispatchMessageW(message);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            return 1;
        }
    }

    static Theme LoadTheme(string name)
    {
        string file = Path.Combine(AppContext.BaseDirectory, "themes", Path.GetFileName(name) + ".json");
        try { return Theme.Parse(File.ReadAllText(file)); }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Log.Write($"theme {name}: {ex.Message} Using the built-in one.");
            return new Theme();
        }
    }
}
