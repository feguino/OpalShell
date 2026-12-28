using OpalShell.Core;

namespace OpalShell.Core.Tests;

public class DesktopUseTests
{
    [Theory]
    [InlineData("Progman", true)]
    [InlineData("WorkerW", true)]
    [InlineData("Notepad", false)]
    [InlineData("CabinetWClass", false)] // a folder's window, not the desktop
    [InlineData("Windows.UI.Core.CoreWindow", false)] // Start
    public void Depends_on_the_window_in_front(string front, bool desktop)
    {
        foreach (bool before in new[] { false, true })
            foreach (bool any in new[] { false, true })
                Assert.Equal(desktop, DesktopUse.Now(before, false, front, () => any));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void With_the_taskbar_or_nothing_in_front_the_other_windows_decide(string? front)
    {
        Assert.True(DesktopUse.Now(false, false, front, () => false));
        Assert.False(DesktopUse.Now(true, false, front, () => true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpalShells_own_windows_change_nothing(bool before) =>
        Assert.Equal(before, DesktopUse.Now(before, true, "OpalShell.Launcher", () => !before));
}
