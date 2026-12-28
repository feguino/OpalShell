using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>The parts of a theme that can be set by hand.</summary>
public enum Adjustable { IconSize, Spacing, Magnification, AnimationMs, Transparency, BarTransparency, BarItemSize, BarItemSpace }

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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? BarItemSize { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? BarItemSpace { get; init; }

    [JsonIgnore] public bool Any => this != new Adjustments();

    /// <summary>Those about the background go back to the theme's.</summary>
    public Adjustments WithoutBackground() => this with { Transparency = null, BarTransparency = null, Blur = null };

    /// <summary>Those about the Dock's sizes and timing go back to the theme's.</summary>
    public Adjustments WithoutSizes() => this with { IconSize = null, Spacing = null, Magnification = null, AnimationMs = null };

    /// <summary>Those about the menu bar's sizes go back to the theme's.</summary>
    public Adjustments WithoutBarSizes() => this with { BarItemSize = null, BarItemSpace = null };

    public Adjustments With(Adjustable measure, double value) => measure switch
    {
        Adjustable.IconSize => this with { IconSize = value },
        Adjustable.Spacing => this with { Spacing = value },
        Adjustable.Magnification => this with { Magnification = value },
        Adjustable.AnimationMs => this with { AnimationMs = value },
        Adjustable.Transparency => this with { Transparency = value },
        Adjustable.BarTransparency => this with { BarTransparency = value },
        Adjustable.BarItemSize => this with { BarItemSize = value },
        Adjustable.BarItemSpace => this with { BarItemSpace = value },
        _ => this,
    };

    public Theme Apply(Theme t) => Any ? (t with
    {
        IconSize = IconSize ?? t.IconSize, Spacing = Spacing ?? t.Spacing,
        Magnification = Magnification ?? t.Magnification, AnimationMs = AnimationMs ?? t.AnimationMs, Blur = Blur ?? t.Blur,
        BarItemSize = BarItemSize ?? t.BarItemSize, BarItemSpace = BarItemSpace ?? t.BarItemSpace,
    }).WithTransparency(Transparency, BarTransparency).Limited() : t;
}
