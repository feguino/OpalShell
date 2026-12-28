using Microsoft.Win32;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>What is pinned to Windows' taskbar. It is only read, never changed.</summary>
public static class TaskbarPinList
{
    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    /// <summary>In the order of the taskbar, as far as that is known. Takes about half a second: call it from ShellWorker.</summary>
    /// <param name="pins">Those of the Dock.</param>
    /// <param name="copies">Where Keep puts its copies.</param>
    public static IReadOnlyList<TaskbarPin> Read(IReadOnlyList<string> pins, string copies)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
        return Read(Folder, key?.GetValue("Favorites") as byte[] ?? [], pins, copies);
    }

    internal static IReadOnlyList<TaskbarPin> Read(string folder, byte[] list, IReadOnlyList<string> pins, string copies)
    {
        List<InstalledApp> apps = InstalledApps.List();
        string? ProgramOf(string target) => apps.Find(a => a.Target.Equals(target, StringComparison.OrdinalIgnoreCase))?.Program ?? ShellProgram.Of(target);
        List<string> programs = pins.Select(p => ProgramOf(p) ?? p).ToList();
        var found = new List<(TaskbarPin Pin, int Place)>();
        foreach (string file in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.lnk") : [])
        {
            var (opens, arguments, id) = ShellProgram.Shortcut(file);
            if (Path.IsPathFullyQualified(opens ?? "") && !Path.Exists(opens)) continue; // the app is gone
            string target = TaskbarPins.AppOf(id, opens, arguments, apps) ?? file;
            bool has = target == file ? Copy(file, copies) is { } copy && pins.Contains(copy, StringComparer.OrdinalIgnoreCase)
                : TaskbarPins.Has(pins, programs, target, ProgramOf(target) ?? (PinTarget.IsApp(target) && Path.IsPathFullyQualified(target) ? target : null));
            found.Add((new(target, target == file ? Path.GetFileNameWithoutExtension(file) : ShellName.Of(target), has), TaskbarPins.Place(list, Path.GetFileName(file))));
        }
        foreach (var (id, place) in TaskbarPins.StoreApps(list))
        {
            string target = AppWindows.AppsFolder + id;
            if (ShellName.Exists(target)) found.Add((new(target, ShellName.Of(target), TaskbarPins.Has(pins, programs, target, ProgramOf(target))), place));
        }
        return [.. found.OrderBy(f => f.Place).Select(f => f.Pin).DistinctBy(p => p.Target, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>What the Dock should pin for it: a copy of the shortcut if the taskbar's own would be deleted with its pin.</summary>
    public static string Keep(TaskbarPin pin, string copies)
    {
        if (!TaskbarPins.IsShortcut(pin.Target)) return pin.Target;
        if (Copy(pin.Target, copies) is { } copy) return copy;
        Directory.CreateDirectory(copies);
        string name = Path.GetFileNameWithoutExtension(pin.Target), to = Path.Combine(copies, name + ".lnk");
        for (int n = 2; File.Exists(to); n++) to = Path.Combine(copies, $"{name} ({n}).lnk"); // another one with this name
        File.Copy(pin.Target, to);
        return to;
    }

    /// <summary>The copy that was made of a shortcut before, or null.</summary>
    static string? Copy(string file, string copies)
    {
        if (!Directory.Exists(copies)) return null;
        byte[] now = File.ReadAllBytes(file);
        return Directory.GetFiles(copies, "*.lnk").FirstOrDefault(c => File.ReadAllBytes(c).AsSpan().SequenceEqual(now));
    }
}
