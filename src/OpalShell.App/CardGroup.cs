using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// The widgets on the desktop, and what they share. It exists only while they are turned on and there are any. In the code a
/// widget is a card.
/// </summary>
sealed class CardGroup : IDisposable
{
    static readonly TimeSpan CoveredPace = TimeSpan.FromSeconds(10), LookSoon = TimeSpan.FromMilliseconds(150), LookPace = TimeSpan.FromSeconds(1);
    const int KeyStep = 12; // for the arrow keys, in device-independent pixels

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly DockGroup docks;
    readonly Preferences preferences;
    readonly DesktopLayer layer;
    readonly PanelTimer clock, look; // look: other windows change many times in a row
    readonly List<CardWindow> cards = []; // in the order of the settings
    CardWindow? moving; // with the arrow keys
    nint cameFrom;
    bool placing, inMenu, locked, disposed;
    long looked; // when, in milliseconds
    bool paceChanged;
    bool? seen; // some card that changes every second can be seen. Null if there is none

    public AppFont Font => preferences.Font;
    public DayOfWeek? FirstDay => preferences.FirstDay;
    public MediaStatus UseMedia(CardWindow card, int cover) => docks.UseMedia(card, cover);
    public void LeaveMedia(CardWindow card) => docks.LeaveMedia(card);

    AgendaStatus? agenda; // only while a card uses it
    readonly HashSet<CardWindow> agendas = [];

    /// <summary>The appointments, for all cards that show them. Call LeaveAgenda in the end.</summary>
    public AgendaStatus UseAgenda(CardWindow card)
    {
        agendas.Add(card);
        agenda ??= new AgendaStatus();
        agenda.Follow(preferences.AgendaFiles, preferences.AgendaLinks, DateTime.Now);
        return agenda;
    }

    public void LeaveAgenda(CardWindow card)
    {
        if (!agendas.Remove(card) || agendas.Count > 0) return;
        agenda?.Dispose();
        agenda = null;
    }

    public WeatherStatus UseWeather(CardWindow card) => docks.UseWeather(card);
    public void LeaveWeather(CardWindow card) => docks.LeaveWeather(card);
    public void OpenWeatherSource() => docks.Run("Open-Meteo", () => Platform.Launcher.Open(WeatherReport.Source));
    public bool Fahrenheit => preferences.ShowsFahrenheit;

    /// <summary>The page about widgets, where calendars and the place of the weather are chosen.</summary>
    public void OpenSettings() => docks.OpenSettings(SettingsProcess.WidgetsArgument);

    /// <summary>The one the keyboard is on.</summary>
    public CardWindow? Focused { get; private set; }

    public CardGroup(DockGroup docks, Preferences preferences)
    {
        (this.docks, this.preferences) = (docks, preferences);
        layer = new DesktopLayer(check => queue.TryEnqueue(() => Log.Guard(check)));
        clock = new PanelTimer(CoveredPace, repeats: false, () => { if (seen == false || seen == true && DateTime.Now.Second == 0) Look(); else Tick(); }); // not every change of other windows is an event
        look = new PanelTimer(LookSoon, repeats: false, () =>
        {
            bool? before = seen;
            See();
            if (paceChanged || seen != before) Tick(); // otherwise the clock goes on as it was
        });
        layer.Changed += () =>
        {
            if (seen == null || look.IsRunning) return;
            TimeSpan rest = LookPace - TimeSpan.FromMilliseconds(Environment.TickCount64 - looked);
            look.Interval = rest > LookSoon ? rest : LookSoon;
            look.Start();
        };
    }

    // ---------- which there are, and where ----------

    /// <summary>Follows the settings, the theme, the language and the screens.</summary>
    public void Follow()
    {
        if (disposed) return;
        placing = false;
        IReadOnlyList<Card> wanted = preferences.Cards;
        var spare = cards.ToList();
        var now = new CardWindow?[wanted.Count];
        for (int i = 0; i < now.Length; i++) now[i] = Take(c => c == wanted[i]); // first those that stay as they are
        for (int i = 0; i < now.Length; i++) now[i] ??= Take(c => c.Kind == wanted[i].Kind);
        foreach (CardWindow gone in spare)
        {
            if (Focused == gone) LeaveKeys(true);
            layer.Remove(gone.Handle);
            cards.Remove(gone);
            gone.Dispose();
        }
        cards.Clear();
        var added = new List<CardWindow>();
        for (int i = 0; i < now.Length; i++)
        {
            if (now[i] == null) added.Add(now[i] = CardWindow.Create(this, wanted[i]));
            cards.Add(now[i]!);
        }
        IReadOnlyList<Screen> screens = Screens.List();
        foreach (Screen screen in screens)
        {
            var space = new CardSpace(screen.Work, Screens.ScaleOf(screen));
            List<int> its = Enumerable.Range(0, wanted.Count).Where(i => wanted[i].Screen == screen.Id).ToList();
            IReadOnlyList<Box> places = space.Arrange(its.Select(i => wanted[i]).ToList());
            for (int i = 0; i < its.Count; i++)
            {
                CardWindow card = cards[its[i]];
                Log.Guard(() => card.Show(wanted[its[i]], docks.Theme, places[i], space.Scale));
            }
        }
        for (int i = 0; i < cards.Count; i++) if (screens.All(s => s.Id != wanted[i].Screen)) cards[i].Hide();
        foreach (CardWindow card in added) layer.Add(card.Handle);
        layer.Keep();
        Look();

        CardWindow? Take(Predicate<Card> fits)
        {
            int at = spare.FindIndex(c => fits(c.Card));
            if (at < 0) return null;
            CardWindow found = spare[at];
            spare.RemoveAt(at);
            return found;
        }
    }

    /// <summary>The screens may have changed. Every card hears of it.</summary>
    public void PlaceSoon()
    {
        if (placing) return;
        placing = true;
        queue.TryEnqueue(() =>
        {
            if (!placing) return;
            ReadRegion();
            Log.Guard(Follow);
        });
    }

    /// <summary>Puts a new one at the first free place of a screen.</summary>
    /// <returns>False if there is none.</returns>
    public static bool Add(Preferences preferences, CardKind kind, Screen screen)
    {
        if (new CardSpace(screen.Work, Screens.ScaleOf(screen)).Added(kind, screen.Id, preferences.Cards) is not { } card) return false;
        preferences.SetCards([.. preferences.Cards, card]);
        return true;
    }

    /// <param name="to">Null to remove it.</param>
    void Change(CardWindow card, Card? to)
    {
        int at = cards.IndexOf(card);
        if (at < 0 || at >= preferences.Cards.Count || preferences.Cards[at] != card.Card) return; // it has just been changed
        List<Card> all = [.. preferences.Cards];
        if (to == null) all.RemoveAt(at); else all[at] = to;
        preferences.SetCards(all);
        queue.TryEnqueue(docks.FollowCards); // not in the middle of the card's own message
    }

    // ---------- moving ----------

    List<Box> Others(CardWindow card, Box on) => cards.Where(c => c != card && c.Shown && on.Overlaps(c.Place)).Select(c => c.Place).ToList();

    /// <summary>The one that has the middle of a card, or is nearest to it.</summary>
    static Screen? ScreenOf(Box card)
    {
        int x = card.X + card.Width / 2, y = card.Y + card.Height / 2;
        return Screens.List().MinBy(s => Away(x, s.Area.X, s.Area.Right) + Away(y, s.Area.Y, s.Area.Bottom));

        static long Away(int at, int from, int to) => at < from ? from - at : at >= to ? at - to + 1 : 0;
    }

    /// <summary>The card follows the pointer.</summary>
    /// <param name="to">Where it would be without lines to jump to.</param>
    public void Drag(CardWindow card, Box to)
    {
        if (ScreenOf(to) is not { } screen) return;
        card.MoveTo(new CardSpace(screen.Work, Screens.ScaleOf(screen)).Snap(to, Others(card, screen.Area)));
    }

    /// <summary>The card stays where it is now, or beside the one it lies on.</summary>
    public void Drop(CardWindow card)
    {
        if (ScreenOf(card.Place) is not { } screen) { PlaceSoon(); return; }
        var space = new CardSpace(screen.Work, Screens.ScaleOf(screen));
        var (width, height) = space.SizeOf(card.Card.Size); // the scale may be another one here
        Box wanted = new(card.Place.X + (card.Place.Width - width) / 2, card.Place.Y + (card.Place.Height - height) / 2, width, height);
        if (space.Nearest(wanted, Others(card, screen.Area)) is { } place) Change(card, space.Anchor(card.Card with { Screen = screen.Id }, place));
        else PlaceSoon(); // full: back to where it was
    }

    void Resize(CardWindow card, CardSize size)
    {
        int at = cards.IndexOf(card);
        if (at < 0 || at >= preferences.Cards.Count || Screens.List().FirstOrDefault(s => s.Id == card.Card.Screen) is not { } screen) return;
        if (new CardSpace(screen.Work, Screens.ScaleOf(screen)).Resized(preferences.Cards, at, size) is { } to) Change(card, to);
        else Dialogs.Error(card.Handle, Words.Of("widget.full"));
    }

    // ---------- the menu ----------

    static readonly Choice Line = new("");

    public void ShowMenu(CardWindow card, bool keys)
    {
        if (Menus.IsOpen || moving != null) return;
        nint menu = CreatePopupMenu(), sizes = CreatePopupMenu(), kinds = CreatePopupMenu(); // the other two are destroyed with the first
        var all = new List<Action>();
        foreach (CardSize size in Card.SizesOf(card.Card.Kind)) Put(sizes, new(Card.NameOf(size), "", () => Resize(card, size), card.Card.Size == size));
        if (Card.SizesOf(card.Card.Kind).Count > 1) AppendMenuW(menu, 0x10, sizes, Words.Of("widget.size")); // submenu
        else DestroyMenu(sizes);
        foreach (Choice choice in card.Choices) Put(menu, choice);
        Put(menu, new(Words.Of("widget.move"), "", () => StartMoving(card)));
        Put(menu, Line);
        foreach (CardKind kind in Enum.GetValues<CardKind>()) Put(kinds, new(Card.NameOf(kind), "", () => docks.AddCard(kind, ScreenOf(card.Place))));
        AppendMenuW(menu, 0x10, kinds, Words.Of("widget.add"));
        Put(menu, new(Words.Of("widget.hide"), "", () => docks.ShowCards(false)));
        Put(menu, new(Words.Of("widget.remove"), "", () => Change(card, null)));

        GetCursorPos(out POINT at);
        if (keys) at = new POINT { X = Words.RightToLeft ? card.Place.Right : card.Place.X, Y = card.Place.Bottom };
        nint before = GetForegroundWindow();
        SetForegroundWindow(card.Handle); // or the menu would stay open when clicking elsewhere
        inMenu = true;
        int chosen = 0;
        try { chosen = Menus.Show(menu, 0, at.X, at.Y, card.Handle); }
        finally { inMenu = false; DestroyMenu(menu); }
        if (disposed) return;
        if (Focused == null && before != 0 && GetForegroundWindow() == card.Handle) SetForegroundWindow(before);
        if (Focused != null && cards.All(c => c.Handle != GetForegroundWindow())) LeaveKeys(false); // another window was chosen meanwhile
        if (chosen > 0) all[chosen - 1]();

        void Put(nint into, Choice choice)
        {
            if (choice.Text == "") { AppendMenuW(into, 0x800, 0, ""); return; } // separator
            all.Add(choice.Do!);
            AppendMenuW(into, (choice.Ticked ? 8u : 0) | (choice.Off ? 1u : 0), all.Count, choice.Text.Replace("&", "&&"));
        }
    }

    public void SetSeconds(CardWindow card, bool on) => Change(card, card.Card with { Seconds = on });

    // ---------- keyboard ----------

    /// <summary>In reading order, screen by screen.</summary>
    List<CardWindow> InOrder => [.. cards.Where(c => c.Shown).OrderBy(c => c.Card.Screen, StringComparer.Ordinal).ThenBy(c => c.Place.Y).ThenBy(c => Words.RightToLeft ? -c.Place.X : c.Place.X)];

    /// <summary>Brings the cards in front of all windows with the keyboard on the first one, or puts them back.</summary>
    /// <param name="screen">Where to start.</param>
    public void ToggleKeys(Screen screen)
    {
        if (Focused != null) { LeaveKeys(true); return; }
        List<CardWindow> all = InOrder;
        if ((all.Find(c => c.Card.Screen == screen.Id) ?? all.FirstOrDefault()) is { } first) UseKeys(first);
    }

    public void UseKeys(CardWindow card)
    {
        if (disposed || !card.Shown) return;
        if (Focused == null)
        {
            cameFrom = GetForegroundWindow();
            layer.Raise();
        }
        Focus(card);
    }

    void Focus(CardWindow? card)
    {
        CardWindow? was = Focused;
        Focused = card;
        was?.FocusChanged();
        if (card == null) return;
        SetForegroundWindow(card.Handle);
        card.FocusChanged();
    }

    /// <param name="back">To the window that had the keyboard before.</param>
    public void LeaveKeys(bool back)
    {
        if (Focused == null || inMenu) return;
        if (moving != null) { moving = null; PlaceSoon(); }
        Focus(null);
        layer.Lower();
        if (back && cameFrom != 0) SetForegroundWindow(cameFrom);
        cameFrom = 0;
    }

    void StartMoving(CardWindow card)
    {
        UseKeys(card);
        if (Focused != card) return;
        moving = card;
        card.Say(Words.Of("widget.moving"));
    }

    /// <returns>False if the key means nothing here.</returns>
    public bool KeyPressed(int key)
    {
        if (Focused is not { } card) return false;
        var (x, y) = key switch { 0x25 => (-1, 0), 0x27 => (1, 0), 0x26 => (0, -1), 0x28 => (0, 1), _ => (0, 0) };
        if (moving != null)
        {
            if (key == 0x0D) { moving = null; Drop(card); } // Enter
            else if (key == 0x1B) { moving = null; PlaceSoon(); } // Esc
            else if ((x, y) != (0, 0) && ScreenOf(card.Place) is { } on)
            {
                int step = (int)Math.Round(KeyStep * Screens.ScaleOf(on));
                Box all = on.Work, to = card.Place with { X = card.Place.X + x * step, Y = card.Place.Y + y * step };
                card.MoveTo(to with { X = Math.Clamp(to.X, all.X, Math.Max(all.X, all.Right - to.Width)), Y = Math.Clamp(to.Y, all.Y, Math.Max(all.Y, all.Bottom - to.Height)) });
            }
            return true;
        }
        if (key == 0x1B) { LeaveKeys(true); return true; }
        if (key is 0x0D or 0x20) { card.OpenSoon("card"); return true; } // Enter, Space
        List<CardWindow> cards = InOrder;
        int at = cards.IndexOf(card), step2 = key == 9 ? GetKeyState(0x10) < 0 ? -1 : 1 : 0; // Tab, or back with Shift
        if (step2 != 0) { Focus(cards[(at + step2 + cards.Count) % cards.Count]); return true; }
        if (key is 0x24 or 0x23) { Focus(key == 0x24 ? cards[0] : cards[^1]); return true; } // Home, End
        if ((x, y) == (0, 0)) return card.KeyPressed(key);
        if (cards.Where(c => c != card && Ahead(c) > 0).OrderBy(c => Ahead(c) + 2 * Aside(c)).FirstOrDefault() is { } next) Focus(next);
        return true;

        long Ahead(CardWindow c) => x * (Middle(c).X - Middle(card).X) + y * (Middle(c).Y - Middle(card).Y);
        long Aside(CardWindow c) => Math.Abs(y * (Middle(c).X - Middle(card).X) + x * (Middle(c).Y - Middle(card).Y));
        static (long X, long Y) Middle(CardWindow c) => (c.Place.X + c.Place.Width / 2, c.Place.Y + c.Place.Height / 2);
    }

    // ---------- time ----------

    public void TimeChanged() => queue.TryEnqueue(() =>
    {
        if (disposed) return;
        ReadRegion();
        Log.Guard(Look);
    });

    /// <summary>The time zone, or the way dates are written, may be another one. .NET keeps the old ones until it is told.</summary>
    static void ReadRegion()
    {
        CultureInfo.CurrentCulture.ClearCachedData();
        TimeZoneInfo.ClearCachedData();
    }

    /// <summary>A card has begun or stopped changing every second.</summary>
    public void PaceChanged()
    {
        if (disposed) return;
        paceChanged = true;
        look.Stop(); // it may be waiting for longer
        look.Interval = LookSoon;
        look.Start();
    }

    public void SetLocked(bool on)
    {
        locked = on;
        TimeChanged();
    }

    /// <summary>Finds out whether anybody can see something that changes every second, and shows the time.</summary>
    void Look()
    {
        See();
        Tick();
    }

    void See()
    {
        looked = Environment.TickCount64;
        List<CardWindow> quick = cards.Where(c => c.Shown && c.WantsSeconds).ToList();
        if (quick.Count == 0) seen = null;
        else if (locked) seen = false;
        else if (Focused != null) seen = true; // in front of everything
        else
        {
            List<Box> windows = AppWindows.Places([.. quick.Select(c => c.Place)]);
            seen = quick.Any(c => !windows.Any(w => w.Covers(c.Place)));
        }
    }

    void Tick()
    {
        if (disposed) return;
        paceChanged = false;
        clock.Stop();
        DateTime now = DateTime.Now;
        agenda?.Follow(preferences.AgendaFiles, preferences.AgendaLinks, now);
        foreach (CardWindow card in cards) if (card.Shown) card.Tick(now);
        int minute = BarClock.UntilNextMinute(now);
        clock.Interval = seen == true ? TimeSpan.FromMilliseconds(ClockFace.UntilNextSecond(now)) : TimeSpan.FromMilliseconds(minute);
        if (seen == false && !locked && CoveredPace < clock.Interval) clock.Interval = CoveredPace;
        clock.Start();
    }

    public void Dispose()
    {
        if (disposed) return;
        LeaveKeys(true);
        disposed = true;
        clock.Dispose();
        look.Dispose();
        layer.Dispose();
        foreach (CardWindow card in cards) card.Dispose();
        cards.Clear();
    }
}
