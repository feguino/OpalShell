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
sealed record DockGeometry(DockLayout Layout, Magnifier Magnifier, float Scale, float IconSize, float BarLeft, float BarTop, float BarHeight, float IconBottom, int Width, int Height, float LabelTop, float LabelHeight, float LabelMax)
{
    public float BarRight => BarLeft + (float)Layout.Width;

    public static DockGeometry Create(Theme t, int pinned, int unpinned, double scale)
    {
        double icon = Math.Round(t.IconSize * scale), spacing = t.Spacing * scale, padding = t.Padding * scale;
        var layout = new DockLayout(pinned, unpinned, icon, spacing, padding);
        var mag = new Magnifier(t.Magnification - 1, t.MagnificationRange * (icon + spacing));
        double edge = Math.Ceiling(2 * scale), dots = 5 * scale;
        double labelHeight = Math.Round(26 * scale), labelMax = Math.Round(220 * scale);
        // Room at the sides for the dock growing, and for a full-width label over the first or last icon.
        double left = Math.Ceiling(Math.Max(mag.MaxShift, labelMax / 2 - padding - icon / 2) + edge);
        double bar = Math.Round(icon + 2 * padding + dots);
        double top = Math.Ceiling(Math.Max(0, icon * mag.Amount - padding) + 8 * scale + labelHeight + edge);
        return new(layout, mag, (float)scale, (float)icon, (float)left, (float)top, (float)bar, (float)(top + padding + icon),
            (int)Math.Ceiling(2 * left + layout.Width), (int)Math.Ceiling(top + bar + edge), (float)edge, (float)labelHeight, (float)labelMax);
    }
}

/// <summary>
/// Draws the dock with the Windows compositor. Each visual's position and size is a formula of two values, MouseX and
/// Strength, that the compositor evaluates every frame. This process does no per-frame work.
/// </summary>
sealed class DockRenderer : IDisposable
{
    // Same formulas as Magnifier.Scale and Magnifier.Shift. "c" is the resting position: a fixed number for the bar, or
    // "h.Home" for things that slide to a new place.
    const string Distance = "Clamp(c - p.MouseX, -r, r)";
    const string Shift = $"(p.Strength * a * ({Distance} / 2 + r / 6.2831853 * Sin(3.1415927 * {Distance} / r)))";
    const string Grow = $"(1 + p.Strength * a * (1 + Cos(3.1415927 * {Distance} / r)) / 2)";

    /// <summary>A resting position the compositor can animate.</summary>
    sealed class Place(Compositor compositor, float x)
    {
        public readonly CompositionPropertySet Set = Create(compositor, x);
        public float Home { get; private set; } = x;

        static CompositionPropertySet Create(Compositor c, float x) { var s = c.CreatePropertySet(); s.InsertScalar("Home", x); return s; }

        public void Jump(float x) { Set.StopAnimation("Home"); Set.InsertScalar("Home", Home = x); }

        /// <param name="moved">How far the window's own origin has just moved, which must not be seen.</param>
        public void Slide(float x, float moved)
        {
            if (x == Home && moved == 0) return;
            if (x == Home + moved) { Jump(x); return; }
            using var a = Set.Compositor.CreateScalarKeyFrameAnimation();
            if (moved != 0) a.InsertKeyFrame(0, Home + moved);
            a.InsertKeyFrame(1, x, Set.Compositor.CreateCubicBezierEasingFunction(new(0.2f, 0.7f), new(0.3f, 1)));
            a.Duration = TimeSpan.FromMilliseconds(200);
            Home = x;
            Set.StartAnimation("Home", a);
        }
    }

    sealed record ItemVisuals(Place Place, SpriteVisual Icon, SpriteVisual Dot);

    public const int SlideMs = 200;

    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly ContainerVisual root, barLayer, itemLayer, labelLayer;
    readonly CompositionPropertySet pointer;
    readonly SurfaceFactory surfaces;
    Theme theme;
    readonly Dictionary<string, CompositionSurfaceBrush> icons = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, ItemVisuals> items = new(StringComparer.OrdinalIgnoreCase);
    Place? separator;
    (string Target, string Text)? labelled;
    (SpriteVisual Line, float X)? insertion;
    double screenLeft;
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
        root.Children.InsertAtTop(barLayer = compositor.CreateContainerVisual());
        root.Children.InsertAtTop(itemLayer = compositor.CreateContainerVisual());
        root.Children.InsertAtTop(labelLayer = compositor.CreateContainerVisual());
        pointer = compositor.CreatePropertySet();
        pointer.InsertScalar("MouseX", 0);
        pointer.InsertScalar("Strength", 0);
        surfaces = new SurfaceFactory(compositor);
    }

    /// <summary>Takes effect at the next Build.</summary>
    public void SetTheme(Theme value) => theme = value;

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

    /// <summary>Moves everything down by this much, or back with 0.</summary>
    public void Slide(float down, bool animate)
    {
        root.IsVisible = true;
        root.StopAnimation("Offset.Y");
        if (!animate) { root.Offset = new(0, down, 0); return; }
        using var a = compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1, down, compositor.CreateCubicBezierEasingFunction(new(0.2f, 0.7f), new(0.3f, 1)));
        a.Duration = TimeSpan.FromMilliseconds(SlideMs);
        root.StartAnimation("Offset.Y", a);
    }

    /// <summary>Stops drawing until the next Slide.</summary>
    public void Rest() => root.IsVisible = false;

    public bool HasIcon(string target) => icons.ContainsKey(target);

    public void SetIcon(string target, IconImage image)
    {
        if (!icons.TryGetValue(target, out var brush)) icons[target] = brush = compositor.CreateSurfaceBrush();
        brush.Surface = surfaces.Create(image);
        brush.Stretch = CompositionStretch.Uniform;
    }

    /// <summary>Drops the icons of apps that are not in the dock.</summary>
    public void ForgetIconsExcept(IEnumerable<string> targets)
    {
        foreach (string gone in icons.Keys.Except(targets, StringComparer.OrdinalIgnoreCase).ToList())
            if (icons.Remove(gone, out var brush)) brush.Dispose();
    }

    /// <summary>Draws the dock for these items. Items that were already there slide to their new places.</summary>
    /// <param name="left">The window's left edge on the screen.</param>
    public void Build(DockGeometry g, IReadOnlyList<DockItem> model, double left, bool animate)
    {
        bool resized = geometry == null || geometry.IconSize != g.IconSize || geometry.IconBottom != g.IconBottom || geometry.Magnifier != g.Magnifier;
        float moved = (float)(screenLeft - left);
        screenLeft = left;
        geometry = g;
        HideLabel();
        ShowInsertion(null);
        if (resized) { itemLayer.Children.RemoveAll(); items.Clear(); separator = null; }

        foreach (string gone in items.Keys.Except(model.Select(i => i.Target), StringComparer.OrdinalIgnoreCase).ToList())
        {
            itemLayer.Children.Remove(items[gone].Icon);
            itemLayer.Children.Remove(items[gone].Dot);
            items.Remove(gone);
        }
        for (int i = 0; i < model.Count; i++)
            if (!items.ContainsKey(model[i].Target)) items[model[i].Target] = AddItem(g, model[i].Target, Centre(g, i));

        barLayer.Children.RemoveAll();
        AddBar(g);
        AddSeparator(g);
        Arrange(g, model, null, moved, animate);
        UpdateState(model);
    }

    /// <summary>Slides everything except the dragged item to its place in a new order. The dock's size must be the same.</summary>
    public void Reorder(DockGeometry g, IReadOnlyList<DockItem> model, string dragged, bool animate)
    {
        geometry = g;
        Arrange(g, model, dragged, 0, animate);
    }

    void Arrange(DockGeometry g, IReadOnlyList<DockItem> model, string? except, float moved, bool animate)
    {
        for (int i = 0; i < model.Count; i++)
            if (!string.Equals(model[i].Target, except, StringComparison.OrdinalIgnoreCase)) Move(items[model[i].Target].Place, Centre(g, i));
        if (separator != null && g.Layout.Separator is { } line) Move(separator, g.BarLeft + (float)line);

        void Move(Place place, float x) { if (animate) place.Slide(x, moved); else place.Jump(x); }
    }

    static float Centre(DockGeometry g, int i) => g.BarLeft + (float)g.Layout.Slots[i].Center;

    /// <summary>Puts the item under the pointer, above the others.</summary>
    public void Drag(string target, float x)
    {
        if (!items.TryGetValue(target, out var item)) return;
        if (itemLayer.Children.Last() != item.Icon) { itemLayer.Children.Remove(item.Icon); itemLayer.Children.InsertAtTop(item.Icon); }
        item.Place.Jump(x);
    }

    ItemVisuals AddItem(DockGeometry g, string target, float centre)
    {
        var place = new Place(compositor, centre);
        var icon = compositor.CreateSpriteVisual();
        if (!icons.TryGetValue(target, out var brush)) icons[target] = brush = compositor.CreateSurfaceBrush();
        icon.Brush = brush;
        icon.Size = new(g.IconSize);
        icon.CenterPoint = new(g.IconSize / 2, g.IconSize, 0); // grows upwards
        icon.Offset = new(0, g.IconBottom - g.IconSize, 0);
        Follow(icon, "Offset.X", place, $"{Shift} + c - {Number(g.IconSize / 2)}");
        Follow(icon, "Scale", place, $"Vector3({Grow}, {Grow}, 1)");
        itemLayer.Children.InsertAtTop(icon);
        var dot = compositor.CreateSpriteVisual();
        itemLayer.Children.InsertAtBottom(dot);
        return new(place, icon, dot);
    }

    void AddSeparator(DockGeometry g)
    {
        if (g.Layout.Separator is not { } x) { separator = null; return; }
        separator ??= new Place(compositor, g.BarLeft + (float)x);
        var line = compositor.CreateSpriteVisual();
        line.Brush = compositor.CreateColorBrush(ToColor(theme.Separator));
        line.Size = new(MathF.Max(1, MathF.Round(g.Scale)), g.IconSize * 0.7f);
        line.Offset = new(0, g.IconBottom - g.IconSize * 0.85f, 0);
        Follow(line, "Offset.X", separator, Shift + " + c");
        barLayer.Children.InsertAtTop(line);
    }

    /// <summary>Running and active marks only; the items must be those of the last Build.</summary>
    public void UpdateState(IReadOnlyList<DockItem> model)
    {
        if (geometry is not { } g) return;
        foreach (DockItem item in model)
        {
            if (!items.TryGetValue(item.Target, out var visuals)) continue;
            SpriteVisual dot = visuals.Dot;
            dot.IsVisible = item.Running;
            if (!item.Running) continue;
            float height = MathF.Round(3.5f * g.Scale), width = item.Active ? MathF.Round(14 * g.Scale) : height;
            dot.Brush = compositor.CreateColorBrush(ToColor(item.Active ? theme.ActiveIndicator : theme.Indicator));
            dot.Size = new(width, height);
            dot.Clip = Rounded(width, height, height / 2);
            dot.Offset = new(0, g.IconBottom + 4 * g.Scale, 0);
            Follow(dot, "Offset.X", visuals.Place, $"{Shift} + c - {Number(width / 2)}");
        }
    }

    /// <summary>Shows the name above an item and follows it as it moves.</summary>
    public void ShowLabel(string target, string name, bool animate)
    {
        if (geometry is not { } g || !items.TryGetValue(target, out var item) || labelled == (target, name)) return;
        bool first = labelled == null;
        labelled = (target, name);
        labelLayer.Children.RemoveAll();
        float side = MathF.Round(10 * g.Scale);
        IconImage image = TextImage.Draw(name, (int)MathF.Round(13 * g.Scale), (int)(g.LabelMax - 2 * side), theme.Label.R, theme.Label.G, theme.Label.B);

        float width = image.Width + 2 * side;
        var bubble = compositor.CreateSpriteVisual();
        bubble.Brush = compositor.CreateColorBrush(ToColor(theme.LabelBackground));
        bubble.Size = new(width, g.LabelHeight);
        bubble.Clip = Rounded(width, g.LabelHeight, 8 * g.Scale);
        bubble.Offset = new(0, g.LabelTop, 0);
        Follow(bubble, "Offset.X", item.Place, $"Round({Shift} + c - {Number(width / 2)})"); // whole pixels keep the text sharp
        var text = compositor.CreateSpriteVisual();
        text.Brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        text.Size = new(image.Width, image.Height);
        text.Offset = new(side, MathF.Round((g.LabelHeight - image.Height) / 2), 0);
        bubble.Children.InsertAtTop(text);
        labelLayer.Children.InsertAtTop(bubble);
        if (!first || !animate) return;
        using var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1);
        fade.Duration = TimeSpan.FromMilliseconds(120);
        bubble.StartAnimation("Opacity", fade);
    }

    /// <summary>Marks the place between two items where something would be pinned.</summary>
    /// <param name="x">Measured in the window, with the dock at rest.</param>
    public void ShowInsertion(float? x)
    {
        if (x == insertion?.X || geometry is not { } g) return;
        if (insertion is { } old) itemLayer.Children.Remove(old.Line);
        insertion = null;
        if (x is not { } at) return;
        var line = compositor.CreateSpriteVisual();
        float width = MathF.Max(2, MathF.Round(3 * g.Scale));
        line.Brush = compositor.CreateColorBrush(ToColor(theme.ActiveIndicator));
        line.Size = new(width, g.IconSize);
        line.Clip = Rounded(width, g.IconSize, width / 2);
        line.Offset = new(0, g.IconBottom - g.IconSize, 0);
        Follow(line, "Offset.X", at, $"{Shift} + c - {Number(width / 2)}");
        itemLayer.Children.InsertAtTop(line);
        insertion = (line, at);
    }

    public void HideLabel() { labelled = null; labelLayer.Children.RemoveAll(); }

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
        barLayer.Children.InsertAtTop(bar);
    }

    void Follow(CompositionObject visual, string property, float centre, string formula)
    {
        using ExpressionAnimation e = compositor.CreateExpressionAnimation(formula);
        e.SetScalarParameter("c", centre);
        SetCommon(e);
        visual.StartAnimation(property, e);
    }

    void Follow(CompositionObject visual, string property, Place place, string formula)
    {
        using ExpressionAnimation e = compositor.CreateExpressionAnimation(System.Text.RegularExpressions.Regex.Replace(formula, @"\bc\b", "h.Home"));
        e.SetReferenceParameter("h", place.Set);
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
