namespace OpalShell.Core;

/// <summary>Turns the wheel into other tracks: one for each gesture, however long a touchpad goes on after it.</summary>
public sealed class TrackWheel
{
    /// <summary>In milliseconds. A gesture ends when nothing has come for this long.</summary>
    const long Pause = 300;
    const int Notch = 2; // of steps

    int sum;
    long? last;
    bool done;

    /// <param name="steps">Two for each notch of a mouse wheel. Above zero when it is turned up.</param>
    /// <param name="at">The time in milliseconds.</param>
    /// <returns>1 for the next track, when turned down. -1 for the previous one. 0 for neither.</returns>
    public int Turn(int steps, long at)
    {
        if (last is not { } before || at - before >= Pause) (sum, done) = (0, false);
        last = at;
        sum += steps;
        if (done || Math.Abs(sum) < Notch) return 0;
        done = true;
        return -Math.Sign(sum);
    }
}
