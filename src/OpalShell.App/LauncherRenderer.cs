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
    LauncherLayout layout;
    IReadOnlyList<LauncherItem> items = [];
    readonly Func<string, IconImage?> picture;
    readonly ContainerVisual root, content; // content moves up when scrolling
    readonly ContainerVisual selection;
    readonly SpriteVisual bar;
    readonly ContainerVisual field; // what the search box shows
    SpriteVisual? note;
    readonly ContainerVisual toggle, account; // the contents of those buttons
    SpriteVisual? avatar; // the account's picture
    string accountPicture = "";
    readonly ContainerVisual focus; // around the button in use
    readonly SpriteVisual line; // shows where a dragged item would go
    bool selecting;
    readonly HashSet<int> made = []; // the items that have been drawn
    readonly Dictionary<string, SpriteVisual> icons = new(StringComparer.OrdinalIgnoreCase); // by app, also the small ones on folders
    readonly List<SpriteVisual> drawn = []; // everything that belongs to the items

    /// <param name="picture">An app's icon, or null while it isn't loaded.</param>
    public LauncherRenderer(nint hwnd, Theme theme, LauncherLayout layout, Func<string, IconImage?> picture)
    {
        (this.theme, this.layout, this.picture) = (theme, layout, picture);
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

        root.Children.InsertAtTop(bar = compositor.CreateSpriteVisual());
        bar.Brush = compositor.Paint(theme.Label with { A = 0x70 });

        Box box = layout.Search;
        var back = compositor.CreateSpriteVisual();
        back.Brush = compositor.Paint(theme.Label with { A = 0x14 });
        back.Offset = new(box.X, box.Y, 0);
        back.Size = new(box.Width, box.Height);
        back.Clip = compositor.Rounded(back.Size, 10 * scale);
        root.Children.InsertAtTop(back);
        back.Children.InsertAtTop(field = compositor.CreateContainerVisual());

        Box all = layout.Button(LauncherButton.All);
        SpriteVisual plate = Plate(all, 0x14);
        root.Children.InsertAtTop(plate);

        // The bar at the bottom.
        var edge = compositor.CreateSpriteVisual();
        edge.Brush = compositor.Paint(theme.Label with { A = 0x24 });
        edge.Offset = new(stroke, layout.Height - layout.Footer, 0);
        edge.Size = new(layout.Width - 2 * stroke, stroke);
        root.Children.InsertAtTop(edge);
        root.Children.InsertAtTop(focus = compositor.CreateContainerVisual());
        root.Children.InsertAtTop(toggle = compositor.CreateContainerVisual());
        toggle.Offset = new(all.X, all.Y, 0);
        root.Children.InsertAtTop(account = compositor.CreateContainerVisual());
        foreach (var (button, glyph) in new[] { (LauncherButton.Settings, "\uE713"), (LauncherButton.Folder, "\uE8B7"), (LauncherButton.Power, "\uE7E8") })
        {
            Box at = layout.Button(button);
            SpriteVisual symbol = Text(glyph, 18, at.Width, face: "Segoe Fluent Icons");
            symbol.Offset = new(at.X + MathF.Round((at.Width - symbol.Size.X) / 2), at.Y + MathF.Round((at.Height - symbol.Size.Y) / 2), 0);
            root.Children.InsertAtTop(symbol);
        }

        content.Children.InsertAtTop(line = compositor.CreateSpriteVisual());
        line.Brush = compositor.Paint(theme.ActiveIndicator);
        line.Size = new(MathF.Round(3 * scale), layout.CellHeight - 6 * inset);
        line.Clip = compositor.Rounded(line.Size, line.Size.X / 2);
        line.IsVisible = false;
    }

    SpriteVisual Plate(Box box, byte strength)
    {
        var plate = compositor.CreateSpriteVisual();
        plate.Brush = compositor.Paint(theme.Label with { A = strength });
        plate.Offset = new(box.X, box.Y, 0);
        plate.Size = new(box.Width, box.Height);
        plate.Clip = compositor.Rounded(plate.Size, 10 * (float)layout.Scale);
        return plate;
    }

    void Clear(ContainerVisual container)
    {
        foreach (Visual old in container.Children.ToList()) if (old is SpriteVisual sprite) Free(sprite); else old.Dispose();
        container.Children.RemoveAll();
    }

    /// <summary>Names the button at the top.</summary>
    /// <param name="back">It leads back to the pinned apps, not to all apps.</param>
    public void ShowToggle(bool back)
    {
        Clear(toggle);
        Box box = layout.Button(LauncherButton.All);
        float scale = (float)layout.Scale;
        SpriteVisual symbol = Text(back ? "\uE72B" : "\uE71D", 14, box.Width, face: "Segoe Fluent Icons"), name = Text(back ? "Pinned" : "All apps", 14, box.Width - (int)(40 * scale));
        float gap = MathF.Round(9 * scale), left = MathF.Round((box.Width - symbol.Size.X - gap - name.Size.X) / 2);
        symbol.Offset = new(left, MathF.Round((box.Height - symbol.Size.Y) / 2), 0);
        name.Offset = new(left + symbol.Size.X + gap, MathF.Round((box.Height - name.Size.Y) / 2), 0);
        toggle.Children.InsertAtTop(symbol);
        toggle.Children.InsertAtTop(name);
    }

    /// <summary>Shows the user's name and picture.</summary>
    /// <param name="pictureOf">Its name for SetPicture, or "" for a plain figure.</param>
    /// <returns>The width of the button.</returns>
    public int ShowAccount(string name, string pictureOf)
    {
        float scale = (float)layout.Scale, size = MathF.Round(32 * scale), pad = MathF.Round(6 * scale);
        Box settings = layout.Button(LauncherButton.Settings), box = layout.Button(LauncherButton.Account);
        account.Offset = new(box.X, box.Y, 0);
        var plate = compositor.CreateSpriteVisual();
        plate.Brush = compositor.Paint(theme.Label with { A = 0x2C });
        plate.Size = new(size);
        plate.Offset = new(pad, MathF.Round((box.Height - size) / 2), 0);
        plate.Clip = compositor.Rounded(plate.Size, size / 2);
        account.Children.InsertAtTop(plate);
        SpriteVisual figure = Text("\uE77B", 16, (int)size, face: "Segoe Fluent Icons");
        figure.Offset = new(MathF.Round((size - figure.Size.X) / 2), MathF.Round((size - figure.Size.Y) / 2), 0);
        plate.Children.InsertAtTop(figure);
        plate.Children.InsertAtTop(avatar = compositor.CreateSpriteVisual());
        avatar.Size = plate.Size;
        accountPicture = pictureOf;
        if (pictureOf != "" && picture(pictureOf) is { } image) SetPicture(pictureOf, image);
        SpriteVisual label = Text(name, 14, Math.Max(1, settings.X - box.X - (int)(70 * scale)));
        label.Offset = new(pad + size + MathF.Round(11 * scale), MathF.Round((box.Height - label.Size.Y) / 2), 0);
        account.Children.InsertAtTop(label);
        return (int)(label.Offset.X + label.Size.X + MathF.Round(14 * scale));
    }

    /// <summary>Marks a button instead of an item, or the item again for null.</summary>
    /// <param name="hint">Shown beside the symbols at the bottom, or "".</param>
    public void Focus(LauncherButton? button, string hint)
    {
        Clear(focus);
        selection.IsVisible = selecting && button == null;
        if (button is not { } b) return;
        Box box = layout.Button(b);
        float scale = (float)layout.Scale;
        focus.Children.InsertAtTop(Plate(box, 0x1E));
        ShapeVisual ring = Ring(new(box.Width, box.Height), 10 * scale, MathF.Max(1, MathF.Round(1.5f * scale)), compositor.Paint(theme.ActiveIndicator));
        ring.Offset = new(box.X, box.Y, 0);
        focus.Children.InsertAtTop(ring);
        if (hint == "") return;
        Box first = layout.Button(LauncherButton.Settings);
        SpriteVisual text = Text(hint, 13, Math.Max(1, first.X - layout.Button(LauncherButton.Account).Right - (int)(20 * scale)));
        text.Offset = new(first.X - text.Size.X - MathF.Round(10 * scale), box.Y + MathF.Round((box.Height - text.Size.Y) / 2), 0);
        focus.Children.InsertAtTop(text);
    }

    /// <summary>Shows where a dragged item would go, unless it goes into another one.</summary>
    public void ShowPlace(LauncherPlace? place)
    {
        line.IsVisible = place is { Into: false };
        if (place is not { Into: false } p) return;
        Box cell = layout.Cell(p.AtEnd ? p.Index - 1 : p.Index);
        float x = (p.AtEnd ? cell.Right : cell.X) - line.Size.X / 2;
        line.Offset = new(Math.Clamp(x, 0, layout.View.Width - line.Size.X), cell.Y + (cell.Height - line.Size.Y) / 2, 0);
    }

    /// <summary>Shows these items instead, from the first line on.</summary>
    /// <param name="message">Shown if there are none.</param>
    public void SetApps(LauncherLayout layout, IReadOnlyList<LauncherItem> items, string message)
    {
        (this.layout, this.items) = (layout, items);
        foreach (SpriteVisual old in drawn)
        {
            content.Children.Remove(old);
            Free(old);
        }
        drawn.Clear();
        icons.Clear();
        made.Clear();
        selection.IsVisible = selecting = false;
        bar.IsVisible = layout.MaxScroll > 0;
        bar.Size = new(MathF.Round(4 * (float)layout.Scale), BarHeight);
        bar.Clip = compositor.Rounded(bar.Size, bar.Size.X / 2);
        if (note != null)
        {
            root.Children.Remove(note);
            Free(note);
            note = null;
        }
        if (items.Count == 0)
        {
            note = Text(message, 14, layout.View.Width);
            note.Offset = new(MathF.Round((layout.Width - note.Size.X) / 2), layout.View.Y + MathF.Round((layout.View.Height - note.Size.Y) / 2), 0);
            root.Children.InsertAtTop(note);
        }
        ScrollTo(0, false);
    }

    /// <summary>Gives back a picture's graphics memory now. .NET would not hurry, as it can't see that memory.</summary>
    static void Free(SpriteVisual visual)
    {
        if (visual.Brush is CompositionSurfaceBrush brush)
        {
            (brush.Surface as CompositionDrawingSurface)?.Dispose();
            brush.Dispose();
        }
        visual.Dispose();
    }

    /// <summary>Shows what is typed in the search box.</summary>
    public void ShowSearch(string text) => ShowField("\uE721", text, "Type to search", typing: true); // a magnifying glass

    /// <summary>Shows the name of the open folder in place of the search box.</summary>
    /// <param name="typing">It is being typed.</param>
    public void ShowFolder(string name, bool typing) => ShowField("\uE8B7", name, "Name this folder", typing); // a folder

    /// <param name="hint">Shown while there is no text.</param>
    /// <param name="typing">With a cursor behind the text. Otherwise a pencil shows that it can be changed.</param>
    void ShowField(string symbol, string text, string hint, bool typing)
    {
        foreach (Visual old in field.Children.ToList()) Free((SpriteVisual)old);
        field.Children.RemoveAll();
        float scale = (float)layout.Scale, left = MathF.Round(38 * scale);
        Put(Text(symbol, 15, layout.Search.Height, face: "Segoe Fluent Icons"), MathF.Round(12 * scale));
        int room = layout.Search.Width - (int)(98 * scale), longest = Math.Max(8, (int)(room / (9 * scale)));
        SpriteVisual line = Text(text == "" ? hint : typing && text.Length > longest ? "\u2026" + text[^longest..] : text, 14, room);
        line.Opacity = text == "" ? 0.75f : 1;
        Put(line, left);
        if (!typing)
        {
            SpriteVisual pencil = Text("\uE70F", 13, layout.Search.Height, face: "Segoe Fluent Icons");
            pencil.Opacity = 0.75f;
            Put(pencil, layout.Search.Width - pencil.Size.X - MathF.Round(12 * scale));
            return;
        }
        var cursor = compositor.CreateSpriteVisual();
        cursor.Brush = compositor.Paint(theme.ActiveIndicator);
        cursor.Size = new(MathF.Max(1, MathF.Round(1.5f * scale)), MathF.Round(18 * scale));
        Put(cursor, left + (text == "" ? -MathF.Round(3 * scale) : line.Size.X + MathF.Round(scale)));

        void Put(SpriteVisual visual, float x)
        {
            visual.Offset = new(x, MathF.Round((layout.Search.Height - visual.Size.Y) / 2), 0);
            field.Children.InsertAtTop(visual);
        }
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

    SpriteVisual Text(string text, double size, int room, int lines = 1, string? face = null)
    {
        IconImage image = TextImage.Draw(text, (int)Math.Round(size * layout.Scale), room, theme.Label.R, theme.Label.G, theme.Label.B, face, lines);
        var visual = compositor.CreateSpriteVisual();
        visual.Brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        visual.Size = new(image.Width, image.Height);
        return visual;
    }

    public void ScrollTo(int scroll, bool animate)
    {
        var (first, end) = layout.Visible(scroll);
        for (int i = first; i < end; i++) if (made.Add(i)) AddItem(i);
        Slide(content, -scroll);
        if (layout.MaxScroll == 0) return;
        bar.Offset = bar.Offset with { X = layout.Width - layout.Padding / 2f - bar.Size.X / 2 };
        Slide(bar, layout.View.Y + (float)scroll / layout.MaxScroll * (layout.View.Height - BarHeight));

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

    void AddItem(int index)
    {
        LauncherItem item = items[index];
        Box cell = layout.Cell(index);
        float scale = (float)layout.Scale, left = cell.X + (cell.Width - layout.IconSize) / 2, top = cell.Y + MathF.Round(12 * scale);
        if (item.App != null) AddIcon(item.App.Target, left, top, layout.IconSize);
        else
        {
            var plate = compositor.CreateSpriteVisual();
            plate.Brush = compositor.Paint(theme.Label with { A = 0x2C });
            plate.Size = new(layout.IconSize);
            plate.Offset = new(left, top, 0);
            plate.Clip = compositor.Rounded(plate.Size, layout.IconSize * 0.22f);
            Add(plate);
            // The first four apps, in two lines.
            float gap = MathF.Round(layout.IconSize * 0.1f), small = MathF.Floor((layout.IconSize - 3 * gap) / 2);
            for (int i = 0; i < Math.Min(4, item.Inside.Count); i++)
                AddIcon(item.Inside[i].Target, left + gap + i % 2 * (small + gap), top + gap + i / 2 * (small + gap), small);
        }
        SpriteVisual name = Text(item.Name, 12.5, cell.Width - (int)(14 * scale), 2);
        name.Offset = new(cell.X + MathF.Round((cell.Width - name.Size.X) / 2), top + layout.IconSize + MathF.Round(8 * scale), 0);
        Add(name);

        void AddIcon(string app, float x, float y, float size)
        {
            var icon = icons[app] = compositor.CreateSpriteVisual();
            icon.Size = new(size);
            icon.Offset = new(x, y, 0);
            if (picture(app) is { } image) SetPicture(app, image);
            Add(icon);
        }

        void Add(SpriteVisual visual)
        {
            content.Children.InsertAtTop(visual);
            drawn.Add(visual);
        }
    }

    /// <summary>An app's icon has been loaded.</summary>
    public void SetPicture(string app, IconImage image)
    {
        SpriteVisual? icon = app == accountPicture ? avatar : icons.GetValueOrDefault(app);
        if (icon == null) return; // it is asked for when it comes into view
        var brush = compositor.CreateSurfaceBrush(surfaces.Create(image));
        brush.Stretch = CompositionStretch.Uniform;
        icon.Brush = brush;
    }

    public void Select(int index)
    {
        selection.IsVisible = selecting = index >= 0;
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
