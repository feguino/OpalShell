using System.Numerics;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace OpalShell.App;

/// <summary>What everything drawn by the Windows compositor has in common.</summary>
static class Visuals
{
    public static DesktopWindowTarget CreateTarget(this Compositor compositor, nint hwnd)
    {
        Marshal.ThrowExceptionForHR(compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(hwnd, false, out nint raw));
        var target = DesktopWindowTarget.FromAbi(raw);
        Marshal.Release(raw);
        return target;
    }

    public static CompositionColorBrush Paint(this Compositor compositor, Argb colour) => compositor.CreateColorBrush(ToColor(colour));

    /// <param name="down">From top to bottom instead of left to right.</param>
    public static CompositionLinearGradientBrush Gradient(this Compositor compositor, IReadOnlyList<Argb> colours, bool down = false)
    {
        var b = compositor.CreateLinearGradientBrush();
        if (down) b.EndPoint = new(0, 1);
        for (int i = 0; i < colours.Count; i++)
            b.ColorStops.Add(compositor.CreateColorGradientStop(colours.Count == 1 ? 0 : i / (colours.Count - 1f), ToColor(colours[i])));
        return b;
    }

    public static RectangleClip Rounded(this Compositor compositor, Vector2 size, float radius)
    {
        var corner = new Vector2(radius);
        return compositor.CreateRectangleClip(0, 0, size.X, size.Y, corner, corner, corner, corner);
    }

    /// <summary>A line around something this large, drawn inside it.</summary>
    public static ShapeVisual Ring(this Compositor compositor, Vector2 size, float radius, float stroke, CompositionBrush brush)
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

    /// <summary>A rounded area in one color.</summary>
    public static SpriteVisual Plate(this Compositor compositor, Box box, float radius, Argb colour)
    {
        var plate = compositor.CreateSpriteVisual();
        plate.Brush = compositor.Paint(colour);
        plate.Offset = new(box.X, box.Y, 0);
        plate.Size = new(box.Width, box.Height);
        plate.Clip = compositor.Rounded(plate.Size, radius);
        return plate;
    }

    public const string Symbols = "Segoe Fluent Icons";

    /// <param name="pixels">The height of the letters.</param>
    /// <param name="room">Longer text is cut with "…".</param>
    /// <param name="face">Symbols, or null for the normal font.</param>
    /// <param name="strong">Heavier, for what matters most.</param>
    public static SpriteVisual Text(this Compositor compositor, SurfaceFactory surfaces, string text, int pixels, int room, Argb colour, string? face = null, int lines = 1, bool strong = false) =>
        compositor.Picture(surfaces, TextImage.Draw(text, pixels, room, colour.R, colour.G, colour.B, face, lines, strong: strong));

    /// <summary>The glint: the short line of light that marks what is in use, the same everywhere in OpalShell.</summary>
    /// <param name="down">It stands upright.</param>
    public static SpriteVisual Glint(this Compositor compositor, Theme theme, Box box, bool down = false)
    {
        SpriteVisual line = compositor.Plate(box, Math.Min(box.Width, box.Height) / 2f, default);
        line.Brush = compositor.Gradient(theme.Mark, down);
        return line;
    }

    public static SpriteVisual Picture(this Compositor compositor, SurfaceFactory surfaces, IconImage image)
    {
        var visual = compositor.CreateSpriteVisual();
        CompositionSurfaceBrush brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        brush.Stretch = CompositionStretch.Uniform;
        visual.Brush = brush;
        visual.Size = new(image.Width, image.Height);
        return visual;
    }

    /// <summary>Puts something in the middle of a box, on whole pixels so it stays sharp.</summary>
    public static void Centre(this Visual visual, Box box) =>
        visual.Offset = new(box.X + MathF.Round((box.Width - visual.Size.X) / 2), box.Y + MathF.Round((box.Height - visual.Size.Y) / 2), 0);

    /// <summary>Moves it up or down, at once or in a short moment.</summary>
    public static void SlideTo(this Visual visual, float y, bool animate)
    {
        visual.StopAnimation("Offset.Y");
        if (!animate) { visual.Offset = visual.Offset with { Y = y }; return; }
        using var a = visual.Compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1, y, visual.Compositor.Ease());
        a.Duration = TimeSpan.FromMilliseconds(180);
        visual.StartAnimation("Offset.Y", a);
    }

    /// <summary>Gives back a picture's graphics memory now. .NET would not hurry, as it can't see that memory.</summary>
    public static void Free(SpriteVisual visual)
    {
        if (visual.Brush is CompositionSurfaceBrush brush)
        {
            (brush.Surface as CompositionDrawingSurface)?.Dispose();
            brush.Dispose();
        }
        visual.Dispose();
    }

    public static void Clear(ContainerVisual container)
    {
        foreach (Visual old in container.Children.ToList()) if (old is SpriteVisual sprite) Free(sprite); else old.Dispose();
        container.Children.RemoveAll();
    }

    /// <summary>What is behind the window, blurred if the theme wants that, under a color.</summary>
    public static void Backdrop(this Compositor compositor, ContainerVisual root, Argb colour, bool blur) => compositor.Backdrop(root, compositor.Paint(colour), blur);

    public static void Backdrop(this Compositor compositor, ContainerVisual root, CompositionBrush tint, bool blur)
    {
        foreach (CompositionBrush brush in compositor.Background(tint, blur))
        {
            var layer = compositor.CreateSpriteVisual();
            layer.Brush = brush;
            layer.Size = root.Size;
            root.Children.InsertAtTop(layer);
        }
    }

    /// <summary>From the bottom layer up. Without the blur, the window itself is see-through.</summary>
    public static CompositionBrush[] Background(this Compositor compositor, CompositionBrush tint, bool blur) => blur ? [compositor.CreateHostBackdropBrush(), tint] : [tint];

    /// <summary>Quick at first, then slowing down.</summary>
    public static CompositionEasingFunction Ease(this Compositor compositor) => compositor.CreateCubicBezierEasingFunction(new(0.2f, 0.7f), new(0.3f, 1));

    public static Color ToColor(Argb c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop { [PreserveSig] int CreateDesktopWindowTarget(nint hwnd, bool topmost, out nint target); }
}
