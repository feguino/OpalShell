using OpalShell.Core;

public sealed class GenieTests
{
    static readonly Box window = new(300, 200, 800, 600), screen = new(100, 0, 1920, 1080);

    [Fact]
    public void The_way_leads_to_a_dock_on_any_side()
    {
        Assert.Equal(new GeniePath(200, 1000, 200, 800, 900, 948, 1034), GeniePath.Create(window, new(1000, 1010, 48, 48), screen, DockPosition.Bottom));
        Assert.Equal(new GeniePath(200, 800, 200, 1000, 500, 548, 1880), GeniePath.Create(window, new(1956, 500, 48, 48), screen, DockPosition.Right));
        // Toward the left, so everything counts the other way: the right edge comes first.
        Assert.Equal(new GeniePath(200, 800, -1000, -200, 500, 548, -34), GeniePath.Create(window, new(110, 500, 48, 48), screen, DockPosition.Left));
    }

    [Fact]
    public void A_window_behind_the_dock_doesnt_jump() =>
        Assert.Equal(1080, GeniePath.Create(new(100, 0, 1920, 1080), new(1000, 1010, 48, 48), screen, DockPosition.Bottom).End);

    [Fact]
    public void Never_covers_the_whole_screen()
    {
        Assert.Equal(new Box(300, 200, 800, 858), GeniePath.Area(window, new(1000, 1010, 48, 48), screen));
        Assert.Equal(new Box(100, 1, 1920, 1079), GeniePath.Area(screen, new(1000, 1010, 48, 48), screen));
    }

    [Theory]
    [InlineData(1099, 200, true)]
    [InlineData(841, 247, true)]
    [InlineData(839, 210, false)]
    [InlineData(1000, 248, false)]
    [InlineData(1000, 199, false)]
    [InlineData(1100, 210, false)]
    public void Knows_the_corner_with_the_buttons(int x, int y, bool near)
    {
        Assert.Equal(near, MinimizeButton.IsNear(window, x, y, 1, false));
        Assert.Equal(near, MinimizeButton.IsNear(window, 300 + 1099 - x, y, 1, true)); // the other way round
    }

    [Fact]
    public void Knows_the_minimize_button()
    {
        foreach (int hit in new[] { 1, 2, 8 }) Assert.True(MinimizeButton.IsHit(hit, window, 980, 1, false));
        foreach (int other in new[] { 0, 9, 20 }) Assert.False(MinimizeButton.IsHit(other, window, 980, 1, false));
        Assert.True(MinimizeButton.IsHit(8, window, 900, 1, false)); // farther left, but the program says so
        Assert.False(MinimizeButton.IsHit(2, window, 900, 1, false)); // the title bar
        Assert.False(MinimizeButton.IsHit(8, window, 1030, 1, false)); // the maximize button
        Assert.True(MinimizeButton.IsHit(1, window, 860, 2, false));
        Assert.True(MinimizeButton.IsHit(1, window, 420, 1, true));
    }

    [Fact]
    public void Knows_the_keys_that_minimize()
    {
        var keys = new MinimizeKeys();
        foreach (int key in new[] { 'M', 'D', 0x28, 'A' }) Assert.Equal(MinimizeKey.None, keys.Hear(key, true)); // without the Windows key
        Assert.Equal(MinimizeKey.Ready, keys.Hear(0x5B, true));
        Assert.Equal(MinimizeKey.None, keys.Hear(0x5B, true)); // held
        Assert.Equal(MinimizeKey.Down, keys.Hear(0x28, true));
        Assert.Equal(MinimizeKey.None, keys.Hear(0x28, false));
        Assert.Equal(MinimizeKey.None, keys.Hear('M', true));
        Assert.Equal(MinimizeKey.None, keys.Hear('D', true));
        Assert.Equal(MinimizeKey.Other, keys.Hear(0x26, true)); // the arrow up
        Assert.Equal(MinimizeKey.None, keys.Hear(0x26, false));
        Assert.Equal(MinimizeKey.Done, keys.Hear(0x5B, false));
        Assert.Equal(MinimizeKey.None, keys.Hear('M', true));
    }

    [Fact]
    public void Turns_columns_into_rows()
    {
        byte[] pixels = Of(1, 2, 3, 4, 5, 6); // 3 wide, 2 high
        Assert.Equal(Of(1, 4, 2, 5, 3, 6), WindowPixels.Turn(pixels, 3, 2, DockPosition.Right));
        Assert.Equal(Of(3, 6, 2, 5, 1, 4), WindowPixels.Turn(pixels, 3, 2, DockPosition.Left)); // the last column is the farthest

        static byte[] Of(params byte[] values) => values.SelectMany(v => new byte[] { v, v, v, v }).ToArray();
    }

    [Fact]
    public void Only_the_corners_are_see_through()
    {
        byte[] pixels = Enumerable.Repeat((byte)200, 40 * 30 * 4).ToArray();
        WindowPixels.Shape(pixels, 40, 30, 8);
        foreach (int at in new[] { 0, 39, 29 * 40, 30 * 40 - 1 }) Assert.Equal([0, 0, 0, 0], pixels[(at * 4)..(at * 4 + 4)]);
        foreach (int at in new[] { 15 * 40, 20, 15 * 40 + 20 }) Assert.Equal([200, 200, 200, 255], pixels[(at * 4)..(at * 4 + 4)]);
        WindowPixels.Shape(new byte[2 * 2 * 4], 2, 2, 8); // smaller than its corners
        byte[] square = Enumerable.Repeat((byte)200, 16).ToArray();
        WindowPixels.Shape(square, 2, 2, 0);
        Assert.Equal(200, square[0]);
    }

    [Fact]
    public void A_picture_survives_packing()
    {
        byte[] pixels = new byte[400 * 300 * 4];
        Assert.True(WindowPixels.IsBlank(pixels));
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        Assert.True(WindowPixels.IsBlank(pixels)); // solid black
        new Random(1).NextBytes(pixels.AsSpan(1000, 5000));
        Assert.False(WindowPixels.IsBlank(pixels));
        byte[] packed = WindowPixels.Pack(pixels);
        Assert.True(packed.Length < pixels.Length / 10);
        Assert.Equal(pixels, WindowPixels.Unpack(packed, pixels.Length));
    }
}
