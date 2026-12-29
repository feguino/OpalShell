using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace OpalShell.App;

/// <summary>One button of the menu bar: a picture, a symbol or a wave, a text, or both.</summary>
/// <param name="Hint">What a screen reader says, and the tooltip.</param>
/// <param name="Faint">Turned off.</param>
/// <param name="Pill">On a rounded plate of its own, with its picture cut to match: the status island.</param>
/// <param name="Strong">To be noticed: a pill in the theme's own color, or heavier letters for others.</param>
/// <param name="Wave">Bars instead of a picture: moving, or at rest. Only for a pill.</param>
/// <param name="Room">Longer text is cut.</param>
/// <param name="Before">A quieter text in front of the other.</param>
/// <param name="Numbers">The text has numbers that change often. Each has the same room whatever its digits, and no digit is drawn twice. It can also have symbols, and speeds between two tabs, which always have the same room.</param>
sealed record BarButton(string Key, string Hint, string Text = "", string Symbol = "", IconImage? Image = null, bool Faint = false, bool Numbers = false, bool Pill = false, bool Strong = false, bool? Wave = null, int Room = 260, string Before = "");

/// <summary>Draws the menu bar.</summary>
sealed class BarRenderer : IDisposable
{
    readonly Compositor compositor = new();
    readonly DesktopWindowTarget target;
    readonly SurfaceFactory surfaces;
    readonly Theme theme;
    readonly BarMeasures sizes;
    readonly double scale; // of the items
    readonly ContainerVisual root, background, marks, content;
    readonly Dictionary<string, SpriteVisual> pieces = []; // of texts with numbers
    int digitWidth;
    readonly Dictionary<string, Pill> pills = []; // the parts of the island, by key
    bool disposed;

    /// <summary>Buttons slide to a new place instead of being there at once.</summary>
    public bool Slides { get; set; }

    /// <summary>The frame of a part of the island. It stays while what is in it is drawn again, so that it can change its size smoothly.</summary>
    /// <param name="Frame">Its zero is where reading starts: at the right for languages written from right to left.</param>
    /// <param name="Edge">Cuts the plate and the text to the size of now.</param>
    sealed record Pill(ContainerVisual Frame, SpriteVisual Plate, RectangleClip Edge) { public Box? Place { get; set; } public Wave? Wave { get; set; } }
    readonly Dictionary<string, (BarButton Button, ContainerVisual Visual)> drawn = []; // by key; a button that stays the same isn't drawn again
    int appWidth; // with its whole name
    bool open; // something is, so it has its glint

    public BarRenderer(nint hwnd, Theme theme, int width, int height, BarMeasures sizes)
    {
        (this.theme, this.sizes, scale) = (theme, sizes, sizes.Items);
        target = compositor.CreateTarget(hwnd);
        surfaces = new SurfaceFactory(compositor);
        root = compositor.CreateContainerVisual();
        root.Size = new(width, height);
        target.Root = root;
        root.Children.InsertAtTop(background = compositor.CreateContainerVisual());
        background.Size = root.Size;
        SetBackground(theme);
        var edge = compositor.CreateSpriteVisual();
        float line = MathF.Max(1, MathF.Round((float)sizes.Scale));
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

    /// <summary>Moves the bar up out of its window, or back.</summary>
    public void Slide(bool away, bool animate)
    {
        float to = away ? -root.Size.Y : 0;
        root.IsVisible = true;
        root.StopAnimation("Offset.Y");
        if (!animate) { root.Offset = new(0, to, 0); return; }
        using var a = compositor.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(1, to, compositor.Ease());
        a.Duration = TimeSpan.FromMilliseconds(DockRenderer.SlideMs);
        root.StartAnimation("Offset.Y", a);
    }

    /// <summary>Stops drawing until the next Slide.</summary>
    public void Rest() => root.IsVisible = false;

    int Px(double value) => (int)Math.Round(value * scale);

    /// <summary>Shows these buttons.</summary>
    /// <param name="grouped">With more room between the different kinds of items.</param>
    /// <returns>Where they are.</returns>
    public BarLayout Show(BarButton? app, IReadOnlyList<BarButton> middle, IReadOnlyList<BarButton> right, bool grouped = true)
    {
        List<BarButton> all = app == null ? [.. middle, .. right] : [app, .. middle, .. right];
        bool animate = drawn.Count > 0 && DockWindow.Animations;
        var made = new HashSet<string>();
        foreach (string gone in drawn.Keys.Except(all.Select(b => b.Key)).ToList())
        {
            if (pills.Remove(gone, out Pill? its)) { its.Wave?.Stop(); drawn.Remove(gone); Leave(its.Frame, animate, whole: true); }
            else Remove(gone, false);
        }
        foreach (BarButton button in all)
        {
            bool fade = animate && button.Pill && !button.Numbers; // numbers change too often
            if (drawn.TryGetValue(button.Key, out var old))
            {
                if (old.Button with { Hint = button.Hint } == button) continue;
                Remove(button.Key, fade);
            }
            ContainerVisual visual = Draw(button);
            drawn[button.Key] = (button, visual);
            made.Add(button.Key);
            if (button == app) appWidth = (int)visual.Size.X;
            if (!button.Pill) { content.Children.InsertAtTop(visual); continue; }
            if (!pills.TryGetValue(button.Key, out Pill? pill))
            {
                pills[button.Key] = pill = new(compositor.CreateContainerVisual(), compositor.CreateSpriteVisual(), compositor.Rounded(default, PillHeight / 2f));
                pill.Plate.Size = new(root.Size.X, root.Size.Y); // more than is ever seen of it
                pill.Plate.Offset = new(Words.RightToLeft ? -root.Size.X : 0, 0, 0);
                (pill.Edge.Top, pill.Edge.Bottom) = (PillTop, PillTop + PillHeight);
                pill.Frame.Clip = pill.Edge;
                pill.Frame.Children.InsertAtTop(pill.Plate);
                content.Children.InsertAtTop(pill.Frame);
            }
            pill.Plate.Brush = compositor.Paint(button.Strong ? theme.ActiveIndicator with { A = 255 } : theme.Label with { A = 0x1C });
            visual.Offset = new(Words.RightToLeft ? -visual.Size.X : 0, 0, 0);
            pill.Frame.Children.InsertAtTop(visual);
            if (fade) Animate(visual, "Opacity", 0, 1);
            if (button.Wave is not { } plays) continue;
            if (pill.Wave == null) // it goes on while the text beside it changes
            {
                pill.Wave = new(compositor, theme.BarAccent, WaveBar, WaveStep, Px(13));
                pill.Wave.Visual.Centre(new(Words.RightToLeft ? -PillSide - WaveWidth : PillSide, 0, WaveWidth, (int)root.Size.Y));
                pill.Frame.Children.InsertAtTop(pill.Wave.Visual);
            }
            pill.Wave.Show(plays, DockWindow.Animations);
        }
        int width = (int)root.Size.X;
        BarLayout layout = BarLayout.Create(width, sizes, app == null ? null : (app.Key, appWidth), right.Select(b => (b.Key, Width(b))).ToList(), Words.RightToLeft, middle.Select(b => (b.Key, Width(b))).ToList(), grouped ? k => MenuBar.ItemOf(k) is { } item ? BarItems.GroupOf(item) : 0 : null);
        if (app != null && layout.Find(app.Key) is { } room && Math.Min(room.Width, appWidth) != Width(app)) // a long name ends with "…", and is whole again once there is room
        {
            Remove(app.Key, false);
            ContainerVisual visual = Draw(app, room.Width);
            drawn[app.Key] = (app, visual);
            content.Children.InsertAtTop(visual);
        }
        foreach (var (key, (_, visual)) in drawn)
        {
            Box? box = layout.Find(key);
            if (pills.TryGetValue(key, out Pill? pill)) { Move(pill, box, animate); continue; }
            visual.IsVisible = box != null;
            if (box is not { } b) continue;
            if (Slides && animate && !made.Contains(key)) Animate(visual, "Offset.X", null, b.X); else Put(visual, b.X);
            visual.Clip = visual.Size.X > b.Width ? compositor.Rounded(new(b.Width, b.Height), 0) : null;
        }
        return layout;

        int Width(BarButton b) => (int)drawn[b.Key].Visual.Size.X;
    }

    static void Put(Visual visual, float x)
    {
        visual.StopAnimation("Offset.X");
        visual.Offset = new(x, 0, 0);
    }

    /// <summary>Puts a dragged button at the pointer, above the others. The next Show puts it back in its place.</summary>
    public void Hold(string key, float x)
    {
        if (!drawn.TryGetValue(key, out var button)) return;
        Put(button.Visual, x);
        content.Children.Remove(button.Visual);
        content.Children.InsertAtTop(button.Visual);
    }

    int PillSide => Math.Max(sizes.Beside(10), Px(6)); // its ends are round
    int WaveBar => Math.Max(2, Px(2));
    int WaveStep => 2 * WaveBar;
    int WaveWidth => Wave.WidthOf(WaveBar, WaveStep);
    int PillTop => Px(4);
    int PillHeight => (int)root.Size.Y - 2 * PillTop;

    /// <summary>Gives a part of the island its place. Windows moves it there, from wherever it is just now.</summary>
    void Move(Pill pill, Box? to, bool animate)
    {
        if (to == pill.Place) return;
        bool isNew = pill.Place == null;
        pill.Place = to;
        pill.Frame.IsVisible = to != null;
        if (to is not { } b) return;
        if (isNew) // it opens from its middle
        {
            int small = animate ? Math.Min(PillHeight, b.Width) : b.Width;
            Set(new(b.X + (b.Width - small) / 2, 0, small, b.Height), false);
            if (!animate) return;
            Animate(pill.Frame, "Opacity", 0, 1);
        }
        Set(b, animate);

        void Set(Box box, bool smooth)
        {
            float start = Words.RightToLeft ? box.Right : box.X, end = Words.RightToLeft ? -box.Width : box.Width;
            string side = Words.RightToLeft ? "Left" : "Right";
            if (smooth)
            {
                Animate(pill.Frame, "Offset.X", null, start);
                Animate(pill.Edge, side, null, end);
                return;
            }
            pill.Frame.StopAnimation("Offset.X");
            pill.Edge.StopAnimation(side);
            pill.Frame.Offset = new(start, 0, 0);
            if (Words.RightToLeft) pill.Edge.Left = end; else pill.Edge.Right = end;
        }
    }

    /// <param name="from">Null for the value it has now, even in the middle of another animation.</param>
    void Animate(CompositionObject what, string property, float? from, float to)
    {
        var change = compositor.CreateScalarKeyFrameAnimation();
        if (from is { } first) change.InsertKeyFrame(0, first);
        change.InsertKeyFrame(1, to, compositor.Ease());
        change.Duration = TimeSpan.FromMilliseconds(260);
        what.StartAnimation(property, change);
    }

    void Remove(string key, bool fade)
    {
        ContainerVisual old = drawn[key].Visual;
        drawn.Remove(key);
        Leave(old, fade);
    }

    /// <summary>Takes something off the bar, at once or by fading.</summary>
    /// <param name="whole">The frame of a part of the island, with buttons in it.</param>
    void Leave(ContainerVisual old, bool fade, bool whole = false)
    {
        if (!fade) { Free(); return; }
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        Animate(old, "Opacity", null, 0);
        batch.Completed += (_, _) => { if (!disposed) Log.Guard(Free); };
        batch.End();

        void Free()
        {
            old.Parent?.Children.Remove(old);
            if (whole) // what is deeper than its buttons is shared: see Piece
                foreach (ContainerVisual button in old.Children.OfType<ContainerVisual>().Where(v => v is not SpriteVisual)) Visuals.Clear(button);
            Visuals.Clear(old);
            old.Dispose();
        }
    }

    /// <param name="most">It can't be wider than this. 0 for no limit.</param>
    ContainerVisual Draw(BarButton button, int most = 0)
    {
        var visual = compositor.CreateContainerVisual();
        int height = (int)root.Size.Y, side = button.Pill ? PillSide : sizes.Beside(6), x = side;
        Argb ink = button.Strong && button.Pill ? theme.OnAccent : theme.Label;
        SpriteVisual? picture = button.Image != null ? compositor.Picture(surfaces, button.Image) : button.Symbol != "" ? compositor.Text(surfaces, button.Symbol, Px(16), 2 * height, ink, Visuals.Symbols) : null;
        if (button.Faint && picture != null) picture.Opacity = 0.45f;
        if (button.Image != null) picture!.Size = new(Px(button.Text == "" && !button.Pill ? 16 : 18));
        if (button.Image != null && button.Pill) picture!.Clip = compositor.Rounded(picture.Size, Px(5));
        int front = button.Wave != null ? WaveWidth : (int)(picture?.Size.X ?? 0);
        if (button.Text == "")
        {
            int width = button.Pill ? front + 2 * side : Px(16) + 2 * sizes.Beside(5); // close together, and as wide as they are high when lit
            picture?.Centre(new(0, 0, width, height));
            visual.Size = new(width, height);
        }
        else
        {
            picture?.Centre(new(x, 0, front, height));
            if (front > 0) x += front + Px(8);
            if (button.Before != "")
            {
                SpriteVisual before = compositor.Text(surfaces, button.Before, Px(13), Px(button.Room), ink);
                before.Opacity = (float)Theme.Quiet;
                before.Centre(new(x, 0, (int)before.Size.X, height));
                visual.Children.InsertAtTop(before);
                x += (int)before.Size.X + Px(9);
            }
            int room = most > 0 ? Math.Clamp(most - x - side, 1, Px(button.Room)) : Px(button.Room);
            Visual text = button.Numbers ? Numbers(button.Text) : compositor.Text(surfaces, button.Text, Px(13), room, ink, strong: button.Strong && !button.Pill);
            if (button.Pill && button.Faint) text.Opacity = 0.7f;
            text.Centre(new(x, 0, (int)text.Size.X, height));
            visual.Children.InsertAtTop(text);
            int step = !button.Numbers && button.Text.Any(char.IsAsciiDigit) ? Px(6) : 1; // so that the neighbors don't move with every minute
            visual.Size = new(most > 0 ? most : (x + (int)text.Size.X + side + step - 1) / step * step, height);
        }
        if (picture != null) visual.Children.InsertAtTop(picture);
        if (Words.RightToLeft) foreach (Visual part in visual.Children) part.Offset = part.Offset with { X = visual.Size.X - part.Offset.X - part.Size.X };
        return visual;
    }

    /// <summary>A text put together from its digits and what is between them.</summary>
    ContainerVisual Numbers(string text)
    {
        const char room = '\u2007'; // a space as wide as a digit
        if (digitWidth == 0) digitWidth = "0123456789".Max(d => (int)Piece(d.ToString()).Size.X);
        var all = compositor.CreateContainerVisual();
        float x = 0, cell = -1, height = text.Max(c => Piece(IsSymbol(c) ? c.ToString() : "0").Size.Y);
        for (int i = 0; i < text.Length;)
        {
            if (text[i] == '\t') // a speed begins, or ends
            {
                i++;
                if (cell < 0) { cell = x; continue; }
                x = cell + SpeedWidth() + (i < text.Length ? Px(9) : 0);
                cell = -1;
                continue;
            }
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
            while (i < text.Length && !IsNumber(text[i]) && !IsSymbol(text[i]) && text[i] != '\t') i++;
            if (i > from) Put(text[from..i]);
        }
        all.Size = new(x, height);
        return all;

        static bool IsNumber(char c) => c == room || char.IsAsciiDigit(c);

        void Put(string text)
        {
            SpriteVisual known = Piece(text), piece = compositor.CreateSpriteVisual();
            (piece.Brush, piece.Size, piece.Offset) = (known.Brush, known.Size, new(x, MathF.Round((height - known.Size.Y) / 2), 0));
            if (IsSymbol(text[0])) piece.Opacity = (float)Theme.Quiet; // the number matters more
            all.Children.InsertAtTop(piece);
            x += piece.Size.X;
        }
    }

    /// <summary>Of the widest speed in the language of now.</summary>
    float SpeedWidth() => NetworkSpeed.Widest.Max(w => 3 * digitWidth + Piece(w[(w.LastIndexOf('9') + 1)..]).Size.X);

    static bool IsSymbol(char c) => c is >= '\uE000' and <= '\uF8FF'; // of the font with symbols

    SpriteVisual Piece(string text) => pieces.TryGetValue(text, out SpriteVisual? piece) ? piece : pieces[text] = IsSymbol(text[0]) ? compositor.Text(surfaces, text, Px(15), Px(40), theme.Label, Visuals.Symbols) : compositor.Text(surfaces, text, Px(13), Px(260), theme.Label);

    /// <summary>Marks the button under the pointer, the one that is open, and the one the keyboard is on.</summary>
    /// <param name="lit">With a plate. The open one is one of them.</param>
    /// <param name="open">Has the glint at the edge of the bar, where its panel or menu comes from.</param>
    public void Mark(IEnumerable<Box> lit, Box? open, Box? focus)
    {
        Visuals.Clear(marks);
        foreach (Box box in lit) marks.Children.InsertAtTop(compositor.Plate(Inside(box), Radius(box), theme.Label with { A = (byte)(box == open ? 0x2C : 0x1C) }));
        if (open is { } from)
        {
            int side = Math.Min(Px(6), from.Width / 4), thick = Math.Max(2, Px(2));
            SpriteVisual glint = compositor.Glint(theme, new(from.X + side, (int)root.Size.Y - thick, from.Width - 2 * side, thick));
            marks.Children.InsertAtTop(glint);
            if (!this.open && DockWindow.Animations) // it spreads from the middle
            {
                glint.CenterPoint = new(glint.Size / 2, 0);
                Animate(glint, "Scale.X", 0.2f, 1);
            }
        }
        this.open = open != null;
        if (focus is not { } f) return;
        Box at = Inside(f);
        ShapeVisual ring = compositor.Ring(new(at.Width, at.Height), Radius(f), MathF.Max(1, MathF.Round(1.5f * (float)scale)), compositor.Paint(theme.BarAccent));
        ring.Offset = new(at.X, at.Y, 0);
        marks.Children.InsertAtTop(ring);

        float Radius(Box box) => pills.Values.Any(p => p.Place == box) ? Inside(box).Height / 2f : Px(7);
    }

    /// <summary>The part of a button that is lit.</summary>
    Box Inside(Box box) => new(box.X, Px(3), box.Width, (int)root.Size.Y - 2 * Px(3));

    public void Dispose() { disposed = true; foreach (Pill pill in pills.Values) pill.Wave?.Stop(); target.Dispose(); surfaces.Dispose(); compositor.Dispose(); }
}
