using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>A notification in full, with a way to its app and to all the others. Opens below the status island.</summary>
sealed class NoticePanel : ControlPanel
{
    const int Pad = 16, Art = 32, TextTop = 58, TitleHigh = 24, ButtonHigh = 36, MostLines = 6;
    readonly Notice notice;
    readonly IconImage? icon, body;
    readonly int high;
    readonly Action? go;
    readonly Action dismiss, all;

    /// <param name="open">Goes to the app, or null if that isn't possible.</param>
    /// <param name="all">Shows Windows' own list.</param>
    public static NoticePanel Create(Theme theme, double scale, Box below, Box screen, nint cameFrom, Notice notice, IconImage? icon, Action? open, Action dismiss, Action all)
    {
        // Drawn first, as the panel is as high as its text needs.
        IconImage? body = notice.Body == "" ? null : TextImage.Draw(notice.Body, (int)Math.Round(13 * scale), (int)Math.Round((Wide - 2 * Pad) * scale), theme.Label.R, theme.Label.G, theme.Label.B, lines: MostLines, centred: false);
        int high = TextTop + TitleHigh + (body == null ? 0 : (int)Math.Ceiling(body.Height / scale) + 4) + 12 + ButtonHigh + 6 + Foot;
        return new(theme, scale, high, below, screen, cameFrom, notice, icon, body, open, dismiss, all);
    }

    NoticePanel(Theme theme, double scale, int high, Box below, Box screen, nint cameFrom, Notice notice, IconImage? icon, IconImage? body, Action? open, Action dismiss, Action all) : base(theme, scale, high, below, screen, cameFrom) =>
        (this.high, this.notice, this.icon, this.body, go, this.dismiss, this.all) = (high, notice, icon, body, open, dismiss, all);

    /// <summary>With everything in it, for a screen reader.</summary>
    public override string Title => string.Join(". ", new[] { notice.App, notice.Title, notice.Body }.Where(t => t != ""));
    protected override int Columns => int.MaxValue;

    protected override void Fill()
    {
        Argb faint = Theme.Label with { A = 0xB8 };
        Box art = Turn(new(Px(Pad), Px(14), Px(Art), Px(Art)));
        if (icon != null)
        {
            SpriteVisual picture = Compositor.Picture(Surfaces, icon);
            picture.Size = new(art.Width, art.Height);
            picture.Offset = new(art.X, art.Y, 0);
            Add(picture);
        }
        else AddText(MenuBar.Bell, 20, art, face: Visuals.Symbols);
        const int time = 70;
        int left = Pad + Art + 10;
        AddText(notice.App, 13, Turn(new(Px(left), Px(14), Px(Wide - Pad - left - time), Px(Art))), centred: false, colour: faint);
        Box at = Turn(new(Px(Wide - Pad - time), Px(14), Px(time), Px(Art)));
        SpriteVisual clock = AddText(BarClock.Time(notice.At.LocalDateTime, CultureInfo.CurrentCulture), 12, at, colour: faint);
        clock.Offset = clock.Offset with { X = Words.RightToLeft ? at.X : at.Right - clock.Size.X };

        AddText(notice.Title, 15, Turn(new(Px(Pad), Px(TextTop), Px(Wide - 2 * Pad), Px(TitleHigh))), centred: false);
        if (body != null)
        {
            SpriteVisual text = Compositor.Picture(Surfaces, body);
            text.Offset = new(Words.RightToLeft ? Px(Wide - Pad) - body.Width : Px(Pad), Px(TextTop + TitleHigh + 4), 0);
            text.Opacity = 0.8f;
            Add(text);
        }

        int y = high - Foot - 6 - ButtonHigh, half = (Wide - 2 * Edge - 8) / 2;
        if (go != null) Press("open", Words.Of("panel.notice.open"), Turn(new(Px(Edge), Px(y), Px(half), Px(ButtonHigh))), () => { Close(false); go(); }, true);
        Press("dismiss", Words.Of("panel.notice.dismiss"), go == null ? new(Px(Edge), Px(y), Px(Wide - 2 * Edge), Px(ButtonHigh)) : Turn(new(Px(Edge + half + 8), Px(y), Px(half), Px(ButtonHigh))), () => { dismiss(); Close(true); });
        Link(high, "all", Words.Of("bar.notifications"), all);
    }
}
