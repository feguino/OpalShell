using System.Numerics;
using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace OpalShell.App;

/// <summary>Dock measurements in physical pixels, inside the dock's window.</summary>
sealed record DockGeometry(DockLayout Layout, Magnifier Magnifier, float Scale, float IconSize, float BarLeft, float BarTop, float BarHeight, float IconBottom, int Width, int Height)
{
    public float BarRight => BarLeft + (float)Layout.Width;

    public static DockGeometry Create(Theme t, int pinned, int unpinned, double scale)
    {
        double icon = Math.Round(t.IconSize * scale), spacing = t.Spacing * scale, padding = t.Padding * scale;
        var layout = new DockLayout(pinned, unpinned, icon, spacing, padding);
        var mag = new Magnifier(t.Magnification - 1, t.MagnificationRange * (icon + spacing));
        double edge = Math.Ceiling(2 * scale), dots = 5 * scale;
        double left = Math.Ceiling(mag.MaxShift + edge);
        double bar = Math.Round(icon + 2 * padding + dots);
        double top = Math.Ceiling(Math.Max(0, icon * mag.Amount - padding) + edge);
        return new(layout, mag, (float)scale, (float)icon, (float)left, (float)top, (float)bar, (float)(top + padding + icon),
            (int)Math.Ceiling(2 * left + layout.Width), (int)Math.Ceiling(top + bar + edge));
    }
}

/// <summary>
/// Draws the dock with the Windows compositor. Each visual's position and size is a formula of two values, MouseX and
/// Strength, that the compositor evaluates every frame. This process does no per-frame work.
/// </summary>
sealed class DockRenderer : IDisposable
{
    // Same formulas as Magnifier.Scale and Magnifier.Shift; c is the resting position.
    const string Distance = "Clamp(c - p.MouseX, -r, r)";
    const string Shift = $"(p.Strength * a * ({Distance} / 2 + r / 6.2831853 * Sin(3.1415927 * {Distance} / r)))";
    const string Grow = $"(1 + p.Strength * a * (1 + Cos(3.1415927 * {Distance} / r)) / 2)";

    sealed record ItemVisuals(SpriteVisual Icon, SpriteVisual Dot);

    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly ContainerVisual root;
    readonly CompositionPropertySet pointer;
    readonly SurfaceFactory surfaces;
    readonly Theme theme;
    readonly Dictionary<string, CompositionSurfaceBrush> icons = new(StringComparer.OrdinalIgnoreCase);
    readonly List<ItemVisuals> items = [];
    DockGeometry? geometry;

    public DockRenderer(nint hwnd, Theme theme)
    {
        this.theme = theme;
        Marshal.ThrowExceptionForHR(compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(hwnd, false, out nint raw));
        target = DesktopWindowTarget.FromAbi(raw);
        Marshal.Release(raw);
        root = compositor.CreateContainerVisual();
        root.RelativeSizeAdjustment = Vector2.One;
        target.Root = root;
        pointer = compositor.CreatePropertySet();
        pointer.InsertScalar("MouseX", 0);
        pointer.InsertScalar("Strength", 0);
        surfaces = new SurfaceFactory(compositor);
    }

    public void MovePointer(float x) => pointer.InsertScalar("MouseX", x);

    public void SetMagnified(bool on, bool animate)
    {
        pointer.StopAnimation("Strength");
        if (!animate) { pointer.InsertScalar("Strength", on ? 1 : 0); return; }
        using var a = compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1, on ? 1 : 0, compositor.CreateCubicBezierEasingFunction(new(0.2f, 0.7f), new(0.3f, 1)));
        a.Duration = TimeSpan.FromMilliseconds(theme.AnimationMs);
        pointer.StartAnimation("Strength", a);
    }

    public bool HasIcon(string target) => icons.ContainsKey(target);

    public void SetIcon(string target, IconImage image)
    {
        if (!icons.TryGetValue(target, out var brush)) icons[target] = brush = compositor.CreateSurfaceBrush();
        brush.Surface = surfaces.Create(image);
        brush.Stretch = CompositionStretch.Uniform;
    }

    public void ForgetIcons() { foreach (var b in icons.Values) b.Dispose(); icons.Clear(); }

    public void Build(DockGeometry g, IReadOnlyList<DockItem> model)
    {
        geometry = g;
        root.Children.RemoveAll();
        items.Clear();
        AddBar(g);
        if (g.Layout.Separator is { } sep)
        {
            var line = compositor.CreateSpriteVisual();
            line.Brush = compositor.CreateColorBrush(ToColor(theme.Separator));
            line.Size = new(MathF.Max(1, MathF.Round(g.Scale)), g.IconSize * 0.7f);
            line.Offset = new(0, g.IconBottom - g.IconSize * 0.85f, 0);
            Follow(line, "Offset.X", g.BarLeft + sep, Shift + " + c");
            root.Children.InsertAtTop(line);
        }
        for (int i = 0; i < model.Count; i++)
        {
            double centre = g.BarLeft + g.Layout.Slots[i].Center;
            var icon = compositor.CreateSpriteVisual();
            if (!icons.TryGetValue(model[i].Target, out var brush)) icons[model[i].Target] = brush = compositor.CreateSurfaceBrush();
            icon.Brush = brush;
            icon.Size = new(g.IconSize);
            icon.CenterPoint = new(g.IconSize / 2, g.IconSize, 0); // grows upwards
            icon.Offset = new(0, g.IconBottom - g.IconSize, 0);
            Follow(icon, "Offset.X", centre, $"{Shift} + c - {Number(g.IconSize / 2)}");
            Follow(icon, "Scale", centre, $"Vector3({Grow}, {Grow}, 1)");
            root.Children.InsertAtTop(icon);

            var dot = compositor.CreateSpriteVisual();
            root.Children.InsertAtTop(dot);
            items.Add(new(icon, dot));
        }
        UpdateState(model);
    }

    /// <summary>Running and active marks only; the items must match the last Build.</summary>
    public void UpdateState(IReadOnlyList<DockItem> model)
    {
        if (geometry is not { } g) return;
        for (int i = 0; i < items.Count; i++)
        {
            SpriteVisual dot = items[i].Dot;
            dot.IsVisible = model[i].Running;
            if (!model[i].Running) continue;
            float height = MathF.Round(3.5f * g.Scale), width = model[i].Active ? MathF.Round(14 * g.Scale) : height;
            dot.Brush = compositor.CreateColorBrush(ToColor(model[i].Active ? theme.ActiveIndicator : theme.Indicator));
            dot.Size = new(width, height);
            dot.Clip = Rounded(width, height, height / 2);
            dot.Offset = new(0, g.IconBottom + 4 * g.Scale, 0);
            Follow(dot, "Offset.X", g.BarLeft + g.Layout.Slots[i].Center, $"{Shift} + c - {Number(width / 2)}");
        }
    }

    void AddBar(DockGeometry g)
    {
        var bar = compositor.CreateContainerVisual();
        bar.Offset = new(0, g.BarTop, 0);
        bar.Size = new(0, g.BarHeight);
        Follow(bar, "Offset.X", g.BarLeft, Shift + " + c");
        FollowWidth(bar, "Size.X", g, 0);
        float radius = MathF.Min((float)theme.CornerRadius * g.Scale, g.BarHeight / 2);
        RectangleClip clip = Rounded(0, g.BarHeight, radius);
        FollowWidth(clip, "Right", g, 0);
        bar.Clip = clip;

        foreach (CompositionBrush brush in new CompositionBrush[] { compositor.CreateHostBackdropBrush(), Gradient(theme.Tint) })
        {
            var layer = compositor.CreateSpriteVisual();
            layer.Brush = brush;
            layer.RelativeSizeAdjustment = Vector2.One;
            bar.Children.InsertAtTop(layer);
        }

        float stroke = MathF.Max(1, g.Scale);
        var outline = compositor.CreateRoundedRectangleGeometry();
        outline.Offset = new(stroke / 2);
        outline.CornerRadius = new(radius - stroke / 2);
        outline.Size = new(0, g.BarHeight - stroke);
        FollowWidth(outline, "Size.X", g, stroke);
        var shape = compositor.CreateSpriteShape(outline);
        shape.StrokeBrush = Gradient(theme.Border);
        shape.StrokeThickness = stroke;
        var border = compositor.CreateShapeVisual();
        border.RelativeSizeAdjustment = Vector2.One;
        border.Shapes.Add(shape);
        bar.Children.InsertAtTop(border);
        root.Children.InsertAtTop(bar);
    }

    void Follow(CompositionObject visual, string property, double centre, string formula)
    {
        using ExpressionAnimation e = compositor.CreateExpressionAnimation(formula);
        e.SetScalarParameter("c", (float)centre);
        SetCommon(e);
        visual.StartAnimation(property, e);
    }

    /// <summary>The bar's width: where its right end has moved to, minus where its left end has.</summary>
    void FollowWidth(CompositionObject visual, string property, DockGeometry g, float less)
    {
        string right = Shift.Replace("(c -", "(c2 -");
        using ExpressionAnimation e = compositor.CreateExpressionAnimation($"c2 + {right} - c - {Shift} - {Number(less)}");
        e.SetScalarParameter("c", g.BarLeft);
        e.SetScalarParameter("c2", g.BarRight);
        SetCommon(e);
        visual.StartAnimation(property, e);
    }

    void SetCommon(ExpressionAnimation e)
    {
        e.SetReferenceParameter("p", pointer);
        e.SetScalarParameter("a", (float)geometry!.Magnifier.Amount);
        e.SetScalarParameter("r", (float)geometry.Magnifier.Range);
    }

    static string Number(float v) => v.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture);

    RectangleClip Rounded(float width, float height, float radius)
    {
        var corner = new Vector2(radius);
        return compositor.CreateRectangleClip(0, 0, width, height, corner, corner, corner, corner);
    }

    CompositionLinearGradientBrush Gradient(IReadOnlyList<Argb> colours)
    {
        var b = compositor.CreateLinearGradientBrush();
        for (int i = 0; i < colours.Count; i++)
            b.ColorStops.Add(compositor.CreateColorGradientStop(colours.Count == 1 ? 0 : i / (colours.Count - 1f), ToColor(colours[i])));
        return b;
    }

    static Color ToColor(Argb c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    public void Dispose() { target.Dispose(); surfaces.Dispose(); compositor.Dispose(); }

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop { [PreserveSig] int CreateDesktopWindowTarget(nint hwnd, bool topmost, out nint target); }
}
