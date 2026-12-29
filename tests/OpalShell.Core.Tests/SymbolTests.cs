using OpalShell.Core;

namespace OpalShell.Core.Tests;

public class SymbolTests
{
    public static TheoryData<char> Every => [.. Symbols.All];

    [Theory, MemberData(nameof(Every))]
    public void Every_symbol_fits_on_its_square(char symbol)
    {
        foreach (SymbolPart part in Symbols.Find(symbol.ToString())!)
            foreach (var (x, y) in SymbolArt.Outline(part.Path).SelectMany(l => l))
            {
                Assert.InRange(x, 0.75, SymbolArt.Side - 0.75); // half a line from the edge
                Assert.InRange(y, 0.75, SymbolArt.Side - 0.75);
            }
    }

    [Theory, MemberData(nameof(Every))]
    public void Every_symbol_can_be_seen_at_every_size(char symbol)
    {
        foreach (int size in new[] { 11, 17, 19, 23, 28, 38 }) Assert.Contains(SymbolArt.Draw(Symbols.Find(symbol.ToString())!, size), c => c > 180); // the most a thin slanted line surely gives
    }

    [Theory, InlineData(16), InlineData(20), InlineData(24), InlineData(32)]
    public void Both_halves_look_the_same(int letters)
    {
        int size = SymbolArt.SizeFor(letters * 1.125);
        foreach (char symbol in "\uEEA1\uEEA0\uE706\uE720\uE710\uE922") // processor, memory, brightness, microphone, plus, maximize
        {
            byte[] cover = SymbolArt.Draw(Symbols.Find(symbol.ToString())!, size);
            for (int i = 0; i < cover.Length; i++) Assert.InRange(cover[i] - cover[i / size * size + size - 1 - i % size], -2, 2);
        }
    }

    [Fact]
    public void Straight_lines_cover_whole_pixels()
    {
        byte[] cover = SymbolArt.Draw(Symbols.Find("\uE738")!, 19); // minus
        Assert.Equal(255, cover[9 * 19 + 9]);
        Assert.InRange(cover[8 * 19 + 9], 0, 40);
        Assert.Equal(cover[8 * 19 + 9], cover[10 * 19 + 9]);
    }

    [Fact]
    public void A_fuller_battery_has_more_in_it()
    {
        foreach (bool charging in new[] { false, true })
        {
            int[] ink = [.. Enumerable.Range(0, 11).Select(t => SymbolArt.Draw(Symbols.Find(Symbols.Battery(t, charging).ToString())!, 38).Sum(c => c))];
            Assert.Equal(ink.Order(), ink);
            Assert.Equal(11, Enumerable.Range(0, 11).Select(t => Symbols.Battery(t, charging)).Distinct().Count());
        }
    }

    [Fact]
    public void Paths_are_read_as_in_svg_files()
    {
        Assert.Equal([(1, 2), (4, 2), (4, 6), (1, 2)], SymbolArt.Outline("M1 2h3v4z")[0]);
        Assert.Equal([(1, 1), (1.5, 0.5)], SymbolArt.Outline("m1 1 .5-.5")[0]);
        foreach (var (x, y) in SymbolArt.Outline("M4 12a8 8 0 0 1 16 0")[0]) // over the top
        {
            Assert.Equal(8, Math.Sqrt((x - 12) * (x - 12) + (y - 12) * (y - 12)), 6);
            Assert.True(y <= 12.000001);
        }
        Assert.Throws<FormatException>(() => SymbolArt.Outline("M1 1Q2 2 3 3"));
        Assert.Throws<FormatException>(() => SymbolArt.Outline("M1"));
    }

    [Fact]
    public void Other_text_has_no_drawing()
    {
        Assert.Null(Symbols.Find(""));
        Assert.Null(Symbols.Find("A"));
        Assert.Null(Symbols.Find("\uE702\uE702"));
    }
}
