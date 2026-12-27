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

    [DllImport("user32")] static extern bool OpenClipboard(nint owner);
    [DllImport("user32")] static extern bool CloseClipboard();
    [DllImport("user32")] static extern nint GetClipboardData(uint format);
    [DllImport("kernel32")] static extern nint GlobalLock(nint data);
    [DllImport("kernel32")] static extern nuint GlobalSize(nint data);
    [DllImport("kernel32")] static extern bool GlobalUnlock(nint data);
}
