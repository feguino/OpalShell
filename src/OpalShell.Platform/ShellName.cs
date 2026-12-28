using System.Diagnostics;
using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

public static class ShellName
{
    /// <summary>The name of an app, file, folder or link as people know it. Slow: call it from ShellWorker.</summary>
    public static string Of(string target)
    {
        if (PinTarget.IsLink(target)) return PinTarget.LinkName(target);
        if (PinTarget.IsLauncher(target)) return Words.Of("apps");
        if (PinTarget.IsSeparator(target)) return Words.Of("separator");
        if (!PinTarget.IsApp(target)) return ItemName(target) ?? (Path.GetFileName(target) is { Length: > 0 } file ? file : target);
        // Explorer's own file calls it "Windows Explorer"; its Start menu entry has the familiar, translated name.
        if (Path.GetFileName(target).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) target = AppWindows.AppsFolder + "Microsoft.Windows.Explorer";
        if (!target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            string? description = File.Exists(target) ? FileVersionInfo.GetVersionInfo(target).FileDescription?.Trim() : null;
            return string.IsNullOrEmpty(description) ? Path.GetFileNameWithoutExtension(target) : description;
        }
        return ItemName(target) ?? Words.Of("app.unavailable");
    }

    internal static bool Exists(string target) => ItemName(target) != null;

    /// <summary>The name Explorer shows, or null if there is no such item.</summary>
    static string? ItemName(string target)
    {
        Guid iid = typeof(IShellItem).GUID;
        if (SHCreateItemFromParsingName(target, 0, iid, out IShellItem? item) != 0 || item == null) return null;
        try { return Name(item, 0); }
        finally { Marshal.ReleaseComObject(item); }
    }

    internal static string? Name(IShellItem item, uint kind)
    {
        nint text = 0;
        try { return item.GetDisplayName(kind, out text) == 0 ? Marshal.PtrToStringUni(text) : null; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid iid, out nint result);
        [PreserveSig] int GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out IShellItem? item);
}
