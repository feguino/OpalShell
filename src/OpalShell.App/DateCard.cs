using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>The weekday and the date, with the time in large digits.</summary>
sealed class DateCard(CardGroup group, Card card) : CardWindow(group, card)
{
    DateFace? shown;

    protected override string Name => Core.Card.NameOf(CardKind.Date);
    protected override string Said => $"{BarClock.LongDate(DateTime.Now, CultureInfo.CurrentCulture)}, {BarClock.Time(DateTime.Now, CultureInfo.CurrentCulture)}";

    protected override void Draw() => shown = null; // Tick follows

    public override void Tick(DateTime now)
    {
        DateFace face = DateFace.Of(now, CultureInfo.CurrentCulture);
        if (face == shown) return;
        shown = face;
        Visuals.Clear(Content);
        bool small = Card.Size == CardSize.Small;
        int room = (int)Size.X - 2 * Px(12);
        var lines = new List<(SpriteVisual Text, int Height)>(); // from top to bottom, together in the middle of the card
        if (small)
        {
            Add(face.Weekday, 14, 19, Theme.AccentText, strong: true);
            Add(TextImage.Width(face.Date, Px(13)) <= room ? face.Date : face.Short, 13, 18, Theme.Label);
        }
        else Add(face.Full, 15, 22, Theme.AccentText, strong: true);
        int digits = small ? 48 : 66;
        while (digits > 16 && TextImage.Width(face.Time, Px(digits)) * 1.08 > room) digits -= 2; // 1.08: Width is that of the lighter letters
        Add(face.Time, digits, small ? 56 : 72, Theme.Label, strong: true);
        if (face.Half != "") Add(face.Half, 13, 16, Theme.Label).Opacity = (float)Theme.Quiet;
        int y = ((int)Size.Y - lines.Sum(l => l.Height)) / 2;
        foreach (var (text, height) in lines)
        {
            text.Centre(new(0, y, (int)Size.X, height));
            Content.Children.InsertAtTop(text);
            y += height;
        }

        SpriteVisual Add(string text, int pixels, int height, Argb colour, bool strong = false)
        {
            SpriteVisual line = Compositor.Text(Surfaces, text, Px(pixels), room, colour, strong: strong);
            lines.Add((line, Px(height)));
            return line;
        }
    }
}
