using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

public static class ShellProgram
{
    static readonly PropertyKey LinkTarget = new() { Format = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), Id = 2 };      // System.Link.TargetParsingPath
    static readonly PropertyKey LinkArguments = new() { Format = new("436F2667-14E2-4FEB-B30A-146C53B5B674"), Id = 100 }; // System.Link.Arguments

    static readonly PropertyKey AppId = new() { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };         // System.AppUserModel.ID
    static readonly PropertyKey AppHost = new() { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 14 };      // System.AppUserModel.HostEnvironment: 1 for a Store app without a desktop program

    /// <summary>The program a desktop app's Start menu entry or shortcut file starts, or null for any other target. Slow: call it from ShellWorker.</summary>
    public static string? Of(string target)
    {
        if (!target.StartsWith(AppWindows.AppsFolder, StringComparison.OrdinalIgnoreCase) && !target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
        Guid iid = typeof(IShellItem2).GUID;
        if (SHCreateItemFromParsingName(target, 0, iid, out IShellItem2? item) != 0 || item == null) return null;
        try { return Of(target, Text(item, LinkTarget), Text(item, LinkArguments)); }
        finally { Marshal.ReleaseComObject(item); }
    }

    /// <summary>The same, when what the entry opens is known already.</summary>
    internal static string? Of(string target, string? opens, string? arguments) =>
        // File Explorer's entry names a shell folder instead of its program.
        target.Equals(AppWindows.AppsFolder + "Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")
            : StartLink.Program(opens, arguments);

    /// <summary>What a Start menu entry opens, and with which arguments. Nothing for a Store app.</summary>
    internal static (string? Opens, string? Arguments) Link(object item) =>
        item is IShellItem2 link ? (Text(link, LinkTarget), Text(link, LinkArguments)) : default;

    /// <summary>What a shortcut file opens, with which arguments, and the Start menu ID that it has. Slow: call it from ShellWorker.</summary>
    internal static (string? Opens, string? Arguments, string? Id) Shortcut(string file)
    {
        if (SHCreateItemFromParsingName(file, 0, typeof(IShellItem2).GUID, out IShellItem2? item) != 0 || item == null) return default;
        try { return (Text(item, LinkTarget), Text(item, LinkArguments), Text(item, AppId)); }
        finally { Marshal.ReleaseComObject(item); }
    }

    /// <summary>Whether Windows offers "Run as administrator" for a Start menu entry: not for apps made only for the Store, nor for parts of Explorer.</summary>
    internal static bool Elevates(object item, string? opens) =>
        opens?.StartsWith("::", StringComparison.Ordinal) != true && !(item is IShellItem2 link && link.GetUInt32(AppHost, out uint host) == 0 && host == 1);

    static string? Text(IShellItem2 item, in PropertyKey key)
    {
        nint text = 0;
        try { return item.GetString(key, out text) == 0 ? Marshal.PtrToStringUni(text) : null; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropertyKey { public Guid Format; public uint Id; }

    // Only the last two are used; the others hold their place in the interface.
    [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem2
    {
        void BindToHandler();
        void GetParent();
        void GetDisplayName();
        void GetAttributes();
        void Compare();
        void GetPropertyStore();
        void GetPropertyStoreWithCreateObject();
        void GetPropertyStoreForKeys();
        void GetPropertyDescriptionList();
        void Update();
        void GetProperty();
        void GetCLSID();
        void GetFileTime();
        void GetInt32();
        [PreserveSig] int GetString(in PropertyKey key, out nint text);
        [PreserveSig] int GetUInt32(in PropertyKey key, out uint value);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out IShellItem2? item);
}
