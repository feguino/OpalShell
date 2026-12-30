using System.Globalization;
using System.Text;

namespace OpalShell.Core;

public enum CardKind { Clock, Date, Calendar, Agenda, Player, Weather }
public enum CardSize { Small, Medium, Large }
public enum CardCorner { TopRight, TopLeft, BottomRight, BottomLeft }

/// <summary>A widget on the desktop. It is kept by its distance from the nearest corner, so that it stays there on a screen of another size.</summary>
/// <param name="Screen">The Id of its screen. While that isn't connected, the card waits for it.</param>
/// <param name="X">From the corner to the nearest side of the card, in device-independent pixels.</param>
/// <param name="Seconds">For a clock: it has a second hand.</param>
public sealed record Card(CardKind Kind, CardSize Size, string Screen, CardCorner Corner, double X, double Y, bool Seconds = false)
{
    public const int Most = 40; // on all screens

    /// <summary>The sizes there are of a kind, from small to large.</summary>
    public static IReadOnlyList<CardSize> SizesOf(CardKind kind) => kind switch { CardKind.Date => [CardSize.Small, CardSize.Medium], CardKind.Agenda => [CardSize.Medium, CardSize.Large], CardKind.Player => [CardSize.Medium], CardKind.Weather => [CardSize.Small, CardSize.Medium, CardSize.Large], _ => [CardSize.Small, CardSize.Large] };

    public static string NameOf(CardKind kind) => kind switch { CardKind.Date => Words.Of("widget.date"), CardKind.Calendar => Words.Of("widget.calendar"), CardKind.Agenda => Words.Of("widget.agenda"), CardKind.Player => Words.Of("widget.player"), CardKind.Weather => Words.Of("widget.weather"), _ => Words.Of("widget.clock") };
    public static string NameOf(CardSize size) => size switch { CardSize.Small => Words.Of("widget.size.small"), CardSize.Medium => Words.Of("widget.size.medium"), _ => Words.Of("widget.size.large") };

    /// <summary>What can be used of a settings file.</summary>
    public static IReadOnlyList<Card> From(IReadOnlyList<SavedCard?>? saved)
    {
        var all = new List<Card>();
        foreach (SavedCard? s in saved ?? [])
        {
            if (all.Count == Most) break;
            if (s == null || string.IsNullOrEmpty(s.Screen) || Read<CardKind>(s.Kind) is not { } kind) continue;
            CardSize size = Read<CardSize>(s.Size) is { } its && SizesOf(kind).Contains(its) ? its : SizesOf(kind)[0];
            all.Add(new(kind, size, s.Screen, Read<CardCorner>(s.Corner) ?? CardCorner.TopRight, Distance(s.X), Distance(s.Y), s.Seconds));
        }
        return all;

        static double Distance(double value) => Math.Clamp(value, 0, 20_000);
    }

    static T? Read<T>(string? name) where T : struct, Enum => Enum.GetValues<T>().Cast<T?>().FirstOrDefault(v => v.ToString()!.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<SavedCard> Write(IEnumerable<Card> cards) =>
        cards.Select(c => new SavedCard(Name(c.Kind), Name(c.Size), c.Screen, Name(c.Corner), Math.Round(c.X, 1), Math.Round(c.Y, 1), c.Seconds)).ToList();

    static string Name(Enum value) => char.ToLowerInvariant(value.ToString()[0]) + value.ToString()[1..];
}

/// <summary>A card as it is written in the settings file. The names are text, so an unknown one doesn't spoil the rest of the file.</summary>
public sealed record SavedCard(string? Kind, string? Size, string? Screen, string? Corner, double X, double Y, bool Seconds = false);

/// <summary>Where the cards of one screen are, in physical pixels.</summary>
/// <param name="Work">The part of the screen that they can use.</param>
public readonly record struct CardSpace(Box Work, double Scale)
{
    public const int Side = 160, Gap = 12, Edge = 24, Reach = 10; // of a small card; between two; from the edge of the screen; from here on a card jumps to a line

    int Px(double value) => (int)Math.Round(value * Scale);

    public (int Width, int Height) SizeOf(CardSize size)
    {
        int small = Px(Side), two = Px(2 * Side + Gap);
        return size switch { CardSize.Small => (small, small), CardSize.Medium => (two, small), _ => (two, two) };
    }

    /// <summary>Where a card belongs, whatever else is there.</summary>
    public Box PlaceOf(Card card)
    {
        var (width, height) = SizeOf(card.Size);
        int x = Px(card.X), y = Px(card.Y);
        return Inside(new(card.Corner is CardCorner.TopLeft or CardCorner.BottomLeft ? Work.X + x : Work.Right - x - width,
            card.Corner is CardCorner.TopLeft or CardCorner.TopRight ? Work.Y + y : Work.Bottom - y - height, width, height));
    }

    /// <summary>The same card at another place.</summary>
    public Card Anchor(Card card, Box at)
    {
        bool left = at.X - Work.X < Work.Right - at.Right, top = at.Y - Work.Y <= Work.Bottom - at.Bottom;
        return card with
        {
            Corner = (top, left) switch { (true, true) => CardCorner.TopLeft, (true, false) => CardCorner.TopRight, (false, true) => CardCorner.BottomLeft, _ => CardCorner.BottomRight },
            X = Math.Max(0, left ? at.X - Work.X : Work.Right - at.Right) / Scale, Y = Math.Max(0, top ? at.Y - Work.Y : Work.Bottom - at.Bottom) / Scale,
        };
    }

    /// <summary>Each card at its place, or beside it if the screen has become too small for all of them.</summary>
    public IReadOnlyList<Box> Arrange(IReadOnlyList<Card> cards)
    {
        var all = new List<Box>();
        foreach (Card card in cards)
        {
            Box place = PlaceOf(card);
            all.Add(Nearest(place, all) ?? place);
        }
        return all;
    }

    /// <summary>A new card at the first free place of a screen. Null if there is none.</summary>
    /// <param name="all">The cards of all screens.</param>
    public Card? Added(CardKind kind, string screen, IReadOnlyList<Card> all)
    {
        if (all.Count >= Card.Most) return null;
        CardSize size = Card.SizesOf(kind)[0];
        return Free(size, Arrange(all.Where(c => c.Screen == screen).ToList())) is { } place ? Anchor(new(kind, size, screen, default, 0, 0), place) : null;
    }

    /// <summary>One of the cards in another size. It keeps its corner, or goes beside the others if they are in the way. Null if there is no room.</summary>
    /// <param name="all">The cards of all screens.</param>
    public Card? Resized(IReadOnlyList<Card> all, int at, CardSize size)
    {
        Card card = all[at] with { Size = size };
        List<int> its = Enumerable.Range(0, all.Count).Where(i => all[i].Screen == card.Screen).ToList();
        List<Box> others = [.. Arrange(its.Select(i => all[i]).ToList())];
        others.RemoveAt(its.IndexOf(at));
        return Nearest(PlaceOf(card), others) is { } place ? Anchor(card, place) : null;
    }

    /// <summary>For a new card: the first free place from the top right, column by column. Null if there is none.</summary>
    public Box? Free(CardSize size, IReadOnlyList<Box> others)
    {
        var (width, height) = SizeOf(size);
        int step = Px(Side + Gap), edge = Px(Edge);
        for (int x = Work.Right - edge - width; x >= Work.X; x -= step)
            for (int y = Work.Y + edge; y + height <= Work.Bottom; y += step)
                if (IsFree(new(x, y, width, height), others)) return new(x, y, width, height);
        return Nearest(new(Work.Right - edge - width, Work.Y + edge, width, height), others);
    }

    /// <summary>A card that is being moved lines up with the edges of the screen and the other cards once it is close.</summary>
    public Box Snap(Box card, IReadOnlyList<Box> others)
    {
        card = Inside(card);
        int reach = Px(Reach);
        return card with { X = Closest(Columns(card, others), card.X), Y = Closest(Rows(card, others), card.Y) };

        int Closest(IEnumerable<int> lines, int at)
        {
            int line = lines.DefaultIfEmpty(at).MinBy(l => Math.Abs(l - at));
            return Math.Abs(line - at) <= reach ? line : at;
        }
    }

    /// <summary>This place, or the nearest one where the card lies on no other. Null if there is none.</summary>
    public Box? Nearest(Box card, IReadOnlyList<Box> others)
    {
        if (card.Width > Work.Width || card.Height > Work.Height) return null;
        card = Inside(card);
        if (IsFree(card, others)) return card;
        Box? best = null;
        long least = long.MaxValue;
        List<int> rows = [card.Y, .. Rows(card, others)];
        foreach (int x in Columns(card, others).Append(card.X))
            foreach (int y in rows)
            {
                long dx = x - card.X, dy = y - card.Y, far = dx * dx + dy * dy;
                Box at = card with { X = x, Y = y };
                if (far >= least || at != Inside(at) || !IsFree(at, others)) continue;
                (best, least) = (at, far);
            }
        return best;
    }

    IEnumerable<int> Columns(Box card, IReadOnlyList<Box> others)
    {
        int gap = Px(Gap), edge = Px(Edge);
        return others.SelectMany(o => new[] { o.X, o.Right - card.Width, o.Right + gap, o.X - gap - card.Width }).Append(Work.X + edge).Append(Work.Right - edge - card.Width);
    }

    IEnumerable<int> Rows(Box card, IReadOnlyList<Box> others)
    {
        int gap = Px(Gap), edge = Px(Edge);
        return others.SelectMany(o => new[] { o.Y, o.Bottom - card.Height, o.Bottom + gap, o.Y - gap - card.Height }).Append(Work.Y + edge).Append(Work.Bottom - edge - card.Height);
    }

    static bool IsFree(Box card, IReadOnlyList<Box> others)
    {
        foreach (Box other in others) if (other.Overlaps(card)) return false;
        return true;
    }

    Box Inside(Box card) => card with { X = Math.Max(Work.X, Math.Min(card.X, Work.Right - card.Width)), Y = Math.Max(Work.Y, Math.Min(card.Y, Work.Bottom - card.Height)) };
}

/// <summary>A round clock.</summary>
public static class ClockFace
{
    /// <summary>How far each hand has turned from the top, in degrees. The minute hand steps, so that a clock without a second hand is right for the whole minute.</summary>
    public static (float Hour, float Minute, float Second) Hands(DateTime now) => (now.Hour % 12 * 30 + now.Minute * 0.5f, now.Minute * 6, now.Second * 6);

    /// <summary>In milliseconds, and a little longer so it never wakes up too early.</summary>
    public static int UntilNextSecond(DateTime now) => 1000 - now.Millisecond + 5;
}

/// <summary>The texts of the card with the date, as the user's region writes them.</summary>
/// <param name="Full">The day of the week and the date in one line.</param>
/// <param name="Short">The date with a shorter month, for where Date doesn't fit.</param>
/// <param name="Time">Without AM or PM.</param>
/// <param name="Half">AM or PM, or empty.</param>
public readonly record struct DateFace(string Weekday, string Date, string Short, string Full, string Time, string Half)
{
    public static DateFace Of(DateTime now, CultureInfo culture)
    {
        DateTimeFormatInfo format = culture.DateTimeFormat;
        string day = format.MonthDayPattern;
        var (time, half) = Split(format.ShortTimePattern);
        return new(BarClock.Capital(now.ToString("dddd", culture), culture), BarClock.Capital(now.ToString(day, culture), culture), BarClock.Capital(now.ToString(day.Replace("MMMM", "MMM"), culture), culture),
            BarClock.Capital(now.ToString((day.StartsWith("MMMM", StringComparison.Ordinal) ? "dddd, " : "dddd ") + day, culture), culture), now.ToString(time, culture).Trim(), half ? now.ToString("tt", culture) : "");
    }

    /// <summary>A pattern without AM and PM, and whether it had them. Text in quotes stays as it is.</summary>
    static (string Time, bool Half) Split(string pattern)
    {
        var time = new StringBuilder();
        bool half = false;
        char quote = '\0';
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length) { time.Append(c).Append(pattern[++i]); continue; }
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == 't') { half = true; continue; }
            time.Append(c);
        }
        string left = time.ToString().Trim();
        return (left.Length == 1 ? "%" + left : left, half); // a single letter would be one of .NET's own formats
    }
}
