using System.Text;
using Xunit;

namespace OpalShell.Core.Tests;

public class TaskbarPinTests
{
    const string Store = "Microsoft.WindowsStore_8wekyb3d8bbwe!App", Terminal = "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App";

    /// <summary>Texts with a few other bytes between them, so that some start at an odd place.</summary>
    static byte[] List(params string[] texts) => [.. texts.SelectMany((t, i) => new byte[] { 0x7B, 0, 0 }.Take(1 + i % 3).Concat(new byte[] { 0, 0 }).Concat(Encoding.Unicode.GetBytes(t + '\0')))];

    [Fact]
    public void Store_apps_are_found_once_and_in_order() =>
        Assert.Equal([Terminal, Store], TaskbarPins.StoreApps(List("File Explorer.lnk", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", Terminal, "Terminal", Store, Terminal)).Select(a => a.Id));

    [Theory]
    [InlineData("Microsoft.WindowsStore_22506.1400.2.0_x64__8wekyb3d8bbwe")] // a package, not an app
    [InlineData(@"C:\Program Files\App\app.exe")]
    [InlineData("Name_short!App")]
    public void Other_texts_are_not_apps(string text) => Assert.Empty(TaskbarPins.StoreApps(List(text)));

    [Fact]
    public void A_damaged_list_is_empty()
    {
        Assert.Empty(TaskbarPins.StoreApps([]));
        Assert.Empty(TaskbarPins.StoreApps([1]));
        Assert.Empty(TaskbarPins.StoreApps([0xFF, 0xFE, 0xFD]));
    }

    [Fact]
    public void Shortcuts_have_a_place_among_them()
    {
        byte[] list = List("Edge.lnk", Store, "Old Edge.lnk");
        Assert.True(TaskbarPins.Place(list, "Edge.lnk") < TaskbarPins.StoreApps(list)[0].Place);
        Assert.True(TaskbarPins.Place(list, "Old Edge.lnk") > TaskbarPins.StoreApps(list)[0].Place);
        Assert.Equal(int.MaxValue, TaskbarPins.Place(list, "Gone.lnk"));
    }

    static readonly InstalledApp[] apps =
    [
        new(@"shell:AppsFolder\Microsoft.Windows.Explorer", "File Explorer", @"C:\Windows\explorer.exe"),
        new(@"shell:AppsFolder\Chat", "Chat", @"C:\Chat\app-2.0\Chat.exe"),
    ];

    [Theory]
    [InlineData("Microsoft.Windows.Explorer", "File Explorer", "", @"shell:AppsFolder\Microsoft.Windows.Explorer")]
    [InlineData(null, @"C:\Chat\app-1.0\Chat.exe", "", @"shell:AppsFolder\Chat")] // an older version
    [InlineData("Unknown", @"D:\Tools\tool.exe", null, @"D:\Tools\tool.exe")]
    [InlineData(null, @"C:\Chat\app-2.0\Chat.exe", "--profile work", null)] // not the same as the app
    [InlineData(null, @"C:\Users\me\Documents", "", null)]
    [InlineData(null, null, null, null)]
    public void A_shortcut_becomes_the_app_it_opens(string? id, string? opens, string? arguments, string? expected) =>
        Assert.Equal(expected, TaskbarPins.AppOf(id, opens, arguments, apps));

    [Fact]
    public void An_app_is_on_the_Dock_also_under_its_other_name()
    {
        string[] pins = [@"C:\Windows\explorer.exe", @"shell:AppsFolder\" + Store], programs = [@"C:\Windows\explorer.exe", @"shell:AppsFolder\" + Store];
        Assert.True(TaskbarPins.Has(pins, programs, @"shell:AppsFolder\Microsoft.Windows.Explorer", @"C:\WINDOWS\explorer.exe"));
        Assert.True(TaskbarPins.Has(pins, programs, @"shell:AppsFolder\" + Store, null));
        Assert.False(TaskbarPins.Has(pins, programs, @"shell:AppsFolder\Chat", @"C:\Chat\app-2.0\Chat.exe"));
    }
}
