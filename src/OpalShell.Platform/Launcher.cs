using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Starts things. Slow: call it from ShellWorker.</summary>
public static class Launcher
{
    /// <exception cref="System.ComponentModel.Win32Exception">Windows could not open it.</exception>
    public static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    /// <summary>Windows asks the user first.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">Windows could not start it, or the user said no.</exception>
    public static void RunAsAdministrator(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Verb = "runas" })?.Dispose();

    /// <summary>Opens the folder a file is in, with the file selected.</summary>
    /// <exception cref="IOException">It isn't there any more.</exception>
    public static void ShowInFolder(string file)
    {
        if (!Path.Exists(file)) throw new FileNotFoundException(Words.Of("error.gone", file)); // Explorer would open another folder
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Process.Start(new ProcessStartInfo(explorer, $"/select,\"{file}\""))?.Dispose(); // a file's name can't contain quotes
    }

    /// <summary>Whether files can be handed to this app: it is a known program, or a Store app.</summary>
    public static bool CanOpenFiles(string app, string? program) => program != null || !InAppsFolder(app) || app.Contains('!');

    /// <param name="program">The program a Start menu entry starts, if known.</param>
    /// <exception cref="System.ComponentModel.Win32Exception">The app could not be started.</exception>
    /// <exception cref="IOException">The app can't open these files.</exception>
    public static void OpenWith(string app, string? program, IReadOnlyList<string> files)
    {
        if (program != null || !InAppsFolder(app))
        {
            var start = new ProcessStartInfo(program ?? app) { UseShellExecute = true };
            foreach (string file in files) start.ArgumentList.Add(file); // quotes each one
            Process.Start(start)?.Dispose();
            return;
        }
        foreach (var kind in files.GroupBy(f => Directory.Exists(f) ? "" : Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            OpenWithStoreApp(app[AppWindows.AppsFolder.Length..], kind.Key, kind.ToList());
    }

    static bool InAppsFolder(string app) => app.StartsWith(AppWindows.AppsFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Uses the app's entry in Windows' own "Open with" list.</summary>
    static void OpenWithStoreApp(string appId, string extension, IReadOnlyList<string> files)
    {
        if (extension != "" && SHAssocEnumHandlers(extension, 0, out IEnumAssocHandlers all) == 0)
            while (all.Next(1, out IAssocHandler? handler, out uint got) == 0 && got == 1)
            {
                if (handler is not IObjectWithAppUserModelID named || named.GetAppID(out string? id) != 0 || !appId.Equals(id, StringComparison.OrdinalIgnoreCase)) continue;
                ShellItems.IShellItemArray items = ShellItems.Of(files);
                try
                {
                    Marshal.ThrowExceptionForHR(items.BindToHandler(0, ShellItems.DataObject, typeof(IDataObject).GUID, out object data));
                    Marshal.ThrowExceptionForHR(handler.Invoke((IDataObject)data));
                    return;
                }
                catch (Exception ex) when (ex is COMException or ArgumentException or UnauthorizedAccessException) { throw new IOException(ex.Message, ex); }
                finally { Marshal.ReleaseComObject(items); }
            }
        throw new IOException(extension == "" ? Words.Of("error.folders") : Words.Of("error.files", extension));
    }

    // The unused methods hold their place in the interfaces.
    [ComImport, Guid("973810AE-9599-4B88-9E4D-6EE98C9552DA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumAssocHandlers { [PreserveSig] int Next(uint count, out IAssocHandler? handler, out uint got); }

    [ComImport, Guid("F04061AC-1659-4A3F-A954-775AA57FC083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAssocHandler
    {
        void GetName();
        void GetUIName();
        void GetIconLocation();
        void IsRecommended();
        void MakeDefault();
        [PreserveSig] int Invoke(IDataObject files);
    }

    [ComImport, Guid("36DB0196-9665-46D1-9BA7-D3709EECF9ED"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectWithAppUserModelID
    {
        void SetAppID();
        [PreserveSig] int GetAppID([MarshalAs(UnmanagedType.LPWStr)] out string? id);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHAssocEnumHandlers(string extension, int filter, out IEnumAssocHandlers handlers);
}
