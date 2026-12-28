using System.Text;
using System.Xml.Linq;

namespace OpalShell.Core;

/// <summary>Something that connects this PC to a network, such as its cable.</summary>
/// <param name="Address">Empty if it isn't connected.</param>
/// <param name="InUse">The internet, or what there is of it, comes through it.</param>
public sealed record NetworkAdapter(string Id, string Name, bool Wireless, string Address, bool InUse);

public enum WifiSecurity
{
    /// <summary>Anybody can connect, and read what isn't protected otherwise.</summary>
    Open,
    /// <summary>Anybody can connect, but each connection is protected.</summary>
    Enhanced,
    Password,
    /// <summary>It needs a user name, a certificate, or something that is no longer safe.</summary>
    Other,
}

public enum WifiStep { None, Connecting, WrongPassword, Failed }

/// <summary>A Wi-Fi network nearby.</summary>
/// <param name="Ssid">What identifies it, in hexadecimal: its name may have any bytes.</param>
/// <param name="Signal">0 to 100.</param>
/// <param name="Login">Windows' number for how it is protected.</param>
/// <param name="Cipher">Windows' number for how it is encrypted.</param>
/// <param name="Profile">Windows' name for it if it is saved, or "".</param>
public sealed record WifiNetwork(string Ssid, int Signal, int Login, int Cipher, string Profile, bool Connected)
{
    const string Schema = "http://www.microsoft.com/networking/WLAN/profile/v1";

    public string Name => Foreign.Name(Encoding.UTF8.GetString(Convert.FromHexString(Ssid)), 32) is { Length: > 0 } name ? name : Ssid;
    public bool Known => Profile != "";
    /// <summary>0 to 3.</summary>
    public int Bars => Signal switch { < 25 => 0, < 50 => 1, < 75 => 2, _ => 3 };

    public WifiSecurity Security => Login switch { 1 when Cipher == 0 => WifiSecurity.Open, 10 => WifiSecurity.Enhanced, 4 or 7 or 9 => WifiSecurity.Password, _ => WifiSecurity.Other };

    /// <summary>
    /// Each network once: Windows lists one twice if it is saved. The order stays as it was, so that none moves away from under the
    /// pointer; new ones come below, the strongest first.
    /// </summary>
    public static IReadOnlyList<WifiNetwork> Join(IEnumerable<WifiNetwork> found, IReadOnlyList<WifiNetwork> before)
    {
        var places = before.Select((n, i) => (n.Ssid, i)).ToDictionary(p => p.Ssid, p => p.i);
        return found.Where(n => n.Ssid.Trim('0') != "").GroupBy(n => n.Ssid) // hidden ones have no name, or only zeros
            .Select(same => same.OrderBy(n => !n.Connected).ThenBy(n => !n.Known).First() with { Signal = same.Max(n => n.Signal) })
            .OrderBy(n => !n.Connected).ThenBy(n => places.GetValueOrDefault(n.Ssid, int.MaxValue)).ThenBy(n => !n.Known).ThenByDescending(n => n.Signal).ThenBy(n => n.Ssid, StringComparer.Ordinal).ToList();
    }

    /// <summary>8 to 63 plain characters, or the key itself as 64 hexadecimal digits.</summary>
    public static bool CanBePassword(string text) => text.Length is >= 8 and <= 63 && text.All(c => c is >= ' ' and <= '~') || IsKey(text);
    static bool IsKey(string text) => text.Length == 64 && text.All(char.IsAsciiHexDigit);

    /// <summary>What Windows wants to know to connect to a network that it hasn't saved, or whose password is new. It won't connect by itself
    /// to an open one later, as anybody can give a network the same name.</summary>
    public string NewProfile(string password)
    {
        XNamespace n = Schema;
        var (login, cipher) = Login switch { 4 => ("WPAPSK", Cipher == 2 ? "TKIP" : "AES"), 7 => ("WPA2PSK", Cipher == 2 ? "TKIP" : "AES"), 9 => ("WPA3SAE", "AES"), 10 => ("OWE", "AES"), _ => ("open", "none") };
        return new XElement(n + "WLANProfile",
            new XElement(n + "name", Known ? Profile : Name),
            new XElement(n + "SSIDConfig", new XElement(n + "SSID", new XElement(n + "hex", Ssid))),
            new XElement(n + "connectionType", "ESS"),
            new XElement(n + "connectionMode", Security == WifiSecurity.Open ? "manual" : "auto"),
            new XElement(n + "MSM", new XElement(n + "security",
                new XElement(n + "authEncryption", new XElement(n + "authentication", login), new XElement(n + "encryption", cipher), new XElement(n + "useOneX", "false")),
                Security != WifiSecurity.Password ? null : new XElement(n + "sharedKey", new XElement(n + "keyType", IsKey(password) ? "networkKey" : "passPhrase"), new XElement(n + "protected", "false"), new XElement(n + "keyMaterial", password)))))
            .ToString(SaveOptions.DisableFormatting);
    }
}
