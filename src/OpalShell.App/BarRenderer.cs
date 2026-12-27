using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace OpalShell.App;

/// <summary>One button of the menu bar: a picture or a symbol, a text, or both.</summary>
/// <param name="Hint">What a screen reader says, and the tooltip.</param>
/// <param name="Faint">Turned off.</param>
/// <param name="Pill">On a rounded plate of its own, with its picture cut to match: the status island.</param>
/// <param name="Strong">In the theme's own color, to be noticed. Only for a pill.</param>
/// <param name="Numbers">The text has numbers that change often. Each has the same room whatever its digits, and no digit is drawn twice. It can also have symbols.</param>
sealed record BarButton(string Key, string Hint, string Text = "", string Symbol = "", IconImage? Image = null, bool Faint = false, bool Numbers = false, bool Pill = false, bool Strong = false);

/// <summary>Draws the menu bar.</summary>
sealed class BarRenderer : IDisposable
{
    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly SurfaceFactory surfaces;
    readonly Theme theme;
    readonly double scale;
    readonly ContainerVisual root, background, marks, content;
    readonly Dictionary<string, SpriteVisual> pieces = []; // of texts with numbers
    int digitWidth;
    readonly Dictionary<string, SpriteVisual> plates = []; // behind the parts of the island, by key
    readonly HashSet<Box> pills = []; // where they are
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
        compositor.Backdrop(background, compositor.Gradient(look.Bar, look.BarTint != null || look.Vertical), look.Blur);
    }

    int Px(double value) => (int)Math.Round(value * scale);

    /// <summary>Shows these buttons.</summary>
    /// <returns>Where they are.</returns>
    public BarLayout Show(BarButton? app, IReadOnlyList<BarButton> middle, IReadOnlyList<BarButton> right)
    {
        List<BarButton> all = app == null ? [.. middle, .. right] : [app, .. middle, .. right];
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
        BarLayout layout = BarLayout.Create(width, scale, app == null ? null : (app.Key, Width(app)), right.Select(b => (b.Key, Width(b))).ToList(), Words.RightToLeft, middle.Select(b => (b.Key, Width(b))).ToList());
        pills.Clear();
        foreach (var (key, (_, visual)) in drawn)
        {
            Box? box = layout.Find(key);
            visual.IsVisible = box != null;
            if (box is not { } b) continue;
            visual.Offset = new(b.X, 0, 0);
            visual.Clip = visual.Size.X > b.Width ? compositor.Rounded(new(b.Width, b.Height), 0) : null;
            if (!plates.TryGetValue(key, out SpriteVisual? plate)) continue;
            pills.Add(b);
            Box inside = Inside(b with { X = 0 });
            plate.Offset = new(inside.X, inside.Y, 0);
            plate.Size = new(inside.Width, inside.Height);
            plate.Clip = compositor.Rounded(plate.Size, inside.Height / 2f);
        }
        return layout;

        int Width(BarButton b) => (int)drawn[b.Key].Visual.Size.X;
    }

    void Remove(string key)
    {
        plates.Remove(key); // it goes with the rest of the button
        ContainerVisual old = drawn[key].Visual;
        content.Children.Remove(old);
        Visuals.Clear(old);
        old.Dispose();
        drawn.Remove(key);
    }

    ContainerVisual Draw(BarButton button)
    {
        var visual = compositor.CreateContainerVisual();
        int height = (int)root.Size.Y, side = Px(button.Pill ? 10 : 6), x = side;
        SpriteVisual? plate = null;
        if (button.Pill) visual.Children.InsertAtBottom(plates[button.Key] = plate = compositor.Plate(new(0, 0, 1, 1), 0, button.Strong ? theme.ActiveIndicator with { A = 255 } : theme.Label with { A = 0x1C }));
        Argb ink = button.Strong ? theme.OnAccent : theme.Label;
        SpriteVisual? picture = button.Image != null ? compositor.Picture(surfaces, button.Image) : button.Symbol != "" ? compositor.Text(surfaces, button.Symbol, Px(16), 2 * height, ink, Visuals.Symbols) : null;
        if (button.Faint) picture!.Opacity = 0.45f;
        if (button.Image != null) picture!.Size = new(Px(button.Text == "" ? 16 : 18));
        if (button.Image != null && button.Pill) picture!.Clip = compositor.Rounded(picture.Size, Px(5));
        if (button.Text == "")
        {
            int width = Px(24); // the icons stand close together
            picture?.Centre(new(0, 0, width, height));
            visual.Size = new(width, height);
        }
        else
        {
            if (picture != null) { picture.Centre(new(x, 0, (int)picture.Size.X, height)); x += (int)picture.Size.X + Px(8); }
            Visual text = button.Numbers ? Numbers(button.Text) : compositor.Text(surfaces, button.Text, Px(13), Px(260), ink);
            if (button.Pill && button.Faint) text.Opacity = 0.7f;
            text.Centre(new(x, 0, (int)text.Size.X, height));
            visual.Children.InsertAtTop(text);
            int step = !button.Numbers && button.Text.Any(char.IsAsciiDigit) ? Px(6) : 1; // so that the neighbors don't move with every minute
            visual.Size = new((x + (int)text.Size.X + side + step - 1) / step * step, height);
        }
        if (picture != null) visual.Children.InsertAtTop(picture);
        if (Words.RightToLeft) foreach (Visual part in visual.Children) if (part != plate) part.Offset = part.Offset with { X = visual.Size.X - part.Offset.X - part.Size.X };
        return visual;
    }

    /// <summary>A text put together from its digits and what is between them.</summary>
    ContainerVisual Numbers(string text)
    {
        const char room = '\u2007'; // a space as wide as a digit
        if (digitWidth == 0) digitWidth = "0123456789".Max(d => (int)Piece(d.ToString()).Size.X);
        var all = compositor.CreateContainerVisual();
        float x = 0, height = text.Max(c => Piece(IsSymbol(c) ? c.ToString() : "0").Size.Y);
        for (int i = 0; i < text.Length;)
        {
            if (IsSymbol(text[i]))
            {
                Put(text[i++].ToString());
                x += Px(4);
                continue;
            }
            int from = i;
            while (i < text.Length && IsNumber(text[i])) i++;
            if (i > from) // a number, at the right of its place
            {
                List<string> digits = text[from..i].Where(c => c != room).Select(c => c.ToString()).ToList();
                float end = x + (i - from) * digitWidth;
                x = end - digits.Sum(d => Piece(d).Size.X);
                foreach (string digit in digits) Put(digit);
                x = end;
            }
            from = i;
            while (i < text.Length && !IsNumber(text[i]) && !IsSymbol(text[i])) i++;
            if (i > from) Put(text[from..i]);
        }
        all.Size = new(x, height);
        return all;

        static bool IsNumber(char c) => c == room || char.IsAsciiDigit(c);

        void Put(string text)
        {
            SpriteVisual known = Piece(text), piece = compositor.CreateSpriteVisual();
            (piece.Brush, piece.Size, piece.Offset) = (known.Brush, known.Size, new(x, MathF.Round((height - known.Size.Y) / 2), 0));
            all.Children.InsertAtTop(piece);
            x += piece.Size.X;
        }
    }

    static bool IsSymbol(char c) => c is >= '\uE000' and <= '\uF8FF'; // of the font with symbols

    SpriteVisual Piece(string text) => pieces.TryGetValue(text, out SpriteVisual? piece) ? piece : pieces[text] = IsSymbol(text[0]) ? compositor.Text(surfaces, text, Px(15), Px(40), theme.Label, Visuals.Symbols) : compositor.Text(surfaces, text, Px(13), Px(260), theme.Label);

    /// <summary>Marks the button that is open or under the pointer, and the one the keyboard is on.</summary>
    public void Mark(IEnumerable<Box> lit, Box? focus)
    {
        Visuals.Clear(marks);
        foreach (Box box in lit) marks.Children.InsertAtTop(compositor.Plate(Inside(box), Radius(box), theme.Label with { A = 0x24 }));
        if (focus is not { } f) return;
        Box at = Inside(f);
        ShapeVisual ring = compositor.Ring(new(at.Width, at.Height), Radius(f), MathF.Max(1, MathF.Round(1.5f * (float)scale)), compositor.Paint(theme.ActiveIndicator));
        ring.Offset = new(at.X, at.Y, 0);
        marks.Children.InsertAtTop(ring);

        float Radius(Box box) => pills.Contains(box) ? Inside(box).Height / 2f : Px(6);
    }

    /// <summary>The part of a button that is lit.</summary>
    Box Inside(Box box) => new(box.X, Px(2), box.Width, (int)root.Size.Y - 2 * Px(2) - 1);

    public void Dispose() { target.Dispose(); surfaces.Dispose(); compositor.Dispose(); }
}
