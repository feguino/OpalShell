using System.Numerics;
using OpalShell.Core;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>
/// OpalShell's own slider: a track that fills up in the theme's colour, and a knob that grows while it is used. Moving it changes
/// only what is there already, so it follows the pointer without drawing anything again.
/// </summary>
sealed class PanelSlider
{
    readonly Box box;
    readonly bool mirrored;
    readonly double scale;
    readonly SpriteVisual fill;
    readonly ContainerVisual knob;
    readonly SpriteVisual heart;
    readonly Compositor compositor;
    readonly Action<int> set;
    readonly Action<int> shown;

    public int Value { get; private set; }
    /// <summary>The pointer holds it, so nothing else moves it.</summary>
    public bool Held { get; set; }
    public Visual Visual { get; }

    /// <param name="box">In the panel. The track leaves room at both ends for the knob.</param>
    /// <param name="set">Called with each new value the user chooses.</param>
    /// <param name="shown">Called with each value it shows.</param>
    public PanelSlider(Compositor compositor, Theme theme, double scale, Box box, int value, Action<int> set, Action<int> shown)
    {
        (this.compositor, this.scale, this.box, this.set, this.shown, mirrored) = (compositor, scale, box, set, shown, Words.RightToLeft);
        var all = compositor.CreateContainerVisual();
        int thick = Px(6), y = box.Y + (box.Height - thick) / 2;
        var track = new Box(box.X + Radius, y, Length, thick);
        all.Children.InsertAtTop(compositor.Plate(track, thick / 2f, theme.Label with { A = 0x38 }));
        all.Children.InsertAtTop(fill = compositor.Plate(track, thick / 2f, theme.ActiveIndicator with { A = 255 }));
        knob = compositor.CreateContainerVisual();
        knob.Size = new(2 * Radius);
        knob.CenterPoint = new(Radius, Radius, 0);
        var whole = new Box(0, 0, 2 * Radius, 2 * Radius);
        int rim = Px(4);
        knob.Children.InsertAtTop(compositor.Plate(whole, Radius, theme.IsDark ? theme.Label with { A = 255 } : new(255, 255, 255, 255)));
        ShapeVisual ring = compositor.Ring(knob.Size, Radius, MathF.Max(1, (float)scale), compositor.Paint(new(0x40, 0, 0, 0)));
        knob.Children.InsertAtTop(ring);
        knob.Children.InsertAtTop(heart = compositor.Plate(new(rim, rim, whole.Width - 2 * rim, whole.Height - 2 * rim), Radius - rim, theme.IsDark && theme.ActiveIndicator is { R: > 240, G: > 240, B: > 240 } ? theme.LabelBackground with { A = 255 } : theme.ActiveIndicator with { A = 255 }));
        heart.CenterPoint = new(heart.Size / 2, 0);
        heart.Scale = new(0.8f, 0.8f, 1);
        all.Children.InsertAtTop(knob);
        Visual = all;
        Show(value);
    }

    int Px(double value) => (int)Math.Round(value * scale);
    int Radius => Px(9);
    int Length => box.Width - 2 * Radius;

    /// <summary>Shows a value without telling anyone.</summary>
    public void Show(int value)
    {
        Value = Math.Clamp(value, 0, 100);
        float along = Length * Value / 100f;
        knob.Offset = new(box.X + (mirrored ? Length - along : along), box.Y + box.Height / 2f - Radius, 0);
        fill.Offset = fill.Offset with { X = mirrored ? box.X + Radius + Length - along : box.X + Radius };
        fill.Size = fill.Size with { X = along };
        fill.Clip = compositor.Rounded(fill.Size, fill.Size.Y / 2);
        fill.IsVisible = Value > 0;
        shown(Value);
    }

    /// <summary>The user has chosen a value.</summary>
    public void Choose(int value)
    {
        value = Math.Clamp(value, 0, 100);
        if (value == Value) return;
        Show(value);
        set(value);
    }

    public void Point(int x)
    {
        double along = (x - box.X - Radius) / (double)Math.Max(1, Length);
        Choose((int)Math.Round(100 * (mirrored ? 1 - along : along)));
    }

    /// <summary>Larger while the pointer or the keyboard is on it.</summary>
    public void Use(bool on)
    {
        Vector3 size = on ? new(1.15f, 1.15f, 1) : new(0.8f, 0.8f, 1);
        if (!DockWindow.Animations) { heart.Scale = size; return; }
        var grow = compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(1, size, compositor.Ease());
        grow.Duration = TimeSpan.FromMilliseconds(140);
        heart.StartAnimation("Scale", grow);
    }
}
