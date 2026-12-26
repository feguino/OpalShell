using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>The parts of a theme that can be set by hand.</summary>
public enum Adjustable { IconSize, Spacing, Magnification, AnimationMs }

/// <summary>The user's own sizes and timing, used instead of the theme's. Null: as in the theme.</summary>
public sealed record Adjustments
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? IconSize { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Spacing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Magnification { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? AnimationMs { get; init; }

    [JsonIgnore] public bool Any => this != new Adjustments();

    public Adjustments With(Adjustable measure, double value) => measure switch
    {
        Adjustable.IconSize => this with { IconSize = value },
        Adjustable.Spacing => this with { Spacing = value },
        Adjustable.Magnification => this with { Magnification = value },
        Adjustable.AnimationMs => this with { AnimationMs = value },
        _ => this,
    };

    public Theme Apply(Theme t) => Any ? (t with
    {
        IconSize = IconSize ?? t.IconSize, Spacing = Spacing ?? t.Spacing,
        Magnification = Magnification ?? t.Magnification, AnimationMs = AnimationMs ?? t.AnimationMs,
    }).Limited() : t;
}
