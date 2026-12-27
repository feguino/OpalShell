using OpalShell.Core;

public class LayoutTests
{
    static readonly Magnifier Mag = new(0.55, 146);

    [Fact]
    public void Pointer_position_never_moves() => Assert.Equal(0, Mag.Shift(0), 9);

    [Fact]
    public void Icon_under_pointer_is_largest_and_distant_icons_are_unchanged()
    {
        Assert.Equal(1.55, Mag.Scale(0), 9);
        Assert.Equal(1, Mag.Scale(146), 9);
        Assert.Equal(1, Mag.Scale(-500), 9);
        Assert.Equal(Mag.MaxShift, Mag.Shift(500), 9);
        Assert.Equal(-Mag.MaxShift, Mag.Shift(-500), 9);
    }

    [Fact]
    public void Magnified_icons_never_overlap()
    {
        var layout = new DockLayout(8, 3, 46, 10, 10);
        for (double mouse = 0; mouse <= layout.Width; mouse += 0.5)
            for (int i = 1; i < layout.Slots.Count; i++)
            {
                double a = layout.Slots[i - 1].Center - mouse, b = layout.Slots[i].Center - mouse;
                double gap = b + Mag.Shift(b) - (a + Mag.Shift(a)) - 23 * (Mag.Scale(a) + Mag.Scale(b));
                Assert.True(gap > 0, $"icons {i - 1} and {i} overlap by {-gap:0.0} at {mouse}");
            }
    }

    [Fact]
    public void Separator_appears_only_between_two_groups()
    {
        Assert.NotNull(new DockLayout(2, 1, 46, 10, 10).Separator);
        Assert.Null(new DockLayout(2, 0, 46, 10, 10).Separator);
        Assert.Null(new DockLayout(0, 2, 46, 10, 10).Separator);
    }

    [Fact]
    public void Hit_test_finds_each_icon_and_rejects_the_ends()
    {
        var layout = new DockLayout(2, 2, 46, 10, 10);
        for (int i = 0; i < 4; i++) Assert.Equal(i, layout.HitTest(layout.Slots[i].Center));
        Assert.Equal(-1, layout.HitTest(2));
        Assert.Equal(-1, layout.HitTest(layout.Separator!.Value));
        Assert.Equal(-1, layout.HitTest(layout.Width - 2));
    }

    [Theory]
    [InlineData(46, 10)]
    [InlineData(46, 0)]
    [InlineData(24, 40)]
    public void There_is_always_room_between_two_icons(double size, double spacing)
    {
        var layout = new DockLayout(3, 0, size, spacing, 10);
        for (int i = 0; i < 3; i++) Assert.Equal(i, layout.IconAt(layout.Slots[i].Center + size * 0.4));
        double between = (layout.Slots[0].Center + layout.Slots[1].Center) / 2;
        Assert.Equal(-1, layout.IconAt(between - 2));
        Assert.Equal(-1, layout.IconAt(between + 2));
        Assert.Equal(-1, layout.IconAt(2));
    }

    [Fact]
    public void Empty_dock_is_only_padding() => Assert.Equal(20, new DockLayout(0, 0, 46, 10, 10).Width);
}
