using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>What the panels for sound, brightness, Bluetooth, the network and the PC have in common: a title, rows, and a link at the bottom.</summary>
abstract class ControlPanel(Theme theme, double scale, int height, Box below, Box screen, nint cameFrom) : PanelWindow(theme, scale, (Wide, height), below, screen, cameFrom)
{
    protected const int Wide = 304, Edge = 12, Top = 48, SliderRow = 44, LineRow = 34, Foot = 53; // the height of the title, a slider, a line and the link
    const int MostLines = 380; // what is longer scrolls
    protected const string More = ".more";
    int line; // where the next one goes
    protected override int Columns => 1;

    /// <summary>The title of the panel, or of the page that is open, with a way back.</summary>
    /// <param name="beside">Room at its end for something else, such as a switch.</param>
    protected void Heading(string text, int beside = 60)
    {
        int left = Edge + 6;
        if (Page != null)
        {
            Box back = Turn(new(Px(Edge), Px(8), Px(36), Px(36)));
            AddText(Words.RightToLeft ? "\uE72A" : "\uE72B", 14, back, face: Visuals.Symbols);
            AddButton(new("back", Words.Of("panel.back"), back, _ => GoBack()));
            left = Edge + 42;
        }
        AddText(text, 15, Turn(new(Px(left), Px(8), Px(Wide - Edge - beside - left), Px(36))), centred: false);
    }

    /// <summary>A switch beside the title.</summary>
    protected void HeadingSwitch(string key, string name, bool on, Action<bool> turn) => Switch(key, name, Turn(new(Px(Wide - Edge - 54), Px(8), Px(54), Px(36))), on, turn);

    /// <summary>OpalShell's own switch, in the middle of its box.</summary>
    /// <param name="turn">Told what it should be. The switch itself changes when the panel is drawn again.</param>
    protected void Switch(string key, string name, Box box, bool on, Action<bool> turn)
    {
        int high = Px(20), wide = Px(38), knob = Px(12), gap = (high - knob) / 2;
        Box track = new(box.X + (box.Width - wide) / 2, box.Y + (box.Height - high) / 2, wide, high);
        Add(Compositor.Plate(track, high / 2f, on ? Theme.ActiveIndicator with { A = 255 } : Theme.Label with { A = 0x38 }));
        int x = on != Words.RightToLeft ? track.Right - gap - knob : track.X + gap;
        Add(Compositor.Plate(new(x, track.Y + gap, knob, knob), knob / 2f, on ? Theme.OnAccent : Theme.Label with { A = 255 }));
        AddButton(new(key, name, box, _ => turn(!on)) { On = on });
    }

    // ---------- lines, one below the other ----------

    /// <summary>
    /// The lines of the panel, and the link below them. The panel becomes as high as they need, up to a limit; then they scroll.
    /// </summary>
    /// <param name="add">Adds them with AddSection, AddLine, AddSliderLine and AddNote.</param>
    protected void Lines(Action add, string key, string text, Action go)
    {
        line = Top;
        StartList();
        add();
        int end = line + 6, bottom = Math.Max(Top + LineRow, Math.Min(end, Math.Min(Top + MostLines, Room - Foot)));
        SetHeight(Px(bottom + Foot));
        EndList(new(0, Px(Top), Px(Wide), Px(bottom) - Px(Top)), Px(end) - Px(Top));
        Link(bottom + Foot, key, text, go);
    }

    /// <summary>A heading for the lines that follow.</summary>
    protected void AddSection(string text)
    {
        if (line > Top) line += 8;
        AddText(text, 12, Turn(new(Px(Edge + 6), Px(line), Px(Wide - 2 * Edge - 12), Px(26))), centred: false).Opacity = 0.75f;
        SetSection(text);
        line += 26;
    }

    /// <param name="detail">Written at the end of the line.</param>
    /// <param name="marked">It is the one in use, which its color shows.</param>
    /// <param name="more">A button with an arrow at the end, that opens a page. Its key is that of the line, and More.</param>
    /// <param name="below">A second, smaller row of text.</param>
    protected void AddLine(string key, string text, string symbol, Action press, string detail = "", bool marked = false, (string Name, Action Open)? more = null, string below = "")
    {
        int high = below == "" ? LineRow : LineRow + 16;
        int left = Edge + 6, end = Wide - Edge - (more == null ? 0 : LineRow + 2), right = end - 6;
        Box box = Turn(new(Px(Edge), Px(line), Px(end) - Px(Edge), Px(high)));
        AddText(symbol, 14, Turn(new(Px(left), Px(line), Px(22), Px(high))), face: Visuals.Symbols, colour: marked ? Theme.ActiveIndicator : null);
        left += 30;
        if (detail != "")
        {
            SpriteVisual note = Compositor.Text(Surfaces, detail, Px(12), Px(110), Theme.Label);
            int wide = (int)Math.Ceiling(note.Size.X / Scale);
            note.Centre(Turn(new(Px(right) - (int)note.Size.X, Px(line), (int)note.Size.X, Px(high))));
            Add(note);
            right -= wide + 8;
        }
        AddText(text, 13, Turn(new(Px(left), Px(line + (below == "" ? 0 : 5)), Px(right - left), Px(below == "" ? high : 22))), centred: false);
        if (below != "") AddText(below, 12, Turn(new(Px(left), Px(line + 25), Px(right - left), Px(20))), centred: false).Opacity = 0.75f;
        AddButton(new(key, below == "" ? text : $"{text}, {below}", box, _ => press()) { Detail = detail == "" ? null : () => detail, Cut = TextImage.Width(text, Px(13)) > Px(right - left) || below != "" && TextImage.Width(below, Px(12)) > Px(right - left) });
        if (more is { } page)
        {
            Box arrow = Turn(new(Px(Wide - Edge - LineRow), Px(line), Px(LineRow), Px(high)));
            AddText(Words.RightToLeft ? "\uE76B" : "\uE76C", 10, arrow, face: Visuals.Symbols);
            AddButton(new(key + More, page.Name, arrow, _ => page.Open()));
        }
        line += high;
    }

    /// <summary>A sentence instead of lines, such as why there are none. It can take several rows.</summary>
    protected void AddNote(string text)
    {
        SpriteVisual words = Compositor.Picture(Surfaces, TextImage.Draw(text, Px(13), Px(Wide - 2 * Edge - 12), Theme.Label.R, Theme.Label.G, Theme.Label.B, lines: 5, centred: false));
        int high = Math.Max(LineRow, (int)Math.Ceiling(words.Size.Y / Scale) + 12);
        words.Centre(Turn(new(Px(Edge + 6), Px(line), (int)words.Size.X, Px(high))));
        Add(words);
        SetNote(text);
        line += high;
    }

    /// <summary>A code in large digits, with what to do with it above.</summary>
    protected void AddCode(string text, string code)
    {
        AddNote(text);
        AddText(code, 30, new(Px(Edge), Px(line), Px(Wide - 2 * Edge), Px(52)));
        SetNote(code);
        line += 52;
    }

    /// <summary>One or two buttons beside each other.</summary>
    protected void AddChoice(params (string Key, string Text, Action Press, bool Main)[] all)
    {
        int room = Wide - 2 * Edge, wide = (room - 8 * (all.Length - 1)) / all.Length;
        for (int i = 0; i < all.Length; i++)
            Press(all[i].Key, all[i].Text, Turn(new(Px(Edge + i * (wide + 8)), Px(line + 6), Px(wide), Px(36))), all[i].Press, all[i].Main);
        line += 48;
    }

    /// <summary>A heading with a switch for everything below it.</summary>
    protected void AddSwitchSection(string key, string text, bool on, Action<bool> turn)
    {
        AddSection(text);
        Switch(key, text, Turn(new(Px(Wide - Edge - 54), Px(line - 28), Px(54), Px(30))), on, turn);
        line += 4;
    }

    /// <summary>A place to type a password, with a button that shows it.</summary>
    /// <param name="name">Also written in it while it is empty.</param>
    /// <param name="done">For the Enter key.</param>
    protected void AddField(string key, string name, PanelField field, Action done, string show)
    {
        Box box = Turn(new(Px(Edge), Px(line + 6), Px(Wide - 2 * Edge), Px(36))), eye = Turn(new(Px(Wide - Edge - 36), Px(line + 6), Px(36), Px(36)));
        Box text = Turn(new(Px(Edge + 10), Px(line + 6), Px(Wide - 2 * Edge - 50), Px(36)));
        Add(Compositor.Plate(box, Px(8), Theme.Label with { A = 0x1C }));
        ContainerVisual place = AddPlace();
        AddText(field.Open ? "\uED1A" : "\uE7B3", 14, eye, face: Visuals.Symbols);
        AddButton(new(key, name, Turn(new(Px(Edge), Px(line + 6), Px(Wide - 2 * Edge - 38), Px(36))), _ => UseKeys(key)) { Field = field });
        AddButton(new(key + ".show", show, eye, _ => { field.Open = !field.Open; Refill(); }) { On = field.Open });
        (field.Done, field.Changed) = (done, Draw);
        Draw();
        line += 48;

        void Draw()
        {
            Visuals.Clear(place);
            string seen = field.Text == "" ? name : field.Open ? field.Text : new('\u2022', field.Text.Length);
            while (seen.Length > 1 && TextImage.Width(seen, Px(13)) > text.Width) seen = seen[1..]; // the end is what is being typed
            SpriteVisual visual = Compositor.Text(Surfaces, seen, Px(13), text.Width, Theme.Label);
            visual.Centre(text with { X = Words.RightToLeft ? text.Right - (int)visual.Size.X : text.X, Width = (int)visual.Size.X });
            visual.Opacity = field.Text == "" ? 0.6f : 1;
            place.Children.InsertAtTop(visual);
        }
    }

    /// <summary>A slider in a line, as in AddSliderRow.</summary>
    /// <param name="caption">Written above it.</param>
    protected void AddSliderLine(string key, string name, string symbol, string symbolName, Action? press, int value, Action<int> set, string? caption = null, IconImage? picture = null)
    {
        if (caption != null)
        {
            AddText(caption, 12, Turn(new(Px(Edge + 6), Px(line), Px(Wide - 2 * Edge - 12), Px(22))), centred: false);
            line += 22;
        }
        AddSliderRow(line, key, name, symbol, symbolName, press, value, set, picture);
        line += SliderRow;
    }

    /// <summary>A button with a symbol, a slider, and its value.</summary>
    /// <param name="press">For the symbol, or null if it is only a picture.</param>
    /// <param name="picture">Instead of the symbol.</param>
    protected void AddSliderRow(int y, string key, string name, string symbol, string symbolName, Action? press, int value, Action<int> set, IconImage? picture = null)
    {
        Box at = Turn(new(Px(Edge), Px(y + 4), Px(36), Px(36)));
        if (picture == null) AddText(symbol, 16, at, face: Visuals.Symbols);
        else
        {
            SpriteVisual icon = Compositor.Picture(Surfaces, picture);
            icon.Centre(at);
            Add(icon);
        }
        if (press != null) AddButton(new(key + ".button", symbolName, at, _ => press()));
        Box number = Turn(new(Px(Wide - Edge - 46), Px(y + 4), Px(46), Px(36)));
        AddSlider(key, name, Turn(new(Px(Edge + 42), Px(y + 4), Px(Wide - 2 * Edge - 42 - 50), Px(36))), value, set, number);
    }

    /// <summary>A button with its text on a plate.</summary>
    protected void Press(string key, string text, Box box, Action press, bool main = false, string? name = null)
    {
        Add(Compositor.Plate(box, Px(8), main ? Theme.ActiveIndicator with { A = 255 } : Theme.Label with { A = 0x1C }));
        AddText(text, 13, box, colour: main ? Theme.OnAccent : Theme.Label);
        AddButton(new(key, name ?? text, box, _ => press()));
    }

    /// <summary>A line, and below it something to go to.</summary>
    protected void Link(int height, string key, string text, Action go)
    {
        Add(Compositor.Plate(new(Px(Edge), Px(height - Foot + 4), Px(Wide - 2 * Edge), Math.Max(1, Px(1))), 0, Theme.Label with { A = 0x24 }));
        Box box = new(Px(Edge), Px(height - 44), Px(Wide - 2 * Edge), Px(36));
        AddText(text, 13, Turn(box with { X = box.X + Px(6), Width = box.Width - Px(12) }), centred: false);
        AddButton(new(key, text, box, _ => { Close(false); go(); }));
    }
}

/// <param name="screens">Those with a brightness that can be changed. Never none.</param>
sealed class BrightnessPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, IReadOnlyList<(string Id, string Name, int Level)> screens, Action<string, int> set, Action settings)
    : ControlPanel(theme, scale, High(screens.Count), below, screen, cameFrom)
{
    const int Named = 22;
    static int High(int count) => Top + count * (SliderRow + (count > 1 ? Named : 0)) + Foot;
    public override string Title => Words.Of("settings.bar.brightness");

    protected override void Fill()
    {
        Heading(Title);
        int y = Top;
        foreach (var (id, name, level) in screens)
        {
            if (screens.Count > 1)
            {
                AddText(name, 12, Turn(new(Px(Edge + 6), Px(y), Px(Wide - 2 * Edge - 12), Px(Named))), centred: false);
                y += Named;
            }
            AddSliderRow(y, id, screens.Count > 1 ? $"{Title}, {name}" : Title, "\uE706", "", null, level, v => set(id, v));
            y += SliderRow;
        }
        Link(High(screens.Count), "settings", Words.Of("bar.menu.display"), settings);
    }

    public void Update(IReadOnlyList<(string Id, string Name, int Level)> now)
    {
        bool same = now.Select(s => s.Id).SequenceEqual(screens.Select(s => s.Id));
        screens = now;
        if (!same) Resize(Wide, High(now.Count)); // which also draws it
        else foreach (var (id, _, level) in now) ShowSlider(id, level);
    }
}

/// <summary>The keyboards the user can type with. A click changes to one.</summary>
/// <param name="use">Told which. It returns false if Windows doesn't allow it.</param>
sealed class KeyboardPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, IReadOnlyList<KeyboardLayout> all, nint inUse, Func<KeyboardLayout, bool> use, Action settings)
    : ControlPanel(theme, scale, Top + LineRow + 6 + Foot, below, screen, cameFrom)
{
    bool refused;
    public override string Title => Words.Of("panel.keyboard");

    protected override void Fill()
    {
        Heading(Title);
        Lines(() =>
        {
            foreach (KeyboardLayout keyboard in all)
            {
                bool now = keyboard.Handle == inUse;
                AddLine("keyboard:" + keyboard.Handle, keyboard.Title, "\uE765", () => Choose(keyboard), now ? Words.Of("panel.inUse") : "", now, below: keyboard.Below);
            }
            if (refused) AddNote(Words.Of("panel.keyboard.refused"));
        }, "settings", Words.Of("bar.menu.keyboard"), settings);
    }

    void Choose(KeyboardLayout keyboard)
    {
        if (use(keyboard))
        {
            Close(true); // back to typing
            use(keyboard); // again: Windows can put the old one back when the window comes to the front
            return;
        }
        refused = true;
        Refill();
    }

    public void Update(IReadOnlyList<KeyboardLayout> keyboards, nint used)
    {
        if (used == inUse && keyboards.SequenceEqual(all)) return;
        (all, inUse) = (keyboards, used);
        Refill();
    }
}

/// <summary>The processor, the memory, the drive with Windows on it and, if the menu bar shows it, the speed of the network.</summary>
/// <param name="connection">The name of the one in use, or null to leave out the network.</param>
sealed class SystemPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, SystemLoad now, Func<string>? connection, Action tasks, Action storage, Action network)
    : ControlPanel(theme, scale, High + (connection == null ? 0 : Row), below, screen, cameFrom)
{
    const int Row = 58, High = Top + 3 * Row + 10;
    readonly List<Action<SystemLoad>> rows = [];
    public override string Title => Words.Of("settings.bar.system");

    protected override void Fill()
    {
        rows.Clear();
        Heading(Title);
        AddRow(0, "processor", Words.Of("panel.processor"), l => (l.Processor, ""), tasks);
        AddRow(1, "memory", Words.Of("panel.memory"), l => (l.MemoryPart, Words.Of("panel.used", Size(l.MemoryUsed), Size(l.Memory))), tasks);
        AddRow(2, "drive", Words.Of("panel.drive"), l => (l.DrivePart, Words.Of("panel.used", Size(l.DriveUsed), Size(l.Drive))), storage);
        if (connection != null) AddSpeed(3, connection);
        foreach (var show in rows) show(now);
    }

    void AddSpeed(int i, Func<string> connection)
    {
        int y = Top + i * Row;
        string name = Words.Of("panel.speed");
        int named = AddName(name, y);
        var text = new TextSpot(this, Px(12.5), Turn(new(Px(Edge + 8) + named, Px(y + 6), Px(Wide - 2 * Edge - 16) - named, Px(26))));
        var below = new TextSpot(this, Px(12), Turn(new(Px(Edge + 8), Px(y + 30), Px(Wide - 2 * Edge - 16), Px(20))));
        rows.Add(load => { text.Set(Say(load)); below.Set(connection()); });
        AddButton(new("speed", name, new(Px(Edge), Px(y), Px(Wide - 2 * Edge), Px(Row - 4)), _ => { Close(false); network(); }) { Detail = () => Said(now) });

        static string Said(SystemLoad l) => l.Speed is { } s ? Words.Of("panel.speed.said", NetworkSpeed.Text(s.Down, CultureInfo.CurrentCulture), NetworkSpeed.Text(s.Up, CultureInfo.CurrentCulture)) : "";
        static string Say(SystemLoad l) => l.Speed is { } s ? $"↓ {NetworkSpeed.Text(s.Down, CultureInfo.CurrentCulture)}   ↑ {NetworkSpeed.Text(s.Up, CultureInfo.CurrentCulture)}" : "–";
    }

    /// <summary>At the start of a row. Returns how much room it takes there.</summary>
    int AddName(string name, int y)
    {
        int room = Math.Min(TextImage.Width(name, Px(13)) + Px(4), Px(150));
        AddText(name, 13, Turn(new(Px(Edge + 8), Px(y + 6), room, Px(26))), centred: false);
        return room;
    }

    static string Size(ulong bytes) => SystemLoad.Gigabytes(bytes) is var size && size >= 100 ? $"{size:0}" : $"{size:0.0}";

    void AddRow(int i, string key, string name, Func<SystemLoad, (int Part, string Text)> read, Action go)
    {
        int y = Top + i * Row;
        Box box = new(Px(Edge), Px(y), Px(Wide - 2 * Edge), Px(Row - 4)), line = Turn(new(Px(Edge + 8), Px(y + 38), Px(Wide - 2 * Edge - 16), Px(6)));
        int named = AddName(name, y);
        Add(Compositor.Plate(line, line.Height / 2f, Theme.Label with { A = 0x38 }));
        SpriteVisual bar = Compositor.Plate(line, line.Height / 2f, Theme.ActiveIndicator with { A = 255 });
        Add(bar);
        var text = new TextSpot(this, Px(12.5), Turn(new(Px(Edge + 8) + named, Px(y + 6), Px(Wide - 2 * Edge - 16) - named, Px(26))));
        rows.Add(Show);
        AddButton(new(key, name, box, _ => { Close(false); go(); }) { Detail = () => Say(read(now)) });

        void Show(SystemLoad load)
        {
            var (part, _) = read(load);
            text.Set(Say(read(load)));
            float length = line.Width * part / 100f;
            bar.Size = bar.Size with { X = length };
            bar.Offset = bar.Offset with { X = Words.RightToLeft ? line.Right - length : line.X };
            bar.Clip = Compositor.Rounded(bar.Size, line.Height / 2f);
        }

        static string Say((int Part, string Text) value) => value.Text == "" ? Words.Of("settings.unit.percent", value.Part) : $"{value.Text}   {Words.Of("settings.unit.percent", value.Part)}";
    }

    public void Update(SystemLoad load)
    {
        now = load;
        foreach (var show in rows) show(load);
    }
}
