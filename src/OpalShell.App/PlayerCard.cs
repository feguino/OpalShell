using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>What is playing: its cover, title and place, and the buttons of the player. A quiet card while nothing is.</summary>
sealed class PlayerCard(CardGroup group, Card card) : CardWindow(group, card)
{
    const int Edge = 12, Art = 136, Side = 40; // Side: of a button

    MediaStatus? media; // only while the card shows
    MediaState? now;
    IconImage? cover;
    readonly List<(Box Box, SpriteVisual Plate, Action Press)> buttons = [];
    SpriteVisual? played;
    Box line; // the whole length
    bool moves; // the place changes by itself

    protected override string Name => Core.Card.NameOf(CardKind.Player);
    protected override string Said => now == null ? Words.Of("widget.player.nothing") : Words.Of(now.Playing ? "bar.island.playing" : "bar.island.paused", now.Text);
    /// <summary>The place follows the clock of the cards, so it stands still while nobody can see it.</summary>
    public override bool WantsSeconds => moves;
    public override IEnumerable<Choice> Choices =>
    [
        new(Words.Of(now is { Playing: true } ? "panel.media.pause" : "panel.media.play"), "", () => media?.Toggle(), Off: now is not { CanToggle: true }),
        new(Words.Of("panel.media.next"), "", () => media?.Next(), Off: now is not { CanNext: true }),
        new(Words.Of("panel.media.previous"), "", () => media?.Previous(), Off: now is not { CanPrevious: true }),
    ];

    protected override void ShownChanged()
    {
        if (Shown)
        {
            media = Group.UseMedia(this, Px(Art));
            media.Changed += MediaChanged;
            MediaChanged(); // the status island may know it already
        }
        else if (media != null)
        {
            media.Changed -= MediaChanged;
            media = null;
            Group.LeaveMedia(this);
        }
    }

    void MediaChanged()
    {
        if (media == null) return;
        MediaState? next = media.State;
        bool same = cover == media.Cover && (next == null ? now == null : now != null && next with { Position = now.Position, At = now.At, Rate = now.Rate } == now);
        (now, cover) = (next, media.Cover);
        bool moved = moves;
        moves = now is { Playing: true } && now.Length > TimeSpan.Zero;
        if (moves != moved) Group.PaceChanged();
        if (!same) Draw();
        else if (!moves) ShowPlace(); // otherwise the next second does
    }

    protected override void Draw()
    {
        if (media != null) Group.UseMedia(this, Px(Art)); // the scale may be another one
        Visuals.Clear(Content);
        buttons.Clear();
        played = null;
        int width = (int)Size.X;
        Box art = Turn(new(Px(Edge), Px(Edge), Px(Art), Px(Art)));
        if (cover != null)
        {
            SpriteVisual picture = Compositor.Picture(Surfaces, cover);
            picture.Size = new(art.Width, art.Height);
            picture.Offset = new(art.X, art.Y, 0);
            picture.Clip = Compositor.Rounded(picture.Size, Px(10));
            Content.Children.InsertAtTop(picture);
        }
        else
        {
            Content.Children.InsertAtTop(Compositor.Plate(art, Px(10), Theme.Label with { A = 0x1C }));
            Put(Compositor.Text(Surfaces, MenuBar.Note, Px(40), art.Width, Theme.Label, Visuals.Symbols), art, now == null ? 0.5 : 1);
        }

        int left = Px(Edge + Art + 12), room = width - left - Px(Edge), y = Px(16);
        y = Write(now?.Title ?? Words.Of("widget.player.nothing"), 14.5, 2, strong: now != null, 1, y);
        if (now is { Artist: not "" }) Write(now.Artist, 13, 1, strong: false, Theme.Quiet, y + Px(2));

        if (now is { } state && state.Length > TimeSpan.Zero)
        {
            line = Turn(new(left, Px(92), room, Math.Max(2, Px(4))));
            Content.Children.InsertAtTop(Compositor.Plate(line, line.Height / 2f, Theme.Label with { A = 0x30 }));
            Content.Children.InsertAtTop(played = Compositor.Plate(line with { Width = 0 }, line.Height / 2f, Theme.ActiveIndicator with { A = 255 }));
            ShowPlace();
        }
        else line = default;

        int gap = Math.Min(Px(10), (room - 3 * Px(Side)) / 2), x = left + (room - 3 * Px(Side) - 2 * gap) / 2; // these are in the same order in every language
        if (Words.RightToLeft) x = width - x - 3 * Px(Side) - 2 * gap;
        Button("\uE892", 17, now is { CanPrevious: true }, () => media?.Previous());
        Button(now is { Playing: true } ? "\uE769" : "\uE768", 23, now is { CanToggle: true }, () => media?.Toggle());
        Button("\uE893", 17, now is { CanNext: true }, () => media?.Next());

        // Returns where the next line can start.
        int Write(string text, double size, int lines, bool strong, double opacity, int top)
        {
            SpriteVisual visual = Compositor.Picture(Surfaces, TextImage.Draw(text, Px(size), room, Theme.Label.R, Theme.Label.G, Theme.Label.B, lines: lines, centred: false, strong: strong));
            Put(visual, Turn(new(left, top, (int)visual.Size.X, (int)visual.Size.Y)), opacity);
            return top + (int)visual.Size.Y;
        }

        void Button(string symbol, int size, bool can, Action press)
        {
            Box box = new(x, Px(106), Px(Side), Px(Side));
            x += Px(Side) + gap;
            SpriteVisual plate = Compositor.Plate(box, Px(8), Theme.Label with { A = 0x24 });
            plate.IsVisible = false;
            Content.Children.InsertAtTop(plate);
            Put(Compositor.Text(Surfaces, symbol, Px(size), box.Width, Theme.Label, Visuals.Symbols), box, can ? 1 : 0.35);
            if (can) buttons.Add((box, plate, press));
        }

        void Put(SpriteVisual visual, Box box, double opacity)
        {
            visual.Centre(box);
            visual.Opacity = (float)opacity;
            Content.Children.InsertAtTop(visual);
        }

        Box Turn(Box box) => Words.RightToLeft ? box.Mirror(width) : box;
    }

    void ShowPlace()
    {
        if (played == null || now == null) return;
        int far = (int)Math.Round(line.Width * now.ShareAt(DateTimeOffset.Now));
        if ((int)played.Size.X == far) return; // less than a pixel
        played.Size = new(far, line.Height);
        played.Clip = Compositor.Rounded(played.Size, line.Height / 2f);
        if (Words.RightToLeft) played.Offset = new(line.Right - far, line.Y, 0);
    }

    public override void Tick(DateTime time) { if (moves) ShowPlace(); }

    protected override void Clicked(int x, int y)
    {
        foreach (var (box, _, press) in buttons) if (box.Contains(x, y)) { press(); return; }
        if (media == null || now is not { HasSlider: true } || y < line.Y - Px(8) || y > line.Bottom + Px(5) || x < line.X || x >= line.Right) return;
        double part = (x - line.X) / (double)line.Width;
        TimeSpan place = now.Length * (Words.RightToLeft ? 1 - part : part);
        media.Seek(place);
        now = now with { Position = place, At = DateTimeOffset.Now }; // until the player says so itself
        ShowPlace();
    }

    protected override void Pointed((int X, int Y)? at)
    {
        foreach (var (box, plate, _) in buttons) plate.IsVisible = at is { } p && box.Contains(p.X, p.Y);
    }
}
