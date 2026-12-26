using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace OpalShell.Platform;

/// <summary>The signed-in user, as Windows shows them. Read on this PC only.</summary>
public static class Account
{
    /// <summary>The full name, or the short one if there is none. On a company network this can be slow: call it from a ShellWorker.</summary>
    public static string Name()
    {
        var name = new StringBuilder(256);
        uint size = (uint)name.Capacity;
        if (GetUserNameExW(3, name, ref size) && name.Length > 0) return name.ToString(); // NameDisplay: only for accounts of a network
        if (NetUserGetInfo(null, Environment.UserName, 10, out nint info) == 0)
            try { if (Marshal.PtrToStructure<UserInfo>(info).FullName?.Trim() is { Length: > 0 } full) return full; }
            finally { NetApiBufferFree(info); }
        return Environment.UserName;
    }

    /// <summary>The file with the account's picture that suits a size best, or null.</summary>
    public static string? Picture(int pixels)
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\{user.User}");
        if (key == null) return null;
        return key.GetValueNames().Where(n => n.StartsWith("Image", StringComparison.OrdinalIgnoreCase) && int.TryParse(n[5..], out _))
            .Select(n => (Size: int.Parse(n[5..]), File: key.GetValue(n) as string)).Where(i => File.Exists(i.File))
            .OrderBy(i => i.Size < pixels).ThenBy(i => Math.Abs(i.Size - pixels)).Select(i => i.File).FirstOrDefault();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct UserInfo { public string? Name, Comment, UserComment, FullName; }

    [DllImport("secur32", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.U1)] static extern bool GetUserNameExW(int format, StringBuilder name, ref uint size);
    [DllImport("netapi32", CharSet = CharSet.Unicode)] static extern int NetUserGetInfo(string? server, string user, int level, out nint info);
    [DllImport("netapi32")] static extern int NetApiBufferFree(nint info);
}
