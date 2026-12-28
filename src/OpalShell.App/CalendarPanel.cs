using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.App;

/// <summary>A month to look at, below the clock.</summary>
/// <param name="timer">Opens the timer, or null if the status island is off.</param>
/// <param name="firstDay">Of a week, or null for the region's own.</param>
sealed class CalendarPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, Action notifications, Action? timer, DayOfWeek? firstDay)
    : PanelWindow(theme, scale, (Side * 7 + 2 * Edge, 346), below, screen, cameFrom)
{
    const int Side = 40, Edge = 12;
    int months; // from the current one
    CalendarMonth month = CalendarMonth.Create(DateTime.Now, 0, CultureInfo.CurrentCulture, firstDay);

    public override string Title => Words.Of("calendar.title", month.Title);

    protected override void Fill()
    {
        AddText(month.Title, 15, Turn(new(Px(Edge + 10), Px(10), Px(150), Px(36))), centred: false);
        Arrow("back", Words.Of("calendar.previous"), Words.RightToLeft ? "\uE76C" : "\uE76B", Side * 7 + Edge - 76, -1);
        Arrow("on", Words.Of("calendar.next"), Words.RightToLeft ? "\uE76B" : "\uE76C", Side * 7 + Edge - 38, 1);
        if (timer != null)
        {
            Box box = Turn(new(Px(Side * 7 + Edge - 114), Px(10), Px(36), Px(36)));
            AddText(MenuBar.TimerSymbol, 15, box, face: Visuals.Symbols);
            AddButton(new("timer", Words.Of("panel.timer"), box, _ => { Close(false); timer(); }));
        }
        for (int i = 0; i < 7; i++) AddText(month.Weekdays[i], 12, Turn(new(Px(Edge + i * Side), Px(50), Px(Side), Px(24))));
        for (int i = 0; i < month.Days.Count; i++)
        {
            CalendarDay day = month.Days[i];
            Box box = Turn(new(Px(Edge + i % 7 * Side), Px(76 + i / 7 * 35), Px(Side), Px(35)));
            if (day.Today)
            {
                int size = Px(33);
                Add(Compositor.Plate(new(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size), size / 2f, Theme.ActiveIndicator));
            }
            var text = AddText(day.Text, 13.5, box, colour: day.Today ? Theme.OnAccent : Theme.Label);
            if (!day.InMonth) text.Opacity = 0.65f;
        }
        Add(Compositor.Plate(new(Px(Edge), Px(292), Px(Side * 7), Math.Max(1, Px(1))), 0, Theme.Label with { A = 0x24 }));
        string today = Words.Of("calendar.today"), news = Words.Of("bar.notifications");
        int all = Px(Side * 7), first = Math.Clamp(TextImage.Width(today, Px(13)) + Px(32), Px(80), all / 2), last = Math.Clamp(TextImage.Width(news, Px(13)) + Px(32), Px(116), all - first);
        Wide("today", today, Px(Edge), first, () => GoTo(0));
        Wide("notifications", news, Px(Edge) + all - last, last, () => { Close(false); notifications(); });
    }

    void Arrow(string key, string name, string symbol, int x, int by)
    {
        Box box = Turn(new(Px(x), Px(10), Px(36), Px(36)));
        AddText(symbol, 13, box, face: Visuals.Symbols);
        AddButton(new(key, name, box, _ => GoTo(months + by)));
    }

    /// <param name="x">In physical pixels, like the width.</param>
    void Wide(string key, string name, int x, int width, Action click)
    {
        Box box = Turn(new(x, Px(300), width, Px(36)));
        AddText(name, 13, box);
        AddButton(new(key, name, box, _ => click()));
    }

    void GoTo(int to)
    {
        months = Math.Clamp(to, -CalendarMonth.Furthest, CalendarMonth.Furthest);
        month = CalendarMonth.Create(DateTime.Now, months, CultureInfo.CurrentCulture, firstDay);
        Refill();
        Say(month.Title);
    }

    /// <summary>The day may have changed.</summary>
    public void Update() => GoTo(months);

    protected override bool KeyPressed(int key)
    {
        if (key is not (0x21 or 0x22)) return false; // Page Up, Page Down
        GoTo(months + (key == 0x21 ? -1 : 1));
        return true;
    }

    protected override void Turned(int notches) { if (notches != 0) GoTo(months - notches); }
}
