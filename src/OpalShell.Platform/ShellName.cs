using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OpalShell.Platform;

public static class ShellName
{
    /// <summary>The app's name as people know it. Slow: call it from ShellWorker.</summary>
    public static string Of(string target)
    {
        // Explorer's own file calls it "Windows Explorer"; its Start menu entry has the familiar, translated name.
        if (Path.GetFileName(target).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) target = AppWindows.AppsFolder + "Microsoft.Windows.Explorer";
        if (!target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            string? description = File.Exists(target) ? FileVersionInfo.GetVersionInfo(target).FileDescription?.Trim() : null;
            return string.IsNullOrEmpty(description) ? Path.GetFileNameWithoutExtension(target) : description;
        }
        Guid iid = typeof(IShellItem).GUID;
        if (SHCreateItemFromParsingName(target, 0, iid, out IShellItem? item) != 0 || item == null) return "Unavailable app";
        nint text = 0;
        try { return item.GetDisplayName(0, out text) == 0 ? Marshal.PtrToStringUni(text)! : "Unavailable app"; }
        finally { Marshal.FreeCoTaskMem(text); Marshal.ReleaseComObject(item); }
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid iid, out nint result);
        [PreserveSig] int GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out IShellItem? item);
}
