using System.Runtime.InteropServices;
using System.Security.Principal;
using OpalShell.Core;

namespace OpalShell.Platform;

public static class RecycleBin
{
    /// <summary>Whether all drives' bins are empty. Slow: call it from ShellWorker.</summary>
    public static bool IsEmpty()
    {
        Guid iid = typeof(ShellName.IShellItem).GUID;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(PinTarget.RecycleBin, 0, iid, out ShellName.IShellItem bin));
        try
        {
            // Only looks for a first item. Asking for the number of items reads them all.
            Marshal.ThrowExceptionForHR(bin.BindToHandler(0, new("94F60519-2850-4924-AA5A-D15E84868039"), typeof(IEnumShellItems).GUID, out nint raw)); // BHID_EnumItems
            var items = (IEnumShellItems)Marshal.GetObjectForIUnknown(raw);
            Marshal.Release(raw);
            try
            {
                if (items.Next(1, out nint first, out uint got) != 0 || got == 0) return true;
                Marshal.Release(first);
                return false;
            }
            finally { Marshal.ReleaseComObject(items); }
        }
        finally { Marshal.ReleaseComObject(bin); }
    }

    /// <summary>Whether something can be put in the bin: one file or folder, but not a whole drive.</summary>
    public static bool Takes(string target) =>
        Path.IsPathFullyQualified(target)
        && target.IndexOfAny(['*', '?', '\0']) < 0 // Windows would take these as "every file that matches"
        && Path.GetFullPath(target) == target
        && Path.GetPathRoot(target) is { } root && target.Length > root.Length;

    /// <summary>Asks first, with Windows' own message, then deletes what is in the bin for good.</summary>
    public static void Empty(nint owner) => Alone(() => SHEmptyRecycleBinW(owner, null, 0));

    /// <summary>Moves files to the bin. Windows asks first about any that would be deleted for good instead.</summary>
    public static void Add(nint owner, IReadOnlyList<string> files) => Alone(() =>
    {
        var move = new SHFILEOPSTRUCT { Owner = owner, Kind = 3, From = string.Join('\0', files) + "\0\0", Flags = 0x40 | 0x4000 }; // FO_DELETE; allow undo, warn when that is impossible
        SHFileOperationW(ref move); // shows its own errors
    });

    /// <summary>On a thread of its own, because it may wait for the user's answer.</summary>
    static void Alone(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = false, Name = "recycle bin" }; // not cut off if OpalShell is closed
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Sends a window a message whenever the bin may have changed, from Start until disposed.</summary>
    public sealed class Watcher : IDisposable
    {
        readonly List<SHChangeNotifyEntry> places = [];
        uint registration;

        /// <summary>Finds what to watch. Slow if a disk is asleep: call it from ShellWorker.</summary>
        public Watcher()
        {
            // The bin itself only reports some changes. Its folder on each drive reports the others, such as emptying.
            using var user = WindowsIdentity.GetCurrent();
            foreach (string place in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
                .Select(d => Path.Combine(d.Name, "$Recycle.Bin", user.User!.Value)).Prepend(PinTarget.RecycleBin))
                if (SHParseDisplayName(place, 0, out nint id, 0, 0) == 0) places.Add(new() { Id = id });
        }

        /// <summary>Call it from the window's own thread: Windows refuses any other.</summary>
        public bool Start(nint hwnd, uint message)
        {
            const int files = 0x0002381F, extended = 0x04000000; // SHCNE_DISKEVENTS, SHCNE_EXTENDED_EVENT
            if (places.Count > 0) registration = SHChangeNotifyRegister(hwnd, 3, files | extended, message, places.Count, [.. places]); // 3: from the disk and from the shell
            return registration != 0;
        }

        public void Dispose()
        {
            if (registration != 0) SHChangeNotifyDeregister(registration);
            registration = 0;
            foreach (var place in places) Marshal.FreeCoTaskMem(place.Id);
            places.Clear();
        }
    }

    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumShellItems { [PreserveSig] int Next(uint count, out nint item, out uint got); }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT { public nint Owner; public uint Kind; public string From; public string? To; public ushort Flags; public int Aborted; public nint Names; public string? Title; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct SHChangeNotifyEntry { public nint Id; public int Recursive; }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out ShellName.IShellItem item);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, nint context, out nint id, uint ask, nint got);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(nint owner, string? drive, uint flags);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT operation);
    [DllImport("shell32")] static extern uint SHChangeNotifyRegister(nint hwnd, int sources, int events, uint message, int count, SHChangeNotifyEntry[] entries);
    [DllImport("shell32")] static extern bool SHChangeNotifyDeregister(uint registration);
}
