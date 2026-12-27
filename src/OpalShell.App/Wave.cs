using OpalShell.Core;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>
/// Bars that move like sound, while music plays. In a pause they are short and still. Windows' compositor moves them, so OpalShell itself
/// does nothing meanwhile. They don't follow the real sound: for that, OpalShell would have to listen all the time.
/// </summary>
sealed class Wave
{
    const int Bars = 5;
    // Each bar is the sum of two waves. They turn a whole number of times in one round, so that the next one follows without a jump.
    static readonly (int Slow, int Fast, float Start, float Reach)[] shape = [(5, 11, 0.4f, 0.75f), (7, 9, 2.1f, 0.95f), (6, 13, 4.4f, 1), (8, 11, 1.2f, 0.92f), (5, 12, 5.3f, 0.72f)];
    static readonly TimeSpan round = TimeSpan.FromSeconds(6);

    readonly Compositor compositor;
    bool? playing; // null before the first time
    bool moving;

    public ContainerVisual Visual { get; }

    public Wave(Compositor compositor, Argb colour, int thick, int step, int height)
    {
        this.compositor = compositor;
        Visual = compositor.CreateContainerVisual();
        Visual.Size = new(WidthOf(thick, step), height);
        Visual.Properties.InsertScalar("Turn", 1); // an angle; also what is seen without animation
        Visual.Properties.InsertScalar("Level", 0); // 0 for the pause, 1 for the full wave
        CompositionColorBrush paint = compositor.Paint(colour);
        for (int i = 0; i < Bars; i++)
        {
            var (slow, fast, start, reach) = shape[i];
            var bar = compositor.CreateSpriteVisual();
            bar.Brush = paint;
            bar.Size = new(thick, height);
            bar.Offset = new(i * step, 0, 0);
            RectangleClip edge = compositor.Rounded(bar.Size, thick / 2f); // instead of a scale, which would flatten the round ends
            bar.Clip = edge;
            Visual.Children.InsertAtTop(bar);
            foreach (var (side, sign) in new[] { ("Top", "-"), ("Bottom", "+") })
            {
                var place = compositor.CreateExpressionAnimation($"middle {sign} (dot + (middle - dot) * reach * wave.Level * (0.56 + 0.3 * Sin(wave.Turn * slow + start) + 0.14 * Sin(wave.Turn * fast + start * 2)))");
                place.SetReferenceParameter("wave", Visual.Properties);
                place.SetScalarParameter("middle", height / 2f);
                place.SetScalarParameter("dot", thick);
                place.SetScalarParameter("reach", reach);
                place.SetScalarParameter("slow", slow);
                place.SetScalarParameter("fast", fast);
                place.SetScalarParameter("start", start);
                edge.StartAnimation(side, place);
            }
        }
    }

    public static int WidthOf(int thick, int step) => (Bars - 1) * step + thick;

    public void Show(bool plays, bool animate)
    {
        if (plays == playing) return;
        bool first = playing == null;
        playing = plays;
        if (!animate)
        {
            Stop();
            Visual.Properties.StopAnimation("Level");
            Visual.Properties.InsertScalar("Level", plays ? 1 : 0);
            return;
        }
        if (plays && !moving)
        {
            var turn = compositor.CreateScalarKeyFrameAnimation();
            turn.InsertKeyFrame(0, 0);
            turn.InsertKeyFrame(1, 2 * MathF.PI, compositor.CreateLinearEasingFunction());
            turn.Duration = round;
            turn.IterationBehavior = AnimationIterationBehavior.Forever;
            Visual.Properties.StartAnimation("Turn", turn);
            moving = true;
        }
        if (first && !plays) return;
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        var level = compositor.CreateScalarKeyFrameAnimation(); // from what it is now
        level.InsertKeyFrame(1, plays ? 1 : 0, compositor.Ease());
        level.Duration = TimeSpan.FromMilliseconds(plays ? 500 : 350);
        Visual.Properties.StartAnimation("Level", level);
        batch.Completed += (_, _) => Log.Guard(() => { if (playing == false) Stop(); }); // or the screen would be drawn all through the pause
        batch.End();
    }

    /// <summary>Lets it stand still. Also needed before it is removed.</summary>
    public void Stop()
    {
        if (!moving) return;
        moving = false;
        Visual.Properties.StopAnimation("Turn");
    }
}
