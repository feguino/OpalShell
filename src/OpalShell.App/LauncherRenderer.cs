using System.Numerics;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace OpalShell.App;

/// <summary>Draws the launcher's panel. Only the lines of apps that have been in view are made.</summary>
sealed class LauncherRenderer : IDisposable
{
    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly SurfaceFactory surfaces;
    readonly Theme theme;
    readonly LauncherLayout layout;
    readonly IReadOnlyList<InstalledApp> apps;
    readonly Func<string, IconImage?> picture;
    readonly ContainerVisual root, content; // content moves up when scrolling
    readonly ContainerVisual selection;
    readonly SpriteVisual? bar;
    readonly Dictionary<int, SpriteVisual> icons = []; // of the apps that have been drawn

    /// <param name="picture">An app's icon, or null while it isn't loaded.</param>
    public LauncherRenderer(nint hwnd, Theme theme, LauncherLayout layout, IReadOnlyList<InstalledApp> apps, Func<string, IconImage?> picture)
    {
        (this.theme, this.layout, this.apps, this.picture) = (theme, layout, apps, picture);
        target = compositor.CreateTarget(hwnd);
        surfaces = new SurfaceFactory(compositor);
        float scale = (float)layout.Scale;
        root = compositor.CreateContainerVisual();
        root.Size = new(layout.Width, layout.Height);
        root.CenterPoint = new(layout.Width / 2f, layout.Height / 2f, 0);
        float radius = (float)theme.CornerRadius * scale;
        root.Clip = compositor.Rounded(root.Size, radius);
        target.Root = root;
        foreach (CompositionBrush brush in new CompositionBrush[] { compositor.CreateHostBackdropBrush(), compositor.Paint(theme.LabelBackground) })
        {
            var layer = compositor.CreateSpriteVisual();
            layer.Brush = brush;
            layer.Size = root.Size;
            root.Children.InsertAtTop(layer);
        }
        float stroke = MathF.Max(1, scale);
        root.Children.InsertAtTop(Ring(root.Size, radius, stroke, compositor.Gradient(theme.Border)));

        Box view = layout.View;
        var window = compositor.CreateContainerVisual(); // shows only the lines in view
        window.Offset = new(view.X, view.Y, 0);
        window.Size = new(view.Width, view.Height);
        window.Clip = compositor.CreateInsetClip();
        root.Children.InsertAtTop(window);
        window.Children.InsertAtTop(content = compositor.CreateContainerVisual());

        float inset = MathF.Round(3 * scale);
        var size = new Vector2(layout.CellWidth - 2 * inset, layout.CellHeight - 2 * inset);
        content.Children.InsertAtBottom(selection = compositor.CreateContainerVisual());
        selection.Size = size;
        selection.IsVisible = false;
        var fill = compositor.CreateSpriteVisual();
        fill.Brush = compositor.Paint(theme.Label with { A = 0x1E });
        fill.Size = size;
        fill.Clip = compositor.Rounded(size, 10 * scale);
        selection.Children.InsertAtTop(fill);
        selection.Children.InsertAtTop(Ring(size, 10 * scale, MathF.Max(1, MathF.Round(1.5f * scale)), compositor.Paint(theme.ActiveIndicator)));

        if (layout.MaxScroll > 0)
        {
            bar = compositor.CreateSpriteVisual();
            float width = MathF.Round(4 * scale);
            bar.Brush = compositor.Paint(theme.Label with { A = 0x70 });
            bar.Size = new(width, BarHeight);
            bar.Clip = compositor.Rounded(bar.Size, width / 2);
            root.Children.InsertAtTop(bar);
        }
        ScrollTo(0, false);
    }

    float BarHeight => MathF.Round((float)layout.View.Height * layout.View.Height / (layout.View.Height + layout.MaxScroll));

    ShapeVisual Ring(Vector2 size, float radius, float stroke, CompositionBrush brush)
    {
        var line = compositor.CreateRoundedRectangleGeometry();
        line.Offset = new(stroke / 2);
        line.Size = size - new Vector2(stroke);
        line.CornerRadius = new(MathF.Max(0, radius - stroke / 2));
        var shape = compositor.CreateSpriteShape(line);
        shape.StrokeBrush = brush;
        shape.StrokeThickness = stroke;
        var ring = compositor.CreateShapeVisual();
        ring.Size = size;
        ring.Shapes.Add(shape);
        return ring;
    }

    /// <summary>One line of text in the middle, instead of apps.</summary>
    public void ShowMessage(string text)
    {
        SpriteVisual line = Text(text, 14, layout.View.Width);
        line.Offset = new(MathF.Round((layout.Width - line.Size.X) / 2), MathF.Round((layout.Height - line.Size.Y) / 2), 0);
        root.Children.InsertAtTop(line);
    }

    SpriteVisual Text(string text, double size, int room, int lines = 1)
    {
        IconImage image = TextImage.Draw(text, (int)Math.Round(size * layout.Scale), room, theme.Label.R, theme.Label.G, theme.Label.B, lines: lines);
        var visual = compositor.CreateSpriteVisual();
        visual.Brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        visual.Size = new(image.Width, image.Height);
        return visual;
    }

    public void ScrollTo(int scroll, bool animate)
    {
        var (first, end) = layout.Visible(scroll);
        for (int i = first; i < end; i++) if (!icons.ContainsKey(i)) AddApp(i);
        Slide(content, -scroll);
        if (bar == null) return;
        bar.Offset = bar.Offset with { X = layout.Width - layout.Padding / 2f - bar.Size.X / 2 };
        Slide(bar, layout.Padding + (float)scroll / layout.MaxScroll * (layout.View.Height - BarHeight));

        void Slide(Visual visual, float y)
        {
            visual.StopAnimation("Offset.Y");
            if (!animate) { visual.Offset = visual.Offset with { Y = y }; return; }
            using var a = compositor.CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(1, y, compositor.Ease());
            a.Duration = TimeSpan.FromMilliseconds(180);
            visual.StartAnimation("Offset.Y", a);
        }
    }

    void AddApp(int index)
    {
        Box cell = layout.Cell(index);
        float scale = (float)layout.Scale, top = cell.Y + MathF.Round(12 * scale);
        var icon = icons[index] = compositor.CreateSpriteVisual();
        icon.Size = new(layout.IconSize);
        icon.Offset = new(cell.X + (cell.Width - layout.IconSize) / 2, top, 0);
        if (picture(apps[index].Target) is { } image) SetPicture(index, image);
        content.Children.InsertAtTop(icon);
        SpriteVisual name = Text(apps[index].Name, 12.5, cell.Width - (int)(14 * scale), 2);
        name.Offset = new(cell.X + MathF.Round((cell.Width - name.Size.X) / 2), top + layout.IconSize + MathF.Round(8 * scale), 0);
        content.Children.InsertAtTop(name);
    }

    /// <summary>An icon has been loaded.</summary>
    public void SetPicture(int index, IconImage image)
    {
        if (!icons.TryGetValue(index, out var icon)) return; // it is asked for when it comes into view
        var brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        brush.Stretch = CompositionStretch.Uniform;
        icon.Brush = brush;
    }

    public void Select(int index)
    {
        selection.IsVisible = index >= 0;
        if (index < 0) return;
        Box cell = layout.Cell(index);
        selection.Offset = new(cell.X + (cell.Width - selection.Size.X) / 2, cell.Y + (cell.Height - selection.Size.Y) / 2, 0);
    }

    public void FadeIn()
    {
        using var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1);
        fade.Duration = TimeSpan.FromMilliseconds(120);
        root.StartAnimation("Opacity", fade);
        using var grow = compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0, new(0.97f, 0.97f, 1));
        grow.InsertKeyFrame(1, Vector3.One, compositor.Ease());
        grow.Duration = TimeSpan.FromMilliseconds(160);
        root.StartAnimation("Scale", grow);
    }

    public void Dispose() { target.Dispose(); surfaces.Dispose(); compositor.Dispose(); }
}
