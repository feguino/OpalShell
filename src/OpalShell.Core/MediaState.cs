namespace OpalShell.Core;

public enum MediaRepeat { Off, All, One }

/// <summary>What a music or video player is playing, as it told Windows.</summary>
/// <param name="Position">Where it was at the moment At.</param>
/// <param name="At">Players tell only now and then. The default if this one didn't say when.</param>
public sealed record MediaState(string Title, string Artist, bool Playing, TimeSpan Length = default, TimeSpan Position = default, DateTimeOffset At = default, double Rate = 1)
{
    public string Album { get; init; } = "";
    public bool CanToggle { get; init; }
    public bool CanPrevious { get; init; }
    public bool CanNext { get; init; }
    public bool CanSeek { get; init; }
    public bool CanShuffle { get; init; }
    public bool Shuffle { get; init; }
    public bool CanRepeat { get; init; }
    public MediaRepeat Repeat { get; init; }

    /// <summary>What the repeat button goes to.</summary>
    public MediaRepeat NextRepeat => Repeat switch { MediaRepeat.Off => MediaRepeat.All, MediaRepeat.All => MediaRepeat.One, _ => MediaRepeat.Off };

    /// <summary>Not for a live broadcast, which has no end.</summary>
    public bool HasSlider => CanSeek && Length > TimeSpan.Zero;

    /// <summary>The title, with who made it if that is known.</summary>
    public string Text => Artist == "" ? Title : $"{Title} \u00B7 {Artist}";

    /// <summary>Where it is now, worked out from what the player said last.</summary>
    public TimeSpan PositionAt(DateTimeOffset now)
    {
        TimeSpan at = Position;
        if (Playing && At.Year > 2000 && now > At && Rate is > 0 and < 100) at += (now - At) * Rate;
        return at < TimeSpan.Zero ? TimeSpan.Zero : at > Length ? Length : at;
    }

    /// <summary>How much of it has been played, from 0 to 1.</summary>
    public double ShareAt(DateTimeOffset now) => Length <= TimeSpan.Zero ? 0 : PositionAt(now) / Length;

    /// <summary>In hundredths of the length, for a slider.</summary>
    public int PartAt(DateTimeOffset now) => (int)Math.Round(100 * ShareAt(now));

    /// <summary>The place that a slider's value stands for.</summary>
    public TimeSpan PlaceOf(int part) => Length * (Math.Clamp(part, 0, 100) / 100.0);

    /// <summary>A title as it can be shown. Web pages choose their own, so it can be anything.</summary>
    public static string Tidy(string? text) => Foreign.Name(text, 200);

    /// <summary>Such as 3:07 or 1:02:45.</summary>
    public static string Clock(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
}
