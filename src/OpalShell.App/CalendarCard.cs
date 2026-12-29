using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>A month, with today marked. The arrows, the wheel, and Page Up and Page Down show another one, until the next day.</summary>
sealed class CalendarCard(CardGroup group, Card card) : CardWindow(group, card)
{
    int months; // from the current one
    (DateTime Today, int Months, DayOfWeek? First, DayOfWeek Regions, string Pattern, Type Calendar)? shown; // what is on it was made for these
    CalendarMonth? month;
    readonly Dictionary<int, (Box Box, SpriteVisual Plate)> arrows = []; // by how many months they go

    protected override string Name => Core.Card.NameOf(CardKind.Calendar);
    protected override string Said => months == 0 || month == null ? BarClock.LongDate(DateTime.Now, CultureInfo.CurrentCulture) : month.Title;
    public override IEnumerable<Choice> Choices =>
    [
        new(Words.Of("calendar.previous"), "", () => GoTo(months - 1)), new(Words.Of("calendar.next"), "", () => GoTo(months + 1)),
        .. months == 0 ? (Choice[])[] : [new(Words.Of("calendar.today"), "", () => GoTo(0))],
    ];

    protected override void Draw() => shown = null; // Tick follows

    public override void Tick(DateTime now)
    {
        CultureInfo region = CultureInfo.CurrentCulture;
        if (shown is { } was && was.Today != now.Date) months = 0; // a new day
        var wanted = (now.Date, months, Group.FirstDay, region.DateTimeFormat.FirstDayOfWeek, region.DateTimeFormat.YearMonthPattern, region.DateTimeFormat.Calendar.GetType());
        if (wanted == shown) return;
        shown = wanted;
        month = CalendarMonth.Create(now, months, region, Group.FirstDay);
        Visuals.Clear(Content);
        arrows.Clear();
        if (Card.Size == CardSize.Small) Fill(month, edge: 8, title: 13, top: 6, arrow: 20, names: (28, 14, 10), days: (43, 110, 11, 18), others: false);
        else Fill(month, edge: 14, title: 17, top: 10, arrow: 34, names: (48, 22, 12), days: (72, 248, 14, 34), others: true);
    }

    /// <param name="title">The height of its letters. The next two are the place and the height of its line.</param>
    /// <param name="names">Of the days of the week: from where, how high, and the letters.</param>
    /// <param name="days">The same, for all weeks together, and the circle around today.</param>
    /// <param name="others">Also show the days before and after the month.</param>
    void Fill(CalendarMonth month, int edge, double title, int top, int arrow, (int Y, int Height, double Letters) names, (int Y, int Height, double Letters, int Circle) days, bool others)
    {
        int width = (int)Size.X, inside = width - 2 * Px(edge), room = inside - 2 * Px(arrow) - Px(8);
        string text = TextImage.Width(month.Title, Px(title)) * 1.08 <= room ? month.Title : month.Short; // Width is that of the lighter letters
        SpriteVisual heading = Compositor.Text(Surfaces, text, Px(title), room, Theme.AccentText, strong: true);
        Box line = Turn(new(Px(edge) + Px(4), Px(top), (int)heading.Size.X, Px(arrow)));
        Put(heading, line);
        Arrow(-1, Words.RightToLeft ? "\uE76C" : "\uE76B", 2);
        Arrow(1, Words.RightToLeft ? "\uE76B" : "\uE76C", 1);

        for (int i = 0; i < 7; i++) Put(Compositor.Text(Surfaces, month.Weekdays[i], Px(names.Letters), inside / 7, Theme.Label), Cell(i, Px(names.Y), Px(names.Height)), Theme.Quiet);
        int weeks = others ? 6 : month.Weeks, high = Px(days.Height) / weeks;
        for (int i = 0; i < weeks * 7; i++)
        {
            CalendarDay day = month.Days[i];
            if (!day.InMonth && !others) continue;
            Box box = Cell(i % 7, Px(days.Y) + i / 7 * high, high);
            if (day.Today)
            {
                int size = Math.Min(Px(days.Circle), high);
                Content.Children.InsertAtTop(Compositor.Plate(new(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size), size / 2f, Theme.ActiveIndicator));
            }
            Put(Compositor.Text(Surfaces, day.Text, Px(days.Letters), inside / 7, day.Today ? Theme.OnAccent : Theme.Label, strong: day.Today), box, day.InMonth ? 1 : 0.5);
        }

        Box Cell(int column, int y, int height)
        {
            int from = inside * column / 7;
            return Turn(new(Px(edge) + from, y, inside * (column + 1) / 7 - from, height));
        }

        void Arrow(int by, string symbol, int fromEnd)
        {
            Box box = Turn(new(width - Px(edge) - fromEnd * Px(arrow), Px(top), Px(arrow), Px(arrow)));
            SpriteVisual plate = Compositor.Plate(box, 6 * (float)Scale, Theme.Label with { A = 0x24 });
            plate.IsVisible = false;
            Content.Children.InsertAtTop(plate);
            Put(Compositor.Text(Surfaces, symbol, Px(arrow > 20 ? 12 : 9), box.Width, Theme.Label, Visuals.Symbols), box);
            arrows[by] = (box, plate);
        }

        void Put(SpriteVisual visual, Box box, double opacity = 1)
        {
            visual.Centre(box);
            visual.Opacity = (float)opacity;
            Content.Children.InsertAtTop(visual);
        }

        Box Turn(Box box) => Words.RightToLeft ? box.Mirror(width) : box;
    }

    void GoTo(int to)
    {
        months = Math.Clamp(to, -CalendarMonth.Furthest, CalendarMonth.Furthest);
        Tick(DateTime.Now);
        if (month != null) Say(month.Title);
    }

    protected override void Clicked(int x, int y)
    {
        foreach (var (by, (box, _)) in arrows)
            if (box.Contains(x, y))
            {
                GoTo(months + by);
                Pointed((x, y)); // the arrows are new ones
                return;
            }
    }

    protected override void Pointed((int X, int Y)? at)
    {
        foreach (var (box, plate) in arrows.Values) plate.IsVisible = at is { } p && box.Contains(p.X, p.Y);
    }

    protected override void Turned(int notches) => GoTo(months - notches);

    public override bool KeyPressed(int key)
    {
        if (key is not (0x21 or 0x22)) return false; // Page Up, Page Down
        GoTo(months + (key == 0x21 ? -1 : 1));
        return true;
    }
}
