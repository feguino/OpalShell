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
        throw new JsonException($"'{text}' is not a colour. Use #RRGGBB or #AARRGGBB.");
    }

    public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}

sealed class ArgbConverter : JsonConverter<Argb>
{
    public override Argb Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        Argb.Parse(reader.TokenType == JsonTokenType.String ? reader.GetString()! : "");
    public override void Write(Utf8JsonWriter writer, Argb value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

/// <summary>Appearance only: sizes in device-independent pixels, colours and timing. The defaults match the Opal theme.</summary>
public sealed record Theme
{
    public string Name { get; init; } = "Opal";
    public double IconSize { get; init; } = 46;
    public double Spacing { get; init; } = 10;
    public double Padding { get; init; } = 10;
    public double BottomMargin { get; init; } = 10;
    public double CornerRadius { get; init; } = 20;
    /// <summary>Size of the icon under the pointer: 1 = no magnification.</summary>
    public double Magnification { get; init; } = 1.55;
    /// <summary>How far the effect reaches, in icons.</summary>
    public double MagnificationRange { get; init; } = 2.6;
    public double AnimationMs { get; init; } = 180;
    public IReadOnlyList<Argb> Tint { get; init; } = [Argb.Parse("#A61B2036")];
    public IReadOnlyList<Argb> Border { get; init; } = [Argb.Parse("#B08FD8FF")];
    public Argb Indicator { get; init; } = Argb.Parse("#C0FFFFFF");
    public Argb ActiveIndicator { get; init; } = Argb.Parse("#FFA8E6FF");
    public Argb Separator { get; init; } = Argb.Parse("#40FFFFFF");
    public Argb Label { get; init; } = Argb.Parse("#FFF4F6FF");
    public Argb LabelBackground { get; init; } = Argb.Parse("#F0232840");

    public Argb Badge { get; init; } = Argb.Parse("#FFD92D3A");
    public Argb BadgeText { get; init; } = Argb.Parse("#FFFFFFFF");

    /// <summary>A theme with light text is a dark theme.</summary>
    [JsonIgnore] public bool IsDark => Brightness(Label) > Brightness(LabelBackground);

    /// <summary>The same sizes in the colours of a Windows contrast theme, with nothing see-through.</summary>
    public Theme WithContrast(Argb back, Argb text, Argb highlight) => this with
    {
        Tint = [back], Border = [text], Indicator = text, ActiveIndicator = highlight, Separator = text, Label = text, LabelBackground = back,
        Badge = text, BadgeText = back,
    };

    public double Get(Adjustable measure) => measure switch
    {
        Adjustable.IconSize => IconSize, Adjustable.Spacing => Spacing, Adjustable.Magnification => Magnification, _ => AnimationMs,
    };

    /// <summary>The values the dock can use.</summary>
    public static (double Min, double Max) Range(Adjustable measure) => measure switch
    {
        Adjustable.IconSize => (24, 128), Adjustable.Spacing => (0, 40), Adjustable.Magnification => (1, 2.5), _ => (1, 1000),
    };

    static double Limit(double value, Adjustable measure) => Math.Clamp(value, Range(measure).Min, Range(measure).Max);

    static double Brightness(Argb c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

    public static Theme Parse(string json) =>
        (JsonSerializer.Deserialize<Theme>(json, Json.Options) ?? throw new JsonException("The theme is empty.")).Limited();

    public string ToJson() => JsonSerializer.Serialize(this, Json.Options);

    /// <summary>Keeps hand-edited values inside a range the dock can draw.</summary>
    internal Theme Limited() => this with
    {
        Name = string.IsNullOrWhiteSpace(Name) ? "Untitled" : new string(Name.Trim().Where(c => !char.IsControl(c)).Take(40).ToArray()),
        IconSize = Limit(IconSize, Adjustable.IconSize),
        Spacing = Limit(Spacing, Adjustable.Spacing),
        Padding = Math.Clamp(Padding, 4, 40),
        BottomMargin = Math.Clamp(BottomMargin, 0, 200),
        CornerRadius = Math.Clamp(CornerRadius, 0, 64),
        Magnification = Limit(Magnification, Adjustable.Magnification),
        MagnificationRange = Math.Clamp(MagnificationRange, 1, 6),
        AnimationMs = Limit(AnimationMs, Adjustable.AnimationMs),
        Tint = Tint is { Count: > 0 and <= 16 } ? Tint : new Theme().Tint,
        Border = Border is { Count: > 0 and <= 16 } ? Border : new Theme().Border,
    };
}
