namespace OpalShell.Core;

/// <summary>
/// A timer that counts down. "Now" is always the time since Windows started, in milliseconds: it goes on while the PC sleeps,
/// and doesn't change when someone sets the clock.
/// </summary>
/// <param name="Length">What was asked for, with what was added later.</param>
/// <param name="End">When it is over, unless it is paused.</param>
/// <param name="Rest">What is left while it is paused.</param>
public sealed record Countdown(TimeSpan Length, long End, TimeSpan? Rest = null)
{
    public const int MostMinutes = 24 * 60;

    public static Countdown Start(TimeSpan length, long now) => new(length, now + (long)length.TotalMilliseconds);

    public bool Paused => Rest != null;

    public TimeSpan Left(long now) => Rest ?? TimeSpan.FromMilliseconds(Math.Max(0, End - now));

    public bool IsOver(long now) => Left(now) == TimeSpan.Zero;

    /// <summary>What is left of all of it, from 1 to 0.</summary>
    public double Part(long now) => Length <= TimeSpan.Zero ? 0 : Math.Clamp(Left(now) / Length, 0, 1);

    public Countdown Pause(long now) => IsOver(now) ? this : this with { Rest = Left(now) };

    public Countdown Resume(long now) => Rest is { } rest ? new(Length, now + (long)rest.TotalMilliseconds) : this;

    /// <summary>Never more than a day in all.</summary>
    public Countdown Add(TimeSpan more, long now)
    {
        TimeSpan room = TimeSpan.FromMinutes(MostMinutes) - Left(now);
        if (more > room) more = room;
        return Rest is { } rest ? this with { Length = Length + more, Rest = rest + more } : new(Length + more, Math.Max(End, now) + (long)more.TotalMilliseconds);
    }

    /// <summary>What is left, as 4:59. It says 0:00 only when it is over.</summary>
    public string Text(long now) => MediaState.Clock(TimeSpan.FromSeconds(Math.Ceiling(Left(now).TotalSeconds)));

    /// <summary>How long that text stays right, in milliseconds.</summary>
    public int UntilNextSecond(long now) => (int)(Left(now).TotalMilliseconds - 1) % 1000 + 1;

    /// <summary>Minutes typed as a number: one more digit, or the same if that would be too long.</summary>
    public static string Type(string typed, int digit) => int.Parse(typed + digit) is var minutes and > 0 && minutes <= MostMinutes ? minutes.ToString() : typed;
}
