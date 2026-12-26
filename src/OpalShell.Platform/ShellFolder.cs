using System.Runtime.InteropServices;

namespace OpalShell.Platform;

static class ShellFolder
{
    /// <summary>What is in a folder, one by one. Each item is released when the next is asked for.</summary>
    public static IEnumerable<object> Items(string target)
    {
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(target, 0, typeof(ShellName.IShellItem).GUID, out ShellName.IShellItem folder));
        IEnumShellItems? items = null;
        try
        {
            Marshal.ThrowExceptionForHR(folder.BindToHandler(0, new("94F60519-2850-4924-AA5A-D15E84868039"), typeof(IEnumShellItems).GUID, out nint raw)); // BHID_EnumItems
            items = (IEnumShellItems)Marshal.GetObjectForIUnknown(raw);
            Marshal.Release(raw);
            while (items.Next(1, out object? item, out uint got) == 0 && got == 1)
                try { yield return item!; }
                finally { Marshal.ReleaseComObject(item!); }
        }
        finally
        {
            if (items != null) Marshal.ReleaseComObject(items);
            Marshal.ReleaseComObject(folder);
        }
    }

    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumShellItems { [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.IUnknown)] out object? item, out uint got); }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out ShellName.IShellItem item);
}
