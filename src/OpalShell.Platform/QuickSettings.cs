using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>Windows' own panel for the network, the sound and so on.</summary>
public static class QuickSettings
{
    static nint Window => FindWindowW("ControlCenterWindow", null) is not 0 and var h && IsWindowVisible(h) ? h : 0;

    /// <summary>It closes by losing the keyboard, and is still seen for a moment then.</summary>
    public static bool IsOpen => Window != 0;

    /// <summary>Slow: call it from ShellWorker.</summary>
    public static void Open()
    {
        Launcher.Open("ms-actioncenter:controlcenter/&showFooter=true");
        // Opened this way it doesn't take the keyboard, and then neither Esc nor a click elsewhere closes it.
        // It has no event for being ready, and refuses while it is still moving: until it has kept the keyboard for a moment.
        for (int i = 0, kept = 0; i < 40 && kept < 5; i++)
        {
            Thread.Sleep(50);
            nint open = Window;
            if (open == 0) { if (kept > 0) return; } // closed again by the user
            else if (GetForegroundWindow() == open) kept++;
            else SetForegroundWindow(open);
        }
    }
}