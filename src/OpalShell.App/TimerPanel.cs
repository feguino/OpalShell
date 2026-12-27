using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>Sets the timer, shows how much is left, and says when it is over. Opens below the status island.</summary>
sealed class TimerPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, BarTimer timer) : ControlPanel(theme, scale, High, below, screen, cameFrom)
{
    const int High = 210, Digits = 40;
    static readonly int[] choices = [1, 5, 10, 15, 30, 60];
    enum Stage { Setting, Running, Paused, Over }

    int minutes = timer.Minutes;
    string typed = "";
    Stage shown;
    ContainerVisual? number;
    SpriteVisual? bar;
    string numberShown = "";
    int digitWidth;

    public override string Title => Words.Of("panel.timer");
    protected override int Columns => int.MaxValue;

    Stage Now => timer.Current is not { } t ? Stage.Setting : timer.IsOver ? Stage.Over : t.Paused ? Stage.Paused : Stage.Running;

    protected override void Fill()
    {
        shown = Now;
        bar = null;
        numberShown = "";
        Heading(shown == Stage.Over ? Words.Of("bar.timer.over") : Title);
        number = AddPlace();
        Box row = new(Px(Edge), Px(156), Px(Wide - 2 * Edge), Px(40));
        switch (shown)
        {
            case Stage.Setting:
                Step("less", "\uE738", Words.Of("panel.timer.less"), Edge + 6, -1);
                Step("more", "\uE710", Words.Of("panel.timer.more"), Wide - Edge - 6 - 40, 1);
                int wide = (Wide - 2 * Edge - 5 * 6) / choices.Length;
                for (int i = 0; i < choices.Length; i++)
                {
                    int choice = choices[i];
                    Press("minutes" + choice, choice.ToString(), Turn(new(Px(Edge + i * (wide + 6)), Px(112), Px(wide), Px(32))), () => Choose(choice), choice == minutes, Words.Of("panel.timer.minutes", choice));
                }
                Press("start", Words.Of("panel.timer.start"), row, Start, true);
                break;
            case Stage.Over:
                Press("done", Words.Of("panel.timer.done"), Part(0, 2), () => { timer.Cancel(); Close(true); }, true);
                Press("again", Words.Of("panel.timer.again"), Part(1, 2), () => timer.Start(timer.Minutes));
                break;
            default:
                Box line = new(Px(Edge + 6), Px(114), Px(Wide - 2 * Edge - 12), Px(6));
                Add(Compositor.Plate(line, line.Height / 2f, Theme.Label with { A = 0x38 }));
                Add(bar = Compositor.Plate(line, line.Height / 2f, Theme.ActiveIndicator with { A = 255 }));
                Box note = new(Px(Edge), Px(124), Px(Wide - 2 * Edge), Px(26));
                string end = BarClock.Time(DateTime.Now + timer.Current!.Left(BarTimer.Now), CultureInfo.CurrentCulture);
                AddText(shown == Stage.Paused ? Words.Of("panel.timer.paused") : Words.Of("panel.timer.ends", end), 12, note, colour: Theme.Label with { A = 0xB8 });
                Press("toggle", Words.Of(shown == Stage.Paused ? "panel.timer.resume" : "panel.media.pause"), Part(0, 3), timer.Toggle, true);
                Press("add", Words.Of("panel.timer.add"), Part(1, 3), () => { timer.AddMinute(); Refill(); }, name: Words.Of("panel.timer.more"));
                Press("cancel", Words.Of("panel.timer.cancel"), Part(2, 3), timer.Cancel);
                break;
        }
        ShowNumber();

        Box Part(int i, int of)
        {
            int gap = Px(8), width = (row.Width - (of - 1) * gap) / of;
            return Turn(row with { X = row.X + i * (width + gap), Width = width });
        }

        void Step(string key, string symbol, string name, int x, int by)
        {
            Box box = Turn(new(Px(x), Px(54), Px(40), Px(40)));
            AddText(symbol, 16, box, face: Visuals.Symbols);
            AddButton(new(key, name, box, _ => Choose(minutes + by)));
        }
    }

    /// <summary>The time in large digits, each with the same room, so that they stand still.</summary>
    void ShowNumber()
    {
        long now = BarTimer.Now;
        string text = timer.Current?.Text(now) ?? MediaState.Clock(TimeSpan.FromMinutes(minutes));
        if (bar != null && timer.Current is { } t)
        {
            int all = Px(Wide - 2 * Edge - 12), length = (int)Math.Round(all * t.Part(now));
            bar.Size = bar.Size with { X = length };
            bar.Offset = bar.Offset with { X = Px(Edge + 6) + (Words.RightToLeft ? all - length : 0) };
            bar.Clip = Compositor.Rounded(bar.Size, bar.Size.Y / 2);
        }
        if (number == null || text == numberShown) return;
        numberShown = text;
        Visuals.Clear(number);
        if (digitWidth == 0) digitWidth = "0123456789".Max(d => TextImage.Width(d.ToString(), Px(Digits)));
        int colon = TextImage.Width(":", Px(Digits)) + Px(4), x = (Px(Wide) - text.Sum(c => c == ':' ? colon : digitWidth)) / 2;
        foreach (char c in text)
        {
            int width = c == ':' ? colon : digitWidth;
            SpriteVisual visual = Compositor.Text(Surfaces, c.ToString(), Px(Digits), Px(100), Theme.Label);
            visual.Centre(new(x, Px(46), width, Px(56)));
            number.Children.InsertAtTop(visual);
            x += width;
        }
    }

    void Choose(int to)
    {
        minutes = Math.Clamp(to, 1, Countdown.MostMinutes);
        typed = "";
        ShowChoice();
    }

    void ShowChoice()
    {
        Refill();
        Say(Words.Of("panel.timer.minutes", minutes));
    }

    void Start() => timer.Start(minutes);

    /// <summary>A second has passed, or something was pressed.</summary>
    public void Update()
    {
        if (shown != Now) { if (Now == Stage.Setting) (minutes, typed) = (timer.Minutes, ""); Refill(); }
        else ShowNumber();
    }

    protected override bool KeyPressed(int key)
    {
        if (shown != Stage.Setting) return false;
        int digit = key switch { >= 0x30 and <= 0x39 => key - 0x30, >= 0x60 and <= 0x69 => key - 0x60, _ => -1 }; // also those of the number pad
        if (digit >= 0)
        {
            typed = Countdown.Type(typed, digit);
            if (typed != "") { minutes = int.Parse(typed); ShowChoice(); }
            return true;
        }
        if (key == 0x08 && typed != "") // Backspace
        {
            typed = typed[..^1];
            minutes = typed == "" ? timer.Minutes : int.Parse(typed);
            ShowChoice();
            return true;
        }
        if (key != 0x0D || HasKeys && typed == "") return false;
        Start(); // Enter, after typing or with no button chosen
        return true;
    }

    protected override void Turned(int notches) { if (shown == Stage.Setting && notches != 0) Choose(minutes + notches); }
}
