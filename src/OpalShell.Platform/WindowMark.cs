using System.Runtime.InteropServices;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>A mark on a window that another process can find it by. Its title won't do, as that changes with the language.</summary>
public static class WindowMark
{
    public static void Set(nint window, string mark) => SetPropW(window, mark, 1);

    /// <summary>The first window with this mark, or 0. Any program can set it, so check whose window it is.</summary>
    public static nint Find(string mark)
    {
        nint found = 0;
        EnumWindows((h, _) => { if (GetPropW(h, mark) != 0) found = h; return found == 0; }, 0);
        return found;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetPropW(nint window, string name, nint value);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint GetPropW(nint window, string name);
}
