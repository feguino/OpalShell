using System.Text;
using System.Xml.Linq;
using Xunit;

namespace OpalShell.Core.Tests;

public class WifiTests
{
    static WifiNetwork Net(string name, int signal = 50, int login = 7, int cipher = 4, string profile = "", bool connected = false) =>
        new(Convert.ToHexString(Encoding.UTF8.GetBytes(name)), signal, login, cipher, profile, connected);

    [Theory]
    [InlineData(1, 0, WifiSecurity.Open)]
    [InlineData(1, 1, WifiSecurity.Other)] // WEP
    [InlineData(2, 1, WifiSecurity.Other)]
    [InlineData(4, 2, WifiSecurity.Password)]
    [InlineData(7, 4, WifiSecurity.Password)]
    [InlineData(9, 4, WifiSecurity.Password)]
    [InlineData(10, 4, WifiSecurity.Enhanced)]
    [InlineData(6, 4, WifiSecurity.Other)] // a company's
    [InlineData(11, 4, WifiSecurity.Other)]
    public void The_kind_of_protection_is_known(int login, int cipher, WifiSecurity expected) => Assert.Equal(expected, Net("a", login: login, cipher: cipher).Security);

    [Fact]
    public void A_saved_network_is_listed_once()
    {
        var one = Assert.Single(WifiNetwork.Join([Net("Home", 80), Net("Home", 70, profile: "Home", connected: true)], []));
        Assert.Equal((80, "Home", true), (one.Signal, one.Profile, one.Connected));
    }

    [Fact]
    public void Hidden_networks_are_left_out() => Assert.Empty(WifiNetwork.Join([Net(""), Net("\0\0")], []));

    [Fact]
    public void Networks_stay_in_place_when_their_signal_changes()
    {
        var first = WifiNetwork.Join([Net("Weak", 20), Net("Strong", 90), Net("Saved", 10, profile: "Saved")], []);
        Assert.Equal(["Saved", "Strong", "Weak"], first.Select(n => n.Name));
        var next = WifiNetwork.Join([Net("Weak", 99), Net("New", 100), Net("Strong", 30), Net("Saved", 10, profile: "Saved")], first);
        Assert.Equal(["Saved", "Strong", "Weak", "New"], next.Select(n => n.Name));
        Assert.Equal("Weak", WifiNetwork.Join([Net("Strong"), Net("Weak", connected: true)], next)[0].Name);
    }

    [Theory]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData("with a space & <", true)]
    [InlineData("contraseña", false)]
    public void Only_what_can_be_a_password_is_sent(string text, bool expected) => Assert.Equal(expected, WifiNetwork.CanBePassword(text));

    [Fact]
    public void Long_passwords_are_keys()
    {
        Assert.True(WifiNetwork.CanBePassword(new('a', 63)));
        Assert.True(WifiNetwork.CanBePassword(new('a', 64)));
        Assert.False(WifiNetwork.CanBePassword(new('x', 64)));
        Assert.Contains("networkKey", Net("a").NewProfile(new('a', 64)));
    }

    [Fact]
    public void Names_and_passwords_cannot_change_the_profile()
    {
        const string trick = "</name><x>&\"'";
        XElement profile = XElement.Parse(Net(trick).NewProfile("</keyMaterial>&12"));
        string Of(string name) => Assert.Single(profile.Descendants(), e => e.Name.LocalName == name).Value;
        Assert.Equal((trick, "</keyMaterial>&12", "WPA2PSK", "AES"), (Of("name"), Of("keyMaterial"), Of("authentication"), Of("encryption")));
        Assert.Equal(Convert.ToHexString(Encoding.UTF8.GetBytes(trick)), Of("hex"));
    }

    [Fact]
    public void A_new_password_replaces_the_saved_one() =>
        Assert.Contains("<name>Home 2</name>", Net("Home", profile: "Home 2").NewProfile("12345678"));

    [Theory]
    [InlineData(1, 0, "manual")]
    [InlineData(7, 4, "auto")]
    public void Only_protected_networks_are_used_again_by_themselves(int login, int cipher, string expected) =>
        Assert.Contains($"<connectionMode>{expected}</connectionMode>", Net("a", login: login, cipher: cipher).NewProfile("12345678"));

    [Fact]
    public void An_open_network_has_no_key()
    {
        string profile = Net("Cafe", login: 1, cipher: 0).NewProfile("");
        Assert.DoesNotContain("sharedKey", profile);
        Assert.Contains("<authentication>open</authentication><encryption>none</encryption>", profile);
    }
}
