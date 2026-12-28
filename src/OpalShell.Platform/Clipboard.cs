using System.Runtime.InteropServices;

namespace OpalShell.Platform;

public static class Clipboard
{
    /// <summary>The start of the copied text, or null. Read only when the user asks for something that needs it.</summary>
    public static string? Text(nint owner)
    {
        if (!OpenClipboard(owner)) return null;
        try
        {
            nint data = GetClipboardData(13); // CF_UNICODETEXT
            nint text = data == 0 ? 0 : GlobalLock(data);
            if (text == 0) return null;
            try { return Marshal.PtrToStringUni(text, (int)Math.Min(GlobalSize(data) / 2, 4000)).Split('\0')[0]; }
            finally { GlobalUnlock(data); }
        }
        finally { CloseClipboard(); }
    }

    /// <returns>False if another program is using the clipboard just now.</returns>
    public static bool Copy(nint owner, string text)
    {
        if (!OpenClipboard(owner)) return false;
        try
        {
            EmptyClipboard();
            nint data = GlobalAlloc(2, (nuint)(text.Length + 1) * 2); // GMEM_MOVEABLE
            nint to = data == 0 ? 0 : GlobalLock(data);
            if (to == 0) return false;
            Marshal.Copy((text + '\0').ToCharArray(), 0, to, text.Length + 1);
            GlobalUnlock(data);
            if (SetClipboardData(13, data) != 0) return true; // it belongs to Windows now
            GlobalFree(data);
            return false;
        }
        finally { CloseClipboard(); }
    }

    [DllImport("user32")] static extern bool EmptyClipboard();
    [DllImport("user32")] static extern nint SetClipboardData(uint format, nint data);
    [DllImport("kernel32")] static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32")] static extern nint GlobalFree(nint data);
    [DllImport("user32")] static extern bool OpenClipboard(nint owner);
    [DllImport("user32")] static extern bool CloseClipboard();
    [DllImport("user32")] static extern nint GetClipboardData(uint format);
    [DllImport("kernel32")] static extern nint GlobalLock(nint data);
    [DllImport("kernel32")] static extern nuint GlobalSize(nint data);
    [DllImport("kernel32")] static extern bool GlobalUnlock(nint data);
}
