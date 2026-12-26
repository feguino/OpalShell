using OpalShell.Core;

public class InstalledAppTests
{
    [Theory]
    [InlineData("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", null, null)]
    [InlineData("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "--source-shortcut-location=start-menu")]
    [InlineData("Microsoft.Windows.ControlPanel", "::{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", null)]
    [InlineData(@"{1AC14E77}\services.msc", @"C:\Windows\system32\services.msc", "")]
    [InlineData("steam://rungameid/1", "steam://rungameid/1", null)] // a game
    [InlineData("a", @"C:\Tools\UninstallTool.exe", null)] // a program for uninstalling others
    [InlineData("a", @"C:\Program Files\Git\git-cmd.exe", "--cd-to-home")]
    [InlineData("a", @"C:\Windows\System32\msiexec.exe", null)]
    [InlineData("a", @"C:\app.exe", "-x / -")]
    public void Apps_are_listed(string id, string? opens, string? arguments) => Assert.True(InstalledApp.IsApp(id, opens, arguments));

    [Theory]
    [InlineData("https://nodejs.org/", "https://nodejs.org/", null)]
    [InlineData("https://nodejs.org/", null, null)]
    [InlineData("file://C:/x/index.html", "file://C:/x/index.html", null)]
    [InlineData("a", @"C:\Program Files\WinRAR\WinRAR.CHM", null)]
    [InlineData("a", @"C:\Kits\Docs.url", null)]
    [InlineData("a", @"C:\App\unins000.exe", null)]
    [InlineData("a", @"C:\App\Uninstall.exe", "/S")]
    [InlineData("a", @"C:\Windows\SysWOW64\msiexec.exe", "/x {BF4788BF-A460-492A-A9BA-C4DEEA673F22}")]
    [InlineData("a", @"C:\Windows\System32\MsiExec.exe", "/X{BF4788BF-A460-492A-A9BA-C4DEEA673F22}")]
    [InlineData("a", @"C:\App\setup.exe", "--app=1 --uninstall")]
    public void Manuals_websites_and_uninstallers_are_not(string id, string? opens, string? arguments) => Assert.False(InstalledApp.IsApp(id, opens, arguments));

    [Fact]
    public void Sorted_by_name_and_each_app_once()
    {
        var apps = InstalledApp.Sort([new("b", "word"), new("a", "Excel"), new("B", "Word"), new("c", "Word")]);
        Assert.Equal(["a", "b", "c"], apps.Select(a => a.Target));
    }
}
