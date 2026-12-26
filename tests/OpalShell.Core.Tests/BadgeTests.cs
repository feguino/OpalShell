namespace OpalShell.Core.Tests;

public class BadgeTests
{
    [Theory]
    [InlineData("(3) Discord | #general", 3)]
    [InlineData("(99+) Discord", 99)]
    [InlineData("Discord (12)", 12)]
    [InlineData("discord (4)", 4)]
    [InlineData("Discord", 0)]
    [InlineData("Report (2)", 0)]
    [InlineData("Report (2).docx - Discord", 0)]
    [InlineData("(2024) A film", 0)]
    [InlineData("(1).png", 0)]
    [InlineData("(a) Discord", 0)]
    [InlineData("()", 0)]
    [InlineData("", 0)]
    public void Reads_a_count_only_where_apps_put_one(string title, int expected) =>
        Assert.Equal(expected, Badge.CountIn(title, @"C:\Apps\Discord.exe", "Discord"));

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", 0)]
    [InlineData(@"shell:AppsFolder\Chrome", 0)]
    [InlineData(@"shell:AppsFolder\MSEdge", 0)]
    [InlineData(@"shell:AppsFolder\Chrome._crx_hnpfjngllnobngcgfapefoaidbinmjnm", 5)] // a website installed as an app
    [InlineData(@"shell:AppsFolder\5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App", 5)]
    public void A_count_in_a_browser_belongs_to_the_page(string app, int expected) =>
        Assert.Equal(expected, Badge.CountIn("(5) WhatsApp", app, "WhatsApp"));

    [Fact]
    public void Shows_a_number_or_a_dot()
    {
        Assert.Equal(("7", "99+", ""), (new Badge(7, true).Text, new Badge(100, false).Text, new Badge(0, true).Text));
        Assert.True(new Badge(0, true).Any && new Badge(1, false).Any && !new Badge().Any);
    }
}
