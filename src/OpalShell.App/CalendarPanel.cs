using System.Globalization;
using OpalShell.Core;

namespace OpalShell.App;

/// <summary>A month to look at, below the clock.</summary>
sealed class CalendarPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, Action notifications)
    : PanelWindow(theme, scale, (Side * 7 + 2 * Edge, 346), below, screen, cameFrom)
{
    const int Side = 40, Edge = 12;
    int months; // from the current one
    CalendarMonth month = CalendarMonth.Create(DateTime.Now, 0, CultureInfo.CurrentCulture);

    public override string Title => $"Calendar, {month.Title}";

    protected override void Fill()
    {
        AddText(month.Title, 15, new(Px(Edge + 10), Px(10), Px(180), Px(36)), centred: false);
        Arrow("back", "Previous month", "\uE76B", Side * 7 + Edge - 76, -1);
        Arrow("on", "Next month", "\uE76C", Side * 7 + Edge - 38, 1);
        for (int i = 0; i < 7; i++) AddText(month.Weekdays[i], 12, new(Px(Edge + i * Side), Px(50), Px(Side), Px(24)));
        for (int i = 0; i < month.Days.Count; i++)
        {
            CalendarDay day = month.Days[i];
            Box box = new(Px(Edge + i % 7 * Side), Px(76 + i / 7 * 35), Px(Side), Px(35));
            if (day.Today)
            {
                int size = Px(33);
                Add(Compositor.Plate(new(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size), size / 2f, Theme.ActiveIndicator));
            }
            var text = AddText(day.Text, 13.5, box, colour: day.Today ? Theme.LabelBackground with { A = 255 } : Theme.Label);
            if (!day.InMonth) text.Opacity = 0.65f;
        }
        Add(Compositor.Plate(new(Px(Edge), Px(292), Px(Side * 7), Math.Max(1, Px(1))), 0, Theme.Label with { A = 0x24 }));
        Wide("today", "Today", Edge, 80, () => GoTo(0));
        Wide("notifications", "Notifications", Side * 7 + Edge - 116, 116, () => { Close(false); notifications(); });
    }

    void Arrow(string key, string name, string symbol, int x, int by)
    {
        Box box = new(Px(x), Px(10), Px(36), Px(36));
        AddText(symbol, 13, box, face: Visuals.Symbols);
        AddButton(new(key, name, box, _ => GoTo(months + by)));
    }

    void Wide(string key, string name, int x, int width, Action click)
    {
        Box box = new(Px(x), Px(300), Px(width), Px(36));
        AddText(name, 13, box);
        AddButton(new(key, name, box, _ => click()));
    }

    void GoTo(int to)
    {
        months = Math.Clamp(to, -CalendarMonth.Furthest, CalendarMonth.Furthest);
        month = CalendarMonth.Create(DateTime.Now, months, CultureInfo.CurrentCulture);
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
