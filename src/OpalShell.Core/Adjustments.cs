using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>The parts of a theme that can be set by hand.</summary>
public enum Adjustable { IconSize, Spacing, Magnification, AnimationMs, Transparency, BarTransparency }

/// <summary>The user's own sizes, timing and background, used instead of the theme's. Null: as in the theme.</summary>
public sealed record Adjustments
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? IconSize { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Spacing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Magnification { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? AnimationMs { get; init; }
    /// <summary>How see-through the Dock is, from 0 to 100.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Transparency { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? BarTransparency { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Blur { get; init; }

    [JsonIgnore] public bool Any => this != new Adjustments();

    /// <summary>Those about the background go back to the theme's.</summary>
    public Adjustments WithoutBackground() => this with { Transparency = null, BarTransparency = null, Blur = null };

    /// <summary>Those about sizes and timing go back to the theme's.</summary>
    public Adjustments WithoutSizes() => new() { Transparency = Transparency, BarTransparency = BarTransparency, Blur = Blur };

    public Adjustments With(Adjustable measure, double value) => measure switch
    {
        Adjustable.IconSize => this with { IconSize = value },
        Adjustable.Spacing => this with { Spacing = value },
        Adjustable.Magnification => this with { Magnification = value },
        Adjustable.AnimationMs => this with { AnimationMs = value },
        Adjustable.Transparency => this with { Transparency = value },
        Adjustable.BarTransparency => this with { BarTransparency = value },
        _ => this,
    };

    public Theme Apply(Theme t) => Any ? (t with
    {
        IconSize = IconSize ?? t.IconSize, Spacing = Spacing ?? t.Spacing,
        Magnification = Magnification ?? t.Magnification, AnimationMs = AnimationMs ?? t.AnimationMs, Blur = Blur ?? t.Blur,
    }).WithTransparency(Transparency, BarTransparency).Limited() : t;
}
