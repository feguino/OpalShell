using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace OpalShell.App;

/// <summary>One button of the menu bar: a picture or a symbol, a text, or both.</summary>
/// <param name="Hint">What a screen reader says, and the tooltip.</param>
sealed record BarButton(string Key, string Hint, string Text = "", string Symbol = "", IconImage? Image = null);

/// <summary>Draws the menu bar.</summary>
sealed class BarRenderer : IDisposable
{
    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly SurfaceFactory surfaces;
    readonly Theme theme;
    readonly double scale;
    readonly ContainerVisual root, background, marks, content;
    readonly Dictionary<string, (BarButton Button, ContainerVisual Visual)> drawn = []; // by key; a button that stays the same isn't drawn again

    public BarRenderer(nint hwnd, Theme theme, int width, int height, double scale)
    {
        (this.theme, this.scale) = (theme, scale);
        target = compositor.CreateTarget(hwnd);
        surfaces = new SurfaceFactory(compositor);
        root = compositor.CreateContainerVisual();
        root.Size = new(width, height);
        target.Root = root;
        root.Children.InsertAtTop(background = compositor.CreateContainerVisual());
        background.Size = root.Size;
        SetBackground(theme);
        var edge = compositor.CreateSpriteVisual();
        float line = MathF.Max(1, MathF.Round((float)scale));
        edge.Brush = compositor.Gradient(theme.BarBorder ?? theme.Border);
        edge.Size = new(width, line);
        edge.Offset = new(0, height - line, 0);
        root.Children.InsertAtTop(edge);
        root.Children.InsertAtTop(marks = compositor.CreateContainerVisual());
        root.Children.InsertAtTop(content = compositor.CreateContainerVisual());
    }

    /// <param name="look">Another theme than before only in its bar tint and blur.</param>
    public void SetBackground(Theme look)
    {
        Visuals.Clear(background);
        compositor.Backdrop(background, compositor.Gradient(look.BarTint ?? [look.LabelBackground], down: true), look.Blur);
    }

    int Px(double value) => (int)Math.Round(value * scale);

    /// <summary>Shows these buttons.</summary>
    /// <returns>Where they are.</returns>
    public BarLayout Show(BarButton? app, IReadOnlyList<BarButton> right)
    {
        List<BarButton> all = app == null ? [.. right] : [app, .. right];
        foreach (string gone in drawn.Keys.Except(all.Select(b => b.Key)).ToList()) Remove(gone);
        foreach (BarButton button in all)
        {
            if (drawn.TryGetValue(button.Key, out var old))
            {
                if (old.Button with { Hint = button.Hint } == button) continue;
                Remove(button.Key);
            }
            ContainerVisual visual = Draw(button);
            drawn[button.Key] = (button, visual);
            content.Children.InsertAtTop(visual);
        }
        int width = (int)root.Size.X;
        BarLayout layout = BarLayout.Create(width, scale, app == null ? null : (app.Key, Width(app)), right.Select(b => (b.Key, Width(b))).ToList(), Words.RightToLeft);
        foreach (var (key, (_, visual)) in drawn)
        {
            Box? box = layout.Find(key);
            visual.IsVisible = box != null;
            if (box is not { } b) continue;
            visual.Offset = new(b.X, 0, 0);
            visual.Clip = visual.Size.X > b.Width ? compositor.Rounded(new(b.Width, b.Height), 0) : null;
        }
        return layout;

        int Width(BarButton b) => (int)drawn[b.Key].Visual.Size.X;
    }

    void Remove(string key)
    {
        ContainerVisual old = drawn[key].Visual;
        content.Children.Remove(old);
        Visuals.Clear(old);
        old.Dispose();
        drawn.Remove(key);
    }

    ContainerVisual Draw(BarButton button)
    {
        var visual = compositor.CreateContainerVisual();
        int height = (int)root.Size.Y, x = Px(10);
        SpriteVisual? picture = button.Image != null ? compositor.Picture(surfaces, button.Image) : button.Symbol != "" ? compositor.Text(surfaces, button.Symbol, Px(16), height, theme.Label, Visuals.Symbols) : null;
        if (button.Image != null) picture!.Size = new(Px(button.Text == "" ? 16 : 18));
        if (button.Text == "")
        {
            int width = Px(button.Symbol != "" ? 34 : 32);
            picture?.Centre(new(0, 0, width, height));
            visual.Size = new(width, height);
        }
        else
        {
            if (picture != null) { picture.Centre(new(x, 0, (int)picture.Size.X, height)); x += (int)picture.Size.X + Px(8); }
            SpriteVisual text = compositor.Text(surfaces, button.Text, Px(13), Px(260), theme.Label);
            text.Centre(new(x, 0, (int)text.Size.X, height));
            visual.Children.InsertAtTop(text);
            int step = Px(6); // so that the neighbours don't move with every minute
            visual.Size = new((x + (int)text.Size.X + Px(10) + step - 1) / step * step, height);
        }
        if (picture != null) visual.Children.InsertAtTop(picture);
        if (Words.RightToLeft) foreach (Visual part in visual.Children) part.Offset = part.Offset with { X = visual.Size.X - part.Offset.X - part.Size.X };
        return visual;
    }

    /// <summary>Marks the button that is open or under the pointer, and the one the keyboard is on.</summary>
    public void Mark(IEnumerable<Box> lit, Box? focus)
    {
        Visuals.Clear(marks);
        int inset = Px(2);
        foreach (Box box in lit) marks.Children.InsertAtTop(compositor.Plate(Inside(box), Px(6), theme.Label with { A = 0x24 }));
        if (focus is not { } f) return;
        Box at = Inside(f);
        ShapeVisual ring = compositor.Ring(new(at.Width, at.Height), Px(6), MathF.Max(1, MathF.Round(1.5f * (float)scale)), compositor.Paint(theme.ActiveIndicator));
        ring.Offset = new(at.X, at.Y, 0);
        marks.Children.InsertAtTop(ring);

        Box Inside(Box box) => new(box.X, inset, box.Width, (int)root.Size.Y - 2 * inset - 1);
    }

    public void Dispose() { target.Dispose(); surfaces.Dispose(); compositor.Dispose(); }
}
