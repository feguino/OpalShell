using System.Globalization;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>The next appointments, with their time and place.</summary>
sealed class AgendaCard(CardGroup group, Card card) : CardWindow(group, card)
{
    const int Edge = 14, Top = 10, Heading = 18, Row = 34, Below = 18; // Below: for the notice

    AgendaStatus? agenda; // only while the card shows
    IReadOnlyList<AgendaRow> rows = [];
    (string Rows, string Notice, string Empty)? shown;

    protected override string Name => Core.Card.NameOf(CardKind.Agenda);
    protected override string Said => string.Join(". ", rows.Select(r => r.Heading ? r.Text : $"{r.Text}, {r.Detail}").Append(Empty).Append(agenda?.Notice ?? "").Where(t => t != ""));
    public override IEnumerable<Choice> Choices => [new(Words.Of("widget.agenda.files"), "", Group.ChooseCalendars)];

    string Empty => agenda is { HasCalendars: false } ? Words.Of("widget.agenda.choose") : agenda is { Items: not null, Notice: "" } && rows.Count == 0 ? Words.Of("widget.agenda.none") : "";

    protected override void ShownChanged()
    {
        if (Shown)
        {
            agenda = Group.UseAgenda(this);
            agenda.Changed += AgendaChanged;
            AgendaChanged(); // another card may have it already
        }
        else if (agenda != null)
        {
            agenda.Changed -= AgendaChanged;
            agenda = null;
            Group.LeaveAgenda(this);
        }
    }

    void AgendaChanged() => Tick(DateTime.Now);

    protected override void Draw() => shown = null; // Tick follows

    protected override void Clicked(int x, int y) { if (agenda is { HasCalendars: false }) Group.ChooseCalendars(); }

    public override void Tick(DateTime now)
    {
        if (agenda == null) return; // it comes with ShownChanged
        string notice = agenda.Notice;
        int room = (Card.Size == CardSize.Large ? 332 : 160) - 2 * Top - (notice == "" ? 0 : Below);
        rows = Agenda.Rows(agenda.Items ?? [], now, CultureInfo.CurrentCulture, room, Heading, Row);
        var wanted = (string.Join('\n', rows), notice, Empty);
        if (wanted == shown) return;
        shown = wanted;
        Visuals.Clear(Content);
        int width = (int)Size.X, inside = width - 2 * Px(Edge), y = Px(Top);
        foreach (AgendaRow row in rows)
        {
            if (row.Heading)
            {
                Line(row.Text, 12, Px(Edge), inside, y, Px(Heading), Theme.AccentText, strong: true);
                y += Px(Heading);
                continue;
            }
            Content.Children.InsertAtTop(Compositor.Plate(Turn(new(Px(Edge), y + Px(4), Math.Max(2, Px(3)), Px(Row - 7))), Px(3) / 2f, Theme.ActiveIndicator with { A = (byte)(row.Running ? 255 : 0x60) }));
            Line(row.Text, 13.5, Px(Edge + 10), inside - Px(10), y + Px(1), Px(17), Theme.Label, strong: row.Running);
            Line(row.Detail, 12, Px(Edge + 10), inside - Px(10), y + Px(17), Px(15), Theme.Label, Theme.Quiet);
            y += Px(Row);
        }
        if (notice != "") Line(notice, 12, Px(Edge), inside, (int)Size.Y - Px(Top - 2 + Below), Px(Below), Theme.Label);
        if (Empty != "")
        {
            SpriteVisual text = Compositor.Text(Surfaces, Empty, Px(14), inside, Theme.Label, lines: 3);
            text.Centre(new(0, 0, width, (int)Size.Y));
            Content.Children.InsertAtTop(text);
        }

        void Line(string text, double size, int x, int most, int top, int height, Argb colour, double opacity = 1, bool strong = false)
        {
            SpriteVisual line = Compositor.Text(Surfaces, text, Px(size), most, colour, strong: strong);
            line.Centre(Turn(new(x, top, (int)line.Size.X, height)));
            line.Opacity = (float)opacity;
            Content.Children.InsertAtTop(line);
        }

        Box Turn(Box box) => Words.RightToLeft ? box.Mirror(width) : box;
    }
}
