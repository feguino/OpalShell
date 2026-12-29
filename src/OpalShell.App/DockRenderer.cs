using System.Numerics;
using System.Text.RegularExpressions;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace OpalShell.App;

/// <summary>
/// Draws the dock with the Windows compositor. Each visual's position and size is a formula of two values, MouseX and
/// Strength, that the compositor evaluates every frame. This process does no per-frame work.
/// </summary>
sealed partial class DockRenderer : IDisposable
{
    // Same formulas as Magnifier.Scale and Magnifier.Shift. "c" is the resting position: a fixed number for the bar, or
    // "h.Home" for things that slide to a new place.
    const string Distance = "Clamp(c - p.MouseX, -r, r)";
    const string Shift = $"(p.Strength * a * ({Distance} / 2 + r / 6.2831853 * Sin(3.1415927 * {Distance} / r)))";
    const string Grow = $"(1 + p.Strength * a * (1 + Cos(3.1415927 * {Distance} / r)) / 2)";

    [GeneratedRegex(@"\bc\b")] private static partial Regex Resting();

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
            a.InsertKeyFrame(1, x, Set.Compositor.Ease());
            a.Duration = TimeSpan.FromMilliseconds(200);
            Home = x;
            Set.StartAnimation("Home", a);
        }
    }

    /// <param name="Line">Instead of an icon, for a separator among the pins.</param>
    sealed record ItemVisuals(Place Place, SpriteVisual Icon, SpriteVisual Dot, SpriteVisual? Line);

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
    ShapeVisual? focus;
    IReadOnlyDictionary<string, Badge> badges = new Dictionary<string, Badge>();
    readonly List<(ContainerVisual Icon, ContainerVisual Bubble)> bubbles = [];
    double screenLeft;
    DockGeometry? geometry;

    public DockRenderer(nint hwnd, Theme theme)
    {
        this.theme = theme;
        target = compositor.CreateTarget(hwnd);
        root = compositor.CreateContainerVisual();
        root.RelativeSizeAdjustment = Vector2.One;
        target.Root = root;
        root.Children.InsertAtTop(barLayer = compositor.CreateContainerVisual());
        root.Children.InsertAtTop(itemLayer = compositor.CreateContainerVisual());
        root.Children.InsertAtTop(labelLayer = compositor.CreateContainerVisual());
        pointer = compositor.CreatePropertySet();
        pointer.InsertScalar("MouseX", 0);
        pointer.InsertScalar("Strength", 0);
        pointer.InsertScalar("Far", 0);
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
        a.InsertKeyFrame(1, on ? 1 : 0, compositor.Ease());
        a.Duration = TimeSpan.FromMilliseconds(theme.AnimationMs);
        pointer.StartAnimation("Strength", a);
    }

    /// <summary>Moves everything this much toward the edge of the screen, or back with 0.</summary>
    public void Slide(float down, bool animate)
    {
        if (geometry is not { } g) return;
        string axis = g.Upright ? "Offset.X" : "Offset.Y";
        if (g.Position == DockPosition.Left) down = -down;
        root.IsVisible = true;
        root.StopAnimation(axis);
        if (!animate) { root.Offset = Place3(g, 0, down); return; }
        using var a = compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1, down, compositor.Ease());
        a.Duration = TimeSpan.FromMilliseconds(SlideMs);
        root.StartAnimation(axis, a);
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
    /// <param name="left">Where the window starts on the screen, along the dock. Counted backwards if that is mirrored.</param>
    public void Build(DockGeometry g, IReadOnlyList<DockItem> model, double left, bool animate)
    {
        bool turned = geometry != null && (geometry.Position, geometry.Mirrored) != (g.Position, g.Mirrored);
        if (turned)
        {
            root.StopAnimation("Offset.X");
            root.StopAnimation("Offset.Y");
            root.Offset = default;
        }
        // At the left, everything is measured from the far side of the window.
        bool resized = geometry == null || turned || geometry.Depth != g.Depth || geometry.IconSize != g.IconSize || geometry.IconBottom != g.IconBottom || geometry.Magnifier != g.Magnifier;
        float moved = turned ? 0 : (float)(screenLeft - left);
        screenLeft = left;
        geometry = g;
        pointer.InsertScalar("Far", g.Width);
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
        DrawBadges();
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

    // The dock is described as if it were at the bottom; these turn it for the sides.
    static Vector3 Place3(DockGeometry g, float along, float across) => g.Upright ? new(across, along, 0) : new(along, across, 0);
    static Vector2 Size2(DockGeometry g, float along, float across) => g.Upright ? new(across, along) : new(along, across);
    string Along => geometry!.Upright ? "Offset.Y" : "Offset.X";

    /// <summary>The formula for a place along the dock.</summary>
    /// <param name="before">How much of the visual is before the point it follows.</param>
    /// <param name="length">All of it. A mirrored dock is measured from the right, but visuals are placed by their left side.</param>
    string At(float before, float length) => geometry!.Mirrored ? $"p.Far - ({Shift} + c) - {Number(length - before)}" : $"{Shift} + c - {Number(before)}";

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
        float length = g.IconSize;
        SpriteVisual? line = null;
        if (PinTarget.IsSeparator(target)) // it moves with the icons, but keeps its size
        {
            length = (float)g.Layout.LineRoom;
            line = Line(g);
            line.Offset = Place3(g, MathF.Floor((length - LineWidth(g)) / 2), g.Across(g.IconSize * 0.15f, g.IconSize * 0.7f) - g.Across(0, g.IconSize));
            icon.Children.InsertAtTop(line);
        }
        else
        {
            if (!icons.TryGetValue(target, out var brush)) icons[target] = brush = compositor.CreateSurfaceBrush();
            icon.Brush = brush;
            icon.CenterPoint = Place3(g, length / 2, g.Position == DockPosition.Left ? 0 : g.IconSize); // grows away from the edge
            Follow(icon, "Scale", place, $"Vector3({Grow}, {Grow}, 1)");
        }
        icon.Size = Size2(g, length, g.IconSize);
        icon.Offset = Place3(g, 0, g.Across(g.IconBottom - g.IconSize, g.IconSize));
        Follow(icon, Along, place, At(length / 2, length));
        itemLayer.Children.InsertAtTop(icon);
        var dot = compositor.CreateSpriteVisual();
        itemLayer.Children.InsertAtBottom(dot);
        return new(place, icon, dot, line);
    }

    static float LineWidth(DockGeometry g) => MathF.Max(1, MathF.Round(g.Scale));

    SpriteVisual Line(DockGeometry g)
    {
        var line = compositor.CreateSpriteVisual();
        line.Brush = compositor.Paint(theme.Separator);
        line.Size = Size2(g, LineWidth(g), g.IconSize * 0.7f);
        return line;
    }

    void AddSeparator(DockGeometry g)
    {
        if (g.Layout.Separator is not { } x) { separator = null; return; }
        separator ??= new Place(compositor, g.BarLeft + (float)x);
        SpriteVisual line = Line(g);
        line.Offset = Place3(g, 0, g.Across(g.IconBottom - g.IconSize * 0.85f, g.IconSize * 0.7f));
        Follow(line, Along, separator, At(0, LineWidth(g)));
        barLayer.Children.InsertAtTop(line);
    }

    /// <summary>Running and active marks only; the items must be those of the last Build.</summary>
    public void UpdateState(IReadOnlyList<DockItem> model)
    {
        if (geometry is not { } g) return;
        foreach (DockItem item in model)
        {
            if (!items.TryGetValue(item.Target, out var visuals)) continue;
            if (visuals.Line != null) visuals.Line.Brush = compositor.Paint(theme.Separator); // the theme may be another one
            SpriteVisual dot = visuals.Dot;
            dot.IsVisible = item.Running;
            if (!item.Running) continue;
            float height = MathF.Round(3.5f * g.Scale), width = item.Active ? MathF.Round(18 * g.Scale) : height;
            dot.Brush = item.Active ? compositor.Gradient(theme.Mark, g.Upright) : compositor.Paint(theme.Indicator);
            dot.Size = Size2(g, width, height);
            dot.Clip = Rounded(dot.Size, height / 2);
            dot.Offset = Place3(g, 0, g.Across(g.IconBottom + 4 * g.Scale, height));
            Follow(dot, Along, visuals.Place, At(width / 2, width));
        }
    }

    /// <summary>Shows the name above or beside an item and follows it as it moves.</summary>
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
        bubble.Brush = compositor.Paint(theme.LabelBackground);
        bubble.Size = new(width, g.LabelHeight);
        bubble.Clip = Rounded(bubble.Size, 8 * g.Scale);
        var (length, depth) = g.Upright ? (g.LabelHeight, width) : (width, g.LabelHeight);
        bubble.Offset = Place3(g, 0, g.Across(g.LabelBottom - depth, depth));
        Follow(bubble, Along, item.Place, $"Round({At(length / 2, length)})"); // whole pixels keep the text sharp
        var text = compositor.CreateSpriteVisual();
        text.Brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        text.Size = new(image.Width, image.Height);
        text.Offset = new(side, MathF.Round((g.LabelHeight - image.Height) / 2), 0);
        bubble.Children.InsertAtTop(text);
        bubble.Children.InsertAtTop(compositor.Ring(bubble.Size, 8 * g.Scale, MathF.Max(1, MathF.Round(g.Scale)), compositor.Paint(theme.Label with { A = 0x24 }))); // or it could hardly be told from a dark wallpaper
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
        line.Brush = compositor.Paint(theme.ActiveIndicator);
        line.Size = Size2(g, width, g.IconSize);
        line.Clip = Rounded(line.Size, width / 2);
        line.Offset = Place3(g, 0, g.Across(g.IconBottom - g.IconSize, g.IconSize));
        Follow(line, Along, at, At(width / 2, width));
        itemLayer.Children.InsertAtTop(line);
        insertion = (line, at);
    }

    /// <summary>Marks the item that the keyboard is on, or none. Shown again after each Build.</summary>
    public void ShowFocus(string? target)
    {
        focus?.Parent?.Children.Remove(focus);
        focus = null;
        if (geometry is not { } g || target == null || !items.TryGetValue(target, out var item)) return;
        // Two rings, one light and one dark, so it stands out on any background. It grows and moves with the icon.
        float line = MathF.Max(2, MathF.Round(2 * g.Scale)), room = 3 * line;
        Vector2 size = item.Icon.Size + new Vector2(2 * room);
        focus = compositor.CreateShapeVisual();
        focus.Size = size;
        focus.Offset = new(-room, -room, 0);
        foreach (var (inset, colour) in new[] { (line / 2, theme.LabelBackground), (line * 1.5f, theme.Label) })
        {
            var ring = compositor.CreateRoundedRectangleGeometry();
            ring.Offset = new(inset);
            ring.Size = size - new Vector2(2 * inset);
            ring.CornerRadius = new(MathF.Min(g.IconSize * 0.25f, MathF.Min(ring.Size.X, ring.Size.Y) / 2));
            var shape = compositor.CreateSpriteShape(ring);
            shape.StrokeBrush = compositor.Paint(colour);
            shape.StrokeThickness = line;
            focus.Shapes.Add(shape);
        }
        item.Icon.Children.InsertAtTop(focus);
    }

    /// <summary>Marks these items with a number, or a dot. All others lose theirs.</summary>
    public void ShowBadges(IReadOnlyDictionary<string, Badge> value)
    {
        if (value.Count == badges.Count && value.All(b => badges.TryGetValue(b.Key, out Badge old) && old.Text == b.Value.Text)) return;
        badges = value;
        DrawBadges();
    }

    void DrawBadges()
    {
        foreach (var (icon, old) in bubbles) icon.Children.Remove(old);
        bubbles.Clear();
        if (geometry is not { } g) return;
        float sharp = 1 + (float)g.Magnifier.Amount; // drawn for the largest size it can have
        foreach (var (target, badge) in badges)
        {
            if (!items.TryGetValue(target, out var item)) continue;
            bool dot = badge.Text == "";
            float height = MathF.Round((dot ? 12 : 18) * g.Scale), width = height;
            var bubble = compositor.CreateSpriteVisual(); // it grows and moves with the icon
            bubble.Brush = compositor.Paint(theme.Badge);
            if (!dot)
            {
                IconImage image = TextImage.Draw(badge.Text, (int)MathF.Round(11.5f * g.Scale * sharp), 200, theme.BadgeText.R, theme.BadgeText.G, theme.BadgeText.B);
                var size = new Vector2(image.Width, image.Height) / sharp;
                width = MathF.Max(height, size.X + 9 * g.Scale);
                var text = compositor.CreateSpriteVisual();
                text.Brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
                text.Size = size;
                text.Offset = new((width - size.X) / 2, (height - size.Y) / 2, 0);
                bubble.Children.InsertAtTop(text);
            }
            bubble.Size = new(width, height);
            bubble.Clip = Rounded(bubble.Size, height / 2);
            bubble.Offset = new(g.Mirrored ? -4 * g.Scale : g.IconSize - width + 4 * g.Scale, -4 * g.Scale, 0); // the top corner where the name ends
            item.Icon.Children.InsertAtTop(bubble);
            bubbles.Add((item.Icon, bubble));
        }
    }

    public void HideLabel() { labelled = null; labelLayer.Children.RemoveAll(); }

    void AddBar(DockGeometry g)
    {
        var bar = compositor.CreateContainerVisual();
        string size = g.Upright ? "Size.Y" : "Size.X";
        bar.Offset = Place3(g, 0, g.Across(g.BarTop, g.BarHeight));
        bar.Size = Size2(g, 0, g.BarHeight);
        Follow(bar, Along, g.Mirrored ? g.BarRight : g.BarLeft, At(0, 0));
        FollowWidth(bar, size, g, 0);
        float radius = MathF.Min((float)theme.CornerRadius * g.Scale, g.BarHeight / 2);
        RectangleClip clip = Rounded(bar.Size, radius);
        FollowWidth(clip, g.Upright ? "Bottom" : "Right", g, 0);
        bar.Clip = clip;

        foreach (CompositionBrush brush in compositor.Background(Gradient(theme.Tint), theme.Blur))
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
        outline.Size = Size2(g, 0, g.BarHeight - stroke);
        FollowWidth(outline, size, g, stroke);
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
        using ExpressionAnimation e = compositor.CreateExpressionAnimation(Resting().Replace(formula, "h.Home"));
        e.SetReferenceParameter("h", place.Set);
        SetCommon(e);
        visual.StartAnimation(property, e);
    }

    /// <summary>The bar's length: where its far end has moved to, minus where its near end has.</summary>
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

    RectangleClip Rounded(Vector2 size, float radius) => compositor.Rounded(size, radius);
    CompositionLinearGradientBrush Gradient(IReadOnlyList<Argb> colours) => compositor.Gradient(colours, down: geometry!.Upright || theme.Vertical); // runs along the dock, unless the theme says otherwise

    public void Dispose() { target.Dispose(); surfaces.Dispose(); compositor.Dispose(); }
}
