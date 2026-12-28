using Xunit;

namespace OpalShell.Core.Tests;

public class PanelTests
{
    // A view of 100 pixels that starts 50 down, with ten lines of 30.
    static readonly PanelScroll list = new(new(0, 50, 300, 100), 300);
    static Box Line(int i) => new(10, 50 + i * 30, 280, 30);

    [Fact]
    public void A_list_with_room_for_everything_does_not_scroll()
    {
        var small = new PanelScroll(new(0, 50, 300, 100), 60);
        Assert.Equal(0, small.Most);
        Assert.Equal(0, small.Clamp(40));
        Assert.Equal((0, 100), small.Mark(0, 20));
    }

    [Fact]
    public void Scrolling_stops_at_both_ends()
    {
        Assert.Equal(200, list.Most);
        Assert.Equal(0, list.Clamp(-5));
        Assert.Equal(200, list.Clamp(900));
    }

    [Theory]
    [InlineData(1, 0, 0)] // can be seen already
    [InlineData(3, 0, 20)] // partly below: only as far as needed
    [InlineData(9, 0, 200)]
    [InlineData(2, 100, 60)] // above
    public void A_line_is_shown_with_the_least_scrolling(int line, int at, int expected) => Assert.Equal(expected, list.Reveal(Line(line), at));

    [Fact]
    public void The_first_and_last_lines_bring_what_is_beside_them()
    {
        Assert.Equal(0, list.Reveal(Line(1), 100, first: true)); // its heading is line 0
        Assert.Equal(200, list.Reveal(Line(8), 0, last: true)); // a text without a button is below it
        Assert.Equal(180, list.Reveal(Line(6), 200, first: true)); // too far from the top to show both
    }

    [Fact]
    public void Only_lines_in_the_view_are_shown()
    {
        Assert.True(list.Shows(Line(3), 0)); // partly
        Assert.False(list.Shows(Line(4), 0));
        Assert.False(list.Shows(Line(0), 30));
    }

    [Fact]
    public void The_mark_goes_from_the_top_to_the_bottom()
    {
        Assert.Equal((0, 33), list.Mark(0, 20));
        Assert.Equal((67, 33), list.Mark(200, 20));
        Assert.Equal(20, new PanelScroll(list.View, 100_000).Mark(0, 20).Length);
    }

    [Fact]
    public void Going_back_returns_to_the_button_and_the_scroll_position()
    {
        var pages = new PanelPages();
        Assert.Null(pages.Current);
        pages.Open("device", "device:1", 40);
        pages.Open("apps", "more", 7);
        Assert.Equal("apps", pages.Current);
        Assert.Equal(("more", 7), pages.Back());
        Assert.Equal("device", pages.Current);
        Assert.Equal(("device:1", 40), pages.Back());
        Assert.Null(pages.Current);
        Assert.Null(pages.Back());
    }
}
