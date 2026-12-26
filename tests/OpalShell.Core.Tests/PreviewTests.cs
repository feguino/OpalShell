using OpalShell.Core;

public class PreviewTests
{
    [Theory]
    [InlineData(1, 1920)]
    [InlineData(5, 1920)]
    [InlineData(12, 1920)]
    [InlineData(60, 1920)]
    [InlineData(4, 500)]
    public void Cards_fit_side_by_side_in_the_room(int windows, int room)
    {
        PreviewLayout layout = PreviewLayout.Create(windows, 1, room);
        Assert.InRange(layout.Cards.Count, 1, windows);
        Assert.True(layout.Width <= room);
        for (int i = 0; i < layout.Cards.Count; i++)
        {
            PreviewCard c = layout.Cards[i];
            Assert.True(c.Area.Right <= layout.Width && c.Area.Bottom <= layout.Height);
            Assert.True(c.Title.Width > 0 && c.Title.Right <= c.Close.X && c.Close.Right <= c.Area.Right && c.Close.Bottom <= c.Picture.Y);
            Assert.True(c.Picture.Width > 0 && c.Picture.Right <= c.Area.Right && c.Picture.Bottom <= c.Area.Bottom);
            if (i > 0) Assert.True(c.Area.X >= layout.Cards[i - 1].Area.Right);
        }
    }

    [Fact]
    public void Every_window_is_shown_when_there_is_room() => Assert.Equal(12, PreviewLayout.Create(12, 1, 1920).Cards.Count);

    [Fact]
    public void No_windows_give_an_empty_panel() => Assert.Empty(PreviewLayout.Create(0, 1, 1920).Cards);

    [Fact]
    public void Pictures_keep_their_shape_and_are_never_enlarged()
    {
        var area = new Box(10, 20, 200, 100);
        Assert.Equal(new Box(21, 20, 177, 100), PreviewLayout.Fit(area, 1920, 1080));
        Assert.Equal(new Box(85, 60, 50, 20), PreviewLayout.Fit(area, 50, 20));
        Assert.Equal(area, PreviewLayout.Fit(area, 0, 0));
    }
}
