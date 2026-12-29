using System.Globalization;
using System.Numerics;
using OpalShell.Core;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>A round clock. Windows' compositor draws it from shapes, so a new time only turns its hands.</summary>
sealed class ClockCard(CardGroup group, Card card) : CardWindow(group, card)
{
    CompositionSpriteShape? hour, minute, second;

    protected override string Name => Core.Card.NameOf(CardKind.Clock);
    protected override string Said => BarClock.Time(DateTime.Now, CultureInfo.CurrentCulture);
    public override bool WantsSeconds => Card.Seconds;
    public override IEnumerable<Choice> Choices => [new(Words.Of("widget.seconds"), "", () => Group.SetSeconds(this, !Card.Seconds), Card.Seconds)];

    protected override void Draw()
    {
        bool large = Card.Size != CardSize.Small;
        float middle = Size.X / 2, radius = middle - Px(large ? 12 : 8);
        var centre = new Vector2(middle);
        ShapeVisual face = Shapes(), hands = Shapes();
        Disc(face, radius, Theme.Label with { A = 0x16 });
        for (int i = 0; i < 60; i++)
        {
            bool five = i % 5 == 0;
            if (!five && !large) continue; // too close together
            float from = radius - Px(large ? 6 : 5), to = from - Px(five ? large ? 8 : 5 : 5);
            Line(face, from, -to, five ? 1.6 : 1, Theme.Label with { A = (byte)(five ? 0xB0 : 0x60) }, i * 6);
        }
        Content.Children.InsertAtTop(face);
        for (int i = 1; i <= 12; i++)
        {
            if (!large && i % 3 != 0) continue;
            SpriteVisual number = Compositor.Text(Surfaces, i.ToString(CultureInfo.CurrentCulture), Px(large ? 22 : 15), Px(60), Theme.Label, strong: true);
            float far = radius - Px(large ? 32 : 21), turn = i * MathF.PI / 6;
            number.Centre(new((int)MathF.Round(middle + far * MathF.Sin(turn)) - Px(30), (int)MathF.Round(middle - far * MathF.Cos(turn)) - Px(20), 2 * Px(30), 2 * Px(20)));
            Content.Children.InsertAtTop(number);
        }
        Argb ink = Theme.Label with { A = 255 }, accent = Theme.ActiveIndicator with { A = 255 };
        hour = Line(hands, radius * 0.52f, radius * 0.1f, large ? 8 : 4.5, ink, 0);
        minute = Line(hands, radius * 0.8f, radius * 0.1f, large ? 6 : 3.5, ink, 0);
        second = Card.Seconds ? Line(hands, radius * 0.86f, radius * 0.16f, large ? 2.2 : 1.5, accent, 0) : null;
        Disc(hands, Px(large ? 6 : 3.5), Card.Seconds ? accent : ink);
        Content.Children.InsertAtTop(hands);

        ShapeVisual Shapes()
        {
            ShapeVisual visual = Compositor.CreateShapeVisual();
            visual.Size = Size;
            return visual;
        }

        void Disc(ShapeVisual into, float r, Argb colour)
        {
            var circle = Compositor.CreateEllipseGeometry();
            (circle.Center, circle.Radius) = (centre, new(r));
            var shape = Compositor.CreateSpriteShape(circle);
            shape.FillBrush = Compositor.Paint(colour);
            into.Shapes.Add(shape);
        }

        // Upwards from the middle, and back across it.
        CompositionSpriteShape Line(ShapeVisual into, float up, float back, double thick, Argb colour, float turn)
        {
            var line = Compositor.CreateLineGeometry();
            (line.Start, line.End) = (centre - new Vector2(0, up), centre + new Vector2(0, back));
            var shape = Compositor.CreateSpriteShape(line);
            (shape.StrokeBrush, shape.StrokeThickness) = (Compositor.Paint(colour), MathF.Max(1, (float)(thick * Scale)));
            shape.StrokeStartCap = shape.StrokeEndCap = CompositionStrokeCap.Round;
            (shape.CenterPoint, shape.RotationAngleInDegrees) = (centre, turn);
            into.Shapes.Add(shape);
            return shape;
        }
    }

    public override void Tick(DateTime now)
    {
        var (h, m, s) = ClockFace.Hands(now);
        Turn(hour, h);
        Turn(minute, m);
        Turn(second, s);

        static void Turn(CompositionSpriteShape? hand, float to) { if (hand != null && hand.RotationAngleInDegrees != to) hand.RotationAngleInDegrees = to; }
    }
}
