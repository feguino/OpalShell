using OpalShell.Core;

public class DragTests
{
    static DockModel Model(string pins, string extras)
    {
        var m = new DockModel(pins.Select(c => c.ToString()));
        m.Update(extras.Select((c, i) => new AppWindow(i + 1, c.ToString())).ToList(), 0);
        return m;
    }
    static DockLayout Layout(DockModel m) => new(m.Pins.Count, m.Items.Count - m.Pins.Count, 46, 10, 10);
    static string Show(DockModel m) => string.Concat(m.Pins) + "|" + string.Concat(m.Items.Skip(m.Pins.Count).Select(i => i.Target));

    /// <summary>Drags in small steps, as a hand does, and returns the layout at the end.</summary>
    static DockLayout Drag(DockModel m, string target, double toX)
    {
        DockLayout l = Layout(m);
        double width = l.Width, x = l.Slots[m.Items.ToList().FindIndex(i => i.Target == target)].Center;
        m.BeginDrag(target);
        for (int step = 0; step <= 200; step++)
        {
            if (m.DragTo(l, x + (toX - x) * step / 200)) l = l.Regroup(m.Pins.Count, m.Items.Count - m.Pins.Count);
            Assert.Equal(width, l.Width, 6);
        }
        return l;
    }

    [Fact]
    public void Pin_moves_right_and_left()
    {
        var m = Model("abcd", "");
        Drag(m, "a", Layout(m).Slots[2].Center);
        Assert.True(m.EndDrag(true));
        Assert.Equal("bcad|", Show(m));
        Drag(m, "d", 0);
        m.EndDrag(true);
        Assert.Equal("dbca|", Show(m));
    }

    [Fact]
    public void Pin_cannot_leave_the_pins()
    {
        var m = Model("ab", "xy");
        Drag(m, "a", 1000);
        m.EndDrag(true);
        Assert.Equal("ba|xy", Show(m));
    }

    [Theory]
    [InlineData("xy")]
    [InlineData("x")] // the last one: the separator must stay during the drag
    public void Running_app_dragged_across_the_separator_is_pinned(string extras)
    {
        var m = Model("ab", extras);
        Drag(m, "x", Layout(m).Slots[1].Center);
        Assert.True(m.EndDrag(true));
        Assert.Equal("axb|" + extras[1..], Show(m));
    }

    [Fact]
    public void Running_app_dragged_there_and_back_is_not_pinned()
    {
        var m = Model("ab", "xy");
        DockLayout l = Drag(m, "x", 20);
        Assert.Equal("xab|y", Show(m));
        for (double x = 20; x < l.Width; x += 2) if (m.DragTo(l, x)) l = l.Regroup(m.Pins.Count, m.Items.Count - m.Pins.Count);
        Assert.False(m.EndDrag(true));
        Assert.Equal("ab|yx", Show(m));
    }

    [Fact]
    public void Cancelled_drag_restores_everything()
    {
        var m = Model("abc", "xy");
        Drag(m, "x", 0);
        Assert.False(m.EndDrag(false));
        Assert.Equal("abc|xy", Show(m));
    }

    [Fact]
    public void Drop_where_it_started_changes_nothing()
    {
        var m = Model("abc", "");
        Drag(m, "b", Layout(m).Slots[1].Center);
        Assert.False(m.EndDrag(true));
    }

    [Fact]
    public void Pin_and_unpin()
    {
        var m = Model("ab", "xy");
        m.Pin("x");
        Assert.Equal("abx|y", Show(m));
        m.Unpin("X"); // running: stays, after the separator
        Assert.Equal("ab|yx", Show(m));
        m.Unpin("a"); // closed: leaves
        Assert.Equal("b|yx", Show(m));
    }
}
