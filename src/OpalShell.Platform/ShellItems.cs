using System.Runtime.InteropServices;

namespace OpalShell.Platform;

static class ShellItems
{
    /// <summary>Asks BindToHandler for what a drag or an app takes.</summary>
    public static readonly Guid DataObject = new("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4"); // BHID_DataObject

    /// <summary>A list of files for Windows' own functions. Release it afterwards.</summary>
    public static IShellItemArray Of(IReadOnlyList<string> files)
    {
        var ids = new nint[files.Count];
        try
        {
            for (int i = 0; i < ids.Length; i++) Marshal.ThrowExceptionForHR(SHParseDisplayName(files[i], 0, out ids[i], 0, 0));
            Marshal.ThrowExceptionForHR(SHCreateShellItemArrayFromIDLists((uint)ids.Length, ids, out IShellItemArray items));
            return items;
        }
        finally { foreach (nint id in ids) Marshal.FreeCoTaskMem(id); }
    }

    // The unused methods hold their place in the interface.
    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItemArray
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
        void GetPropertyStore();
        void GetPropertyDescriptionList();
        void GetAttributes();
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetItemAt(uint i, out ShellName.IShellItem item);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, nint context, out nint id, uint ask, nint got);
    [DllImport("shell32")] static extern int SHCreateShellItemArrayFromIDLists(uint count, nint[] ids, out IShellItemArray items);
}
