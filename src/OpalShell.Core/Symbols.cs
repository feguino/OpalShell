using static System.FormattableString;

namespace OpalShell.Core;

/// <summary>
/// OpalShell's own symbols for the menu bar, its panels and menus, and the launcher: lines of 1.5 with round ends on a
/// square of 24. Each has the character of the same symbol in Windows' font "Segoe Fluent Icons", which is used for any
/// character without a drawing here.
/// </summary>
public static class Symbols
{
    public const string Font = "Segoe Fluent Icons";
    /// <summary>For a PC that runs on mains power only. Windows' font doesn't use this character.</summary>
    public const char Plug = '\uF8E8';
    const double Unlit = 0.32;

    const string Speaker = "M3 10.5v3a1.5 1.5 0 0 0 1.5 1.5H7l4.2 3.7a1.1 1.1 0 0 0 1.8-.8V6.1a1.1 1.1 0 0 0-1.8-.8L7 9H4.5A1.5 1.5 0 0 0 3 10.5z";
    const string Slash = "M3.5 3.5l17 17", Cross = "M5.5 5.5l13 13m0-13l-13 13", Minus = "M5 12h14";
    const string Loop = "M17 2.5l3 3-3 3M20 5.5H8A4.5 4.5 0 0 0 3.5 10v1.5M7 21.5l-3-3 3-3M4 18.5h12a4.5 4.5 0 0 0 4.5-4.5v-1.5";

    const string Cloud = "M7 18.5a4.25 4.25 0 0 1-.4-8.48 5.75 5.75 0 0 1 11.1 1.1 3.75 3.75 0 0 1-.7 7.38z", HighCloud = "M7 14.5a4.25 4.25 0 0 1-.4-8.48 5.75 5.75 0 0 1 11.1 1.1 3.75 3.75 0 0 1-.7 7.38z", LowCloud = "M9.5 20.5a3.75 3.75 0 0 1-.35-7.48 5 5 0 0 1 9.65 1 3.3 3.3 0 0 1-.6 6.48z";
    static readonly string Microphone = Box(8.5, 2.5, 7, 12, 3.5) + "M5 11.5a7 7 0 0 0 14 0M12 18.5v3";
    static readonly string Globe = Ring(12, 12, 9) + "M3 12h18M12 3c-5 5-5 13 0 18M12 3c5 5 5 13 0 18";
    static readonly string Eye = "M2.5 12c2-4 5.5-6.5 9.5-6.5c4 0 7.5 2.5 9.5 6.5c-2 4-5.5 6.5-9.5 6.5c-4 0-7.5-2.5-9.5-6.5z" + Ring(12, 12, 3);
    static readonly string Laptop = Box(4.5, 4.5, 15, 11, 3) + "M2.5 19.5h19";

    static readonly Dictionary<char, SymbolPart[]> all = Create();

    /// <summary>Every character with a drawing.</summary>
    public static IEnumerable<char> All => all.Keys;

    public static IReadOnlyList<SymbolPart>? Find(string text) => text.Length == 1 && all.TryGetValue(text[0], out SymbolPart[]? parts) ? parts : null;

    static Dictionary<char, SymbolPart[]> Create()
    {
        var symbols = new Dictionary<char, SymbolPart[]>
        {
            // the menu bar
            ['\uEEA1'] = [new(Box(5.5, 5.5, 13, 13, 3.5) + Box(9.5, 9.5, 5, 5, 1.25) + "M9 2.5v3M15 2.5v3M9 18.5v3M15 18.5v3M2.5 9h3M2.5 15h3M18.5 9h3M18.5 15h3")], // processor
            ['\uEEA0'] = [new(Box(2, 5.5, 20, 10.5, 2.5) + "M7 9v3.5M12 9v3.5M17 9v3.5M4.75 16v3M9.5 16v3M14.5 16v3M19.25 16v3")], // memory
            ['\uEDA2'] = [new(Box(2.5, 4.5, 19, 15, 4) + "M2.5 13h19M6.5 16.25h4M17.25 16.25h0")], // drive
            ['\uE74B'] = [new("M12 4.5v15M6.5 14l5.5 5.5 5.5-5.5")], // down, for the network speed
            ['\uE74A'] = [new("M12 19.5v-15M6.5 10l5.5-5.5 5.5 5.5")], // up
            [Plug] = [new("M9 2.5v5M15 2.5v5M6.5 7.5h11a1 1 0 0 1 1 1V11a6.5 6.5 0 0 1-13 0V8.5a1 1 0 0 1 1-1zM12 17.5v4")],
            ['\uE702'] = [new("M7 7.5l10 9-5 4.5V3l5 4.5-10 9")], // Bluetooth
            ['\uE706'] = [new(Ring(12, 12, 4) + "M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.3 5.3l1.4 1.4M17.3 17.3l1.4 1.4M18.7 5.3l-1.4 1.4M6.7 17.3l-1.4 1.4")], // brightness
            ['\uE839'] = [new(Box(8.5, 3, 7, 6, 2) + Box(2.5, 15, 7, 6, 2) + Box(14.5, 15, 7, 6, 2) + "M12 9v3M6 15v-1a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v1")], // cable
            ['\uEC3B'] = [new(Globe)], // another network
            ['\uF384'] = [new(Globe, Strength: 0.7), new(Slash, Gap: true)], // no network
            ['\uE70D'] = [new("M6 9.5l6 6 6-6")], // hidden icons
            ['\uE720'] = [new(Microphone)],
            ['\uEC54'] = [new(Microphone), new(Slash, Gap: true)],
            ['\uE714'] = [new(Box(2.5, 6, 13, 12, 3.5) + "M15.5 10.5l4.2-2.8a1.2 1.2 0 0 1 1.8 1v6.6a1.2 1.2 0 0 1-1.8 1l-4.2-2.8")], // camera
            ['\uE916'] = [new(Ring(12, 13.5, 8) + "M12 9.5v4l2.5 1.5M9.5 2.5h5")], // timer
            ['\uEA8F'] = [new("M12 3a6.5 6.5 0 0 0-6.5 6.5v3.2L4 15.6a1 1 0 0 0 .9 1.4h14.2a1 1 0 0 0 .9-1.4l-1.5-2.9V9.5A6.5 6.5 0 0 0 12 3zM9.5 20a3 3 0 0 0 5 0")], // notifications
            ['\uE8D6'] = [new("M9 17.5V6.5a2 2 0 0 1 1.6-2l6.8-1.4a1.3 1.3 0 0 1 1.6 1.3v11.1" + Ring(6.25, 17.5, 2.75) + Ring(16.25, 15.5, 2.75))], // music

            // the weather. The sun and the moon are those of the brightness and the night light. Windows' font has no other characters for it, so these are some it doesn't use
            ['\uE753'] = [new(Cloud)],
            ['\uF8E0'] = [new("M5.2 10.1a3.5 3.5 0 1 1 6.16-3.08M8 1.5v1.25M1.5 8h1.25M3.4 3.4l.9 .9M12.6 3.4l-.9 .9"), new(LowCloud)], // sun and clouds
            ['\uF8E1'] = [new("M5 10.6a4.6 4.6 0 0 1 2.2-8.4a4 4 0 0 0 4.9 4.9"), new(LowCloud)], // moon and clouds
            ['\uF8E2'] = [new(HighCloud), new("M5 18h14M7.5 21.5h9")], // fog
            ['\uF8E3'] = [new(HighCloud), new("M9.5 18l-.6 2M14.5 18l-.6 2")], // drizzle
            ['\uF8E4'] = [new(HighCloud), new("M8.5 17.75l-1.2 4M12.5 17.75l-1.2 4M16.5 17.75l-1.2 4")], // rain
            ['\uF8E5'] = [new(HighCloud), new("M8.5 17.75l-1.2 4M12 19.75h0M16.5 17.75l-1.2 4")], // sleet
            ['\uF8E6'] = [new(HighCloud), new("M8 18h0M12 18h0M16 18h0M10 21.5h0M14 21.5h0")], // snow
            ['\uF8E7'] = [new(HighCloud), new("M13 16.75l-2.5 2.75h3.25l-2.5 2.75")], // storm

            // sound
            ['\uE74F'] = [new(Speaker + "M16.5 9.5l5 5m0-5l-5 5")],
            ['\uE992'] = Sound(Unlit, Unlit), ['\uE993'] = Sound(1, Unlit), ['\uE994'] = Sound(1, 0.65), ['\uE995'] = Sound(1, 1), ['\uE767'] = Sound(1, 1),
            ['\uE7F4'] = [new(Box(2.5, 3.5, 19, 13, 3.5) + "M12 16.5v4M8 20.5h8")], // screen
            ['\uE7F5'] = [new(Box(5.5, 2.5, 13, 19, 4) + Ring(12, 14.5, 3.25) + "M12 6.75h0")], // speaker
            ['\uE7F6'] = [new("M3.5 15.5V12a8.5 8.5 0 0 1 17 0v3.5" + Box(3.5, 13.5, 4, 7, 2) + Box(16.5, 13.5, 4, 7, 2))], // headphones
            ['\uE95B'] = [new("M3.5 14v-3a8.5 8.5 0 0 1 17 0v3" + Box(3.5, 11.5, 4, 7, 2) + Box(16.5, 11.5, 4, 7, 2) + "M18.5 18.5a3 3 0 0 1-3 3H13")], // headset
            ['\uE717'] = [new("M8.2 3.6l1.6 3.3a2 2 0 0 1-.4 2.3l-1.2 1.2a12 12 0 0 0 5.4 5.4l1.2-1.2a2 2 0 0 1 2.3-.4l3.3 1.6a1.2 1.2 0 0 1 .6 1.3c-.5 2.2-2.2 3.4-4.3 3.4C9.8 20.5 3.5 14.2 3.5 7.3c0-2.1 1.2-3.8 3.4-4.3a1.2 1.2 0 0 1 1.3.6z")], // calls
            ['\uE770'] = [new(Laptop)], // Windows' own sounds
            ['\uECAA'] = [new(Box(3.5, 4, 17, 16, 4) + "M3.5 9.5h17M7 6.75h0")], // an app

            // music
            ['\uE768'] = [new("M7 5.2v13.6a1.6 1.6 0 0 0 2.4 1.4l11-6.8a1.6 1.6 0 0 0 0-2.8l-11-6.8A1.6 1.6 0 0 0 7 5.2z")],
            ['\uE769'] = [new(Box(5.5, 4, 4.5, 16, 1.75) + Box(14, 4, 4.5, 16, 1.75))],
            ['\uE893'] = [new("M5 6v12a1.3 1.3 0 0 0 2.1 1l8-6a1.3 1.3 0 0 0 0-2l-8-6A1.3 1.3 0 0 0 5 6zM19 5v14")],
            ['\uE892'] = [new("M19 6v12a1.3 1.3 0 0 1-2.1 1l-8-6a1.3 1.3 0 0 1 0-2l8-6A1.3 1.3 0 0 1 19 6zM5 5v14")],
            ['\uE8B1'] = [new("M3 7h2c5.5 0 7.5 10 13 10h3M3 17h2c2 0 3.5-1.3 4.7-3M14 9.8c1.2-1.6 2.4-2.8 4-2.8h3M18.5 4.5L21 7l-2.5 2.5M18.5 14.5L21 17l-2.5 2.5")], // mixed
            ['\uE8EE'] = [new(Loop)],
            ['\uE8ED'] = [new(Loop + "M10.8 10.6l1.6-1.1v5")], // the same again

            // networks and devices
            ['\uE872'] = Wifi(0), ['\uE873'] = Wifi(1), ['\uE874'] = Wifi(2), ['\uE701'] = Wifi(3),
            ['\uE88A'] = [new("M8.5 8.5a5 5 0 0 0 0 7M15.5 8.5a5 5 0 0 1 0 7M5.3 5.3a9.5 9.5 0 0 0 0 13.4M18.7 5.3a9.5 9.5 0 0 1 0 13.4"), new(Ring(12, 12, 1.4), Solid: true)], // hotspot
            ['\uE765'] = [new(Box(2, 5.5, 20, 13, 3.5) + "M6.5 9.75h0M10.2 9.75h0M13.8 9.75h0M17.5 9.75h0M8.5 14.25h7")], // keyboard
            ['\uE962'] = [new(Box(6, 2.5, 12, 19, 6) + "M12 6.5V10")], // mouse
            ['\uE7FC'] = [new("M7.5 6.5h9a5 5 0 0 1 4.9 4.1l.9 5a2.7 2.7 0 0 1-4.7 2.2l-2.1-2.3h-7l-2.1 2.3a2.7 2.7 0 0 1-4.7-2.2l.9-5a5 5 0 0 1 4.9-4.1zM8.5 9.5v3M7 11h3M15.5 11h0")], // controller
            ['\uE8EA'] = [new(Box(6.5, 2.5, 11, 19, 3.5) + "M11 18.25h2")], // phone
            ['\uE7F8'] = [new(Laptop)],

            // what can be done
            ['\uE713'] = [new(Cog() + Ring(12, 12, 3))], // settings
            ['\uE9E9'] = [new("M3 7h9.5M17.5 7H21M3 17h3.5M11.5 17H21" + Ring(15, 7, 2.5) + Ring(9, 17, 2.5))], // levels
            ['\uE9D9'] = [new("M2.5 12h4l3-8 5 16 3-8h4")], // activity
            ['\uE946'] = [new(Ring(12, 12, 9) + "M12 11v5.5M12 7.75h0")], // about
            ['\uE7B3'] = [new(Eye)],
            ['\uED1A'] = [new(Eye), new(Slash, Gap: true)], // hide
            ['\uE73E'] = [new("M4 12.5l5 5L20 6.5")],
            ['\uE710'] = [new(Minus + "M12 5v14")],
            ['\uE738'] = [new(Minus)],
            ['\uE711'] = [new(Cross)],
            ['\uE8BB'] = [new(Cross)],
            ['\uE712'] = [new(Ring(5, 12, 1.4) + Ring(12, 12, 1.4) + Ring(19, 12, 1.4), Solid: true)], // more
            ['\uE921'] = [new(Minus)], // minimize
            ['\uE922'] = [new(Box(4.5, 4.5, 15, 15, 3.5))], // maximize
            ['\uE923'] = [new(Box(3.5, 7.5, 13, 13, 3) + "M8 7.5v-1a3 3 0 0 1 3-3h6.5a3 3 0 0 1 3 3V13a3 3 0 0 1-3 3h-1")], // restore
            ['\uE8A7'] = [new("M13.5 3.5h7v7M20.5 3.5L11 13M18.5 14v3a3.5 3.5 0 0 1-3.5 3.5H7A3.5 3.5 0 0 1 3.5 17V9A3.5 3.5 0 0 1 7 5.5h3")], // open
            ['\uE896'] = [new("M12 3v11.5M7 10l5 5 5-5M3.5 17v.5a3 3 0 0 0 3 3h11a3 3 0 0 0 3-3V17")], // download
            ['\uE863'] = [new("M6 18C2.5 10 9 4.5 20 4.5c.5 10.5-6 16.5-14 13.5M3.5 21c2-5 5.5-8.5 10-10.5")], // battery saver
            ['\uE76B'] = [new("M16 4l-8 8 8 8")],
            ['\uE76C'] = [new("M8 4l8 8-8 8")],
            ['\uE72B'] = [new("M20 12H4M10 6l-6 6 6 6")],
            ['\uE72A'] = [new("M4 12h16M14 6l6 6-6 6")],

            // the launcher
            ['\uE721'] = [new(Ring(11, 11, 7.5) + "M16.5 16.5L21 21")], // search
            ['\uE71D'] = [new(Box(3.5, 3.5, 7, 7, 2.25) + Box(13.5, 3.5, 7, 7, 2.25) + Box(3.5, 13.5, 7, 7, 2.25) + Box(13.5, 13.5, 7, 7, 2.25))], // all apps
            ['\uE8B7'] = [new("M2.5 7v10A3.5 3.5 0 0 0 6 20.5h12a3.5 3.5 0 0 0 3.5-3.5v-6.5A3.5 3.5 0 0 0 18 7h-4.5a2.5 2.5 0 0 1-2-1l-.9-1.2A3.2 3.2 0 0 0 8 3.5H6A3.5 3.5 0 0 0 2.5 7z")], // folder
            ['\uE70F'] = [new("M16.2 3.8L4.9 15.1a2 2 0 0 0-.5 1l-.9 4.4 4.4-.9a2 2 0 0 0 1-.5L20.2 7.8a1.9 1.9 0 0 0 0-2.7l-1.3-1.3a1.9 1.9 0 0 0-2.7 0zM14 6l4 4")], // pencil
            ['\uE77B'] = [new(Ring(12, 7.5, 4) + "M4.5 20.5c0-3.6 3.2-5.5 7.5-5.5c4.3 0 7.5 1.9 7.5 5.5")], // person
            ['\uE7E8'] = [new("M12 2.5v9M7.2 5.8a8.5 8.5 0 1 0 9.6 0")], // power
            ['\uE72E'] = [new(Box(4.5, 10, 15, 11, 3.5) + "M8 10V7a4 4 0 0 1 8 0v3M12 14.5v2")], // lock
            ['\uF3B1'] = [new("M10 3.5H7A3.5 3.5 0 0 0 3.5 7v10A3.5 3.5 0 0 0 7 20.5h3M9.5 12H21M16.5 7.5L21 12l-4.5 4.5")], // sign out
            ['\uE708'] = [new("M20.5 14.2A8.7 8.7 0 1 1 9.8 3.5a7 7 0 0 0 10.7 10.7z")], // sleep, night light
            ['\uE74E'] = [new("M12 3v18M4.2 7.5l15.6 9M19.8 7.5l-15.6 9M9.5 4.5L12 7l2.5-2.5M9.5 19.5L12 17l2.5 2.5")], // hibernate
            ['\uE72C'] = [new("M20 12a8 8 0 1 1-2.5-5.8L20 8.5M20 3.5v5h-5")], // restart
        };
        for (int tenth = 0; tenth <= 10; tenth++)
        {
            symbols[Battery(tenth, false)] = Cell(tenth, false);
            symbols[Battery(tenth, true)] = Cell(tenth, true);
        }
        return symbols;
    }

    /// <summary>The character for a battery.</summary>
    /// <param name="tenth">How full, from 0 to 10.</param>
    public static char Battery(int tenth, bool charging) => (tenth, charging) switch
    {
        (10, false) => '\uE83F', (10, true) => '\uEA93', (9, true) => '\uE83E', (_, true) => (char)('\uE85A' + tenth), _ => (char)('\uE850' + tenth),
    };

    static SymbolPart[] Cell(int tenth, bool charging)
    {
        List<SymbolPart> parts = [new(Box(2, 6.5, 17.5, 11, 3.5) + "M22 10.75v2.5")];
        double width = 13 * tenth / 10.0;
        if (tenth > 0) parts.Add(new(Box(4.25, 8.75, width, 6.5, Math.Min(1.5, width / 2)), Solid: true, Strength: charging ? 0.45 : 1));
        if (charging) parts.Add(new("M12 5.5l-4.8 7.3h3.1L9.5 18.5l4.8-7.3h-3.1z", Solid: true, Gap: true));
        return [.. parts];
    }

    static SymbolPart[] Sound(double near, double far) => [new(Speaker), new("M16 9.3a4 4 0 0 1 0 5.4", Strength: near), new("M18.7 6.6a7.8 7.8 0 0 1 0 10.8", Strength: far)];

    static SymbolPart[] Wifi(int waves) =>
    [
        new(Ring(12, 18.5, 1.3), Solid: true),
        new("M8.5 15a5 5 0 0 1 7 0", Strength: waves > 0 ? 1 : Unlit), new("M5.4 11.6a9.5 9.5 0 0 1 13.2 0", Strength: waves > 1 ? 1 : Unlit), new("M2.3 8.2a14 14 0 0 1 19.4 0", Strength: waves > 2 ? 1 : Unlit),
    ];

    static string Ring(double x, double y, double r) => Invariant($"M{x - r} {y}a{r} {r} 0 1 1 {2 * r} 0a{r} {r} 0 1 1 {-2 * r} 0z");

    static string Box(double x, double y, double width, double height, double r) =>
        Invariant($"M{x + r} {y}H{x + width - r}a{r} {r} 0 0 1 {r} {r}V{y + height - r}a{r} {r} 0 0 1 {-r} {r}H{x + r}a{r} {r} 0 0 1 {-r} {-r}V{y + r}a{r} {r} 0 0 1 {r} {-r}z");

    /// <summary>A wheel with eight soft teeth.</summary>
    static string Cog() => "M" + string.Join("L", Enumerable.Range(0, 96).Select(i =>
    {
        double turn = i / 96.0 * Math.Tau, r = 8.5 + Math.Cos(8 * turn);
        return Invariant($"{12 + r * Math.Cos(turn):0.###} {12 + r * Math.Sin(turn):0.###}");
    })) + "z";
}
