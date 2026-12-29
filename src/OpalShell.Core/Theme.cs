using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpalShell.Core;

[JsonConverter(typeof(ArgbConverter))]
public readonly record struct Argb(byte A, byte R, byte G, byte B)
{
    public static Argb Parse(string text)
    {
        if (text is ['#', .. var hex] && hex.Length is 6 or 8
            && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v))
        {
            if (hex.Length == 6) v |= 0xFF000000;
            return new((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }
        throw new JsonException($"'{text}' is not a color. Use #RRGGBB or #AARRGGBB.");
    }

    public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}

sealed class ArgbConverter : JsonConverter<Argb>
{
    public override Argb Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        Argb.Parse(reader.TokenType == JsonTokenType.String ? reader.GetString()! : "");
    public override void Write(Utf8JsonWriter writer, Argb value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

/// <summary>Appearance only: sizes in device-independent pixels, colors and timing. The defaults match the Opal theme.</summary>
public sealed record Theme
{
    public string Name { get; set; } = "Opal";
    public double IconSize { get; set; } = 40;
    public double Spacing { get; set; } = 10;
    public double Padding { get; set; } = 10;
    public double BottomMargin { get; set; } = 10;
    public double CornerRadius { get; set; } = 20;
    /// <summary>Size of the icon under the pointer: 1 = no magnification.</summary>
    public double Magnification { get; set; } = 1.55;
    /// <summary>How far the effect reaches, in icons.</summary>
    public double MagnificationRange { get; set; } = 2.6;
    public double AnimationMs { get; set; } = 180;
    public IReadOnlyList<Argb> Tint { get; set; } = [Argb.Parse("#A61B2036")];
    public IReadOnlyList<Argb> Border { get; set; } = [Argb.Parse("#B08FD8FF")];
    /// <summary>The tint and border change color from top to bottom instead of from left to right.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Vertical { get; set; }
    /// <summary>The colors of everything that opens: the launcher, panels and Settings. Also of the menu bar, unless that has its own. Without them, the label's background.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<Argb>? Surface { get; set; }
    /// <summary>The menu bar's own colors, from top to bottom.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<Argb>? BarTint { get; set; }
    /// <summary>The line below the menu bar. Without it, that is like the Dock's border.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<Argb>? BarBorder { get; set; }
    /// <summary>The menu bar's icons, or null for 16. Its texts keep their proportion to them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? BarItemSize { get; set; }
    /// <summary>Between the menu bar's items, or null for 8. It doesn't change the bar's height.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? BarItemSpace { get; set; }
    /// <summary>What is behind OpalShell's windows is blurred. Without it, it is sharp.</summary>
    public bool Blur { get; set; } = true;
    public Argb Indicator { get; set; } = Argb.Parse("#C0FFFFFF");
    public Argb ActiveIndicator { get; set; } = Argb.Parse("#FFA8E6FF");
    /// <summary>The colors of the short line that marks what is in use: the open item of the menu bar, the active app, what is selected in the launcher and in Settings. Without them, the active indicator's color.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<Argb>? Glint { get; set; }
    public Argb Separator { get; set; } = Argb.Parse("#40FFFFFF");
    public Argb Label { get; set; } = Argb.Parse("#FFF4F6FF");
    public Argb LabelBackground { get; set; } = Argb.Parse("#F0232840");

    public Argb Badge { get; set; } = Argb.Parse("#FFD92D3A");
    public Argb BadgeText { get; set; } = Argb.Parse("#FFFFFFFF");

    /// <summary>What Surface comes down to.</summary>
    [JsonIgnore] public IReadOnlyList<Argb> Panel => Surface ?? [LabelBackground];
    /// <summary>What BarTint comes down to.</summary>
    [JsonIgnore] public IReadOnlyList<Argb> Bar => BarTint ?? Panel;
    /// <summary>What Glint comes down to.</summary>
    [JsonIgnore] public IReadOnlyList<Argb> Mark => Glint ?? [ActiveIndicator];
    /// <summary>How much of the label's color is left in a text beside something more important.</summary>
    public const double Quiet = 0.86;
    /// <summary>The ActiveIndicator's color for thin lines on the menu bar, or the label's where that could hardly be seen: the bar may be lighter than the other surfaces.</summary>
    [JsonIgnore] public Argb BarAccent
    {
        get
        {
            Argb bar = Bar[0], back = new(255, Mix(bar.R), Mix(bar.G), Mix(bar.B));
            return Contrast(ActiveIndicator, back) >= 3 ? ActiveIndicator with { A = 255 } : Label with { A = 255 };

            byte Mix(byte part) => (byte)((part * bar.A + 128 * (255 - bar.A)) / 255); // over a wallpaper of medium brightness
        }
    }
    /// <summary>The ActiveIndicator's color for text on a card, moved toward the label's as far as is needed to read it over any wallpaper.</summary>
    [JsonIgnore] public Argb AccentText
    {
        get
        {
            for (int part = 0; part < 10; part++)
            {
                Argb seen = new(255, Toward(ActiveIndicator.R, Label.R, part), Toward(ActiveIndicator.G, Label.G, part), Toward(ActiveIndicator.B, Label.B, part));
                if (Panel.All(p => Contrast(seen, Over(p, 0)) >= 4.5 && Contrast(seen, Over(p, 255)) >= 4.5)) return seen;
            }
            return Label with { A = 255 };

            static byte Toward(byte from, byte to, int part) => (byte)(from + (to - from) * part / 10);
            static Argb Over(Argb card, int behind) => new(255, Mix(card.R, card.A, behind), Mix(card.G, card.A, behind), Mix(card.B, card.A, behind)); // 0 for a black wallpaper, 255 for a white one
            static byte Mix(byte part, byte cover, int behind) => (byte)((part * cover + behind * (255 - cover)) / 255);
        }
    }
    /// <summary>For text and symbols on the ActiveIndicator's color.</summary>
    [JsonIgnore] public Argb OnAccent => Brightness(ActiveIndicator) > 140 ? new(255, 0, 0, 0) : new(255, 255, 255, 255);

    /// <summary>A theme with light text is a dark theme.</summary>
    [JsonIgnore] public bool IsDark => Brightness(Label) > Brightness(LabelBackground);

    /// <summary>With another color for the active app, sliders, switches and what is selected. It is moved toward the text's color as far as is needed to see it.</summary>
    internal Theme WithAccent(Argb accent)
    {
        Argb seen = accent = accent with { A = 255 };
        for (int part = 1; part <= 10 && Contrast(seen, LabelBackground) < 3; part++) seen = new(255, Mix(accent.R, Label.R, part), Mix(accent.G, Label.G, part), Mix(accent.B, Label.B, part));
        return this with { ActiveIndicator = seen, Glint = null };

        static byte Mix(byte from, byte to, int part) => (byte)(from + (to - from) * part / 10);
    }

    /// <summary>From 1, the same, to 21, black on white, as the guidelines for web pages work it out. They ask for 3 or more for symbols.</summary>
    public static double Contrast(Argb a, Argb b)
    {
        double one = Light(a) + 0.05, other = Light(b) + 0.05;
        return Math.Max(one, other) / Math.Min(one, other);

        static double Light(Argb c) => 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        static double Part(byte value) => value <= 10 ? value / 255.0 / 12.92 : Math.Pow((value / 255.0 + 0.055) / 1.055, 2.4);
    }

    /// <summary>The same sizes in the colors of a Windows contrast theme, with nothing see-through.</summary>
    public Theme WithContrast(Argb back, Argb text, Argb highlight) => this with
    {
        Tint = [back], Border = [text], Surface = null, BarTint = null, BarBorder = null, Glint = null, Indicator = text, ActiveIndicator = highlight, Separator = text, Label = text, LabelBackground = back,
        Badge = text, BadgeText = back,
    };

    public double Get(Adjustable measure) => measure switch
    {
        Adjustable.IconSize => IconSize, Adjustable.Spacing => Spacing, Adjustable.Magnification => Magnification,
        Adjustable.Transparency => Transparency(Tint), Adjustable.BarTransparency => Transparency(Bar),
        Adjustable.BarItemSize => BarSizes(1).Size, Adjustable.BarItemSpace => BarSizes(1).Space, _ => AnimationMs,
    };

    public BarMeasures BarSizes(double scale) => new(scale, BarItemSize ?? 16, BarItemSpace ?? 8);

    /// <summary>How see-through the most solid of these colors is, from 0 to 100.</summary>
    static double Transparency(IReadOnlyList<Argb> tint) => Math.Round(100 - tint.Max(c => c.A) / 2.55);

    /// <summary>The colors as see-through as asked, with the differences between them kept as far as there is room.</summary>
    static IReadOnlyList<Argb> See(IReadOnlyList<Argb> tint, double transparency)
    {
        double most = tint.Max(c => c.A), wanted = 255 - Math.Clamp(transparency, 0, 100) * 2.55;
        return tint.Select(c => c with { A = (byte)Math.Round(wanted <= most ? c.A * wanted / Math.Max(most, 1) : 255 - (255 - c.A) * (255 - wanted) / (255 - most)) }).ToList();
    }

    /// <param name="dock">From 0 to 100, or null to leave it.</param>
    internal Theme WithTransparency(double? dock, double? bar) => this with
    {
        Tint = dock is { } d ? See(Tint, d) : Tint, BarTint = bar is { } b ? See(Bar, b) : BarTint,
    };

    /// <summary>The values the dock can use.</summary>
    public static (double Min, double Max) Range(Adjustable measure) => measure switch
    {
        Adjustable.IconSize => (24, 128), Adjustable.Spacing => (0, 40), Adjustable.Magnification => (1, 2.5),
        Adjustable.Transparency or Adjustable.BarTransparency => (0, 100), Adjustable.BarItemSize => (14, 32), Adjustable.BarItemSpace => (4, 24), _ => (1, 1000),
    };

    static double Limit(double value, Adjustable measure) => Math.Clamp(value, Range(measure).Min, Range(measure).Max);

    static double Brightness(Argb c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

    public static Theme Parse(string json) =>
        (JsonSerializer.Deserialize(json, Json.Default.Theme) ?? throw new JsonException("The theme is empty.")).Limited();

    public string ToJson() => JsonSerializer.Serialize(this, Json.Default.Theme);

    /// <summary>Keeps hand-edited values inside a range the dock can draw.</summary>
    internal Theme Limited() => this with
    {
        Name = Foreign.Name(Name, 40) is { Length: > 0 } name ? name : "Untitled",
        IconSize = Limit(IconSize, Adjustable.IconSize),
        Spacing = Limit(Spacing, Adjustable.Spacing),
        Padding = Math.Clamp(Padding, 4, 40),
        BottomMargin = Math.Clamp(BottomMargin, 0, 200),
        CornerRadius = Math.Clamp(CornerRadius, 0, 64),
        Magnification = Limit(Magnification, Adjustable.Magnification),
        MagnificationRange = Math.Clamp(MagnificationRange, 1, 6),
        BarItemSize = BarItemSize is { } size ? Limit(size, Adjustable.BarItemSize) : null,
        BarItemSpace = BarItemSpace is { } space ? Limit(space, Adjustable.BarItemSpace) : null,
        AnimationMs = Limit(AnimationMs, Adjustable.AnimationMs),
        Tint = Tint is { Count: > 0 and <= 16 } ? Tint : new Theme().Tint,
        Border = Border is { Count: > 0 and <= 16 } ? Border : new Theme().Border,
        Surface = Surface is { Count: > 0 and <= 16 } ? Surface : null,
        BarTint = BarTint is { Count: > 0 and <= 16 } ? BarTint : null,
        BarBorder = BarBorder is { Count: > 0 and <= 16 } ? BarBorder : null,
        Glint = Glint is { Count: > 0 and <= 16 } ? Glint : null,
    };
}
