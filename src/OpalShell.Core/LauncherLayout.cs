namespace OpalShell.Core;

public enum LauncherMove { Left, Right, Up, Down, PageUp, PageDown, First, Last }

/// <summary>
/// The launcher's search box and the grid below it, in physical pixels from the panel's top left corner. It scrolls by whole pixels; "scroll" is how
/// far the apps have moved up.
/// </summary>
public sealed record LauncherLayout(int Count, int Columns, int Rows, int CellWidth, int CellHeight, int IconSize, int Padding, int Header, double Scale)
{
    const int MostColumns = 7, MostRows = 5;

    /// <param name="room">The size of the screen without the taskbar.</param>
    public static LauncherLayout Create(int count, Box room, double scale)
    {
        int Px(double v) => (int)Math.Round(v * scale);
        int width = Px(116), height = Px(116), padding = Px(20), header = Px(48);
        int columns = Math.Clamp(((int)(room.Width * 0.94) - 2 * padding) / width, 1, MostColumns);
        int most = Math.Clamp(((int)(room.Height * 0.85) - 2 * padding - header) / height, 1, MostRows);
        return new(count, columns, Math.Clamp(Lines(count, columns), 1, most), width, height, Px(52), padding, header, scale);
    }

    static int Lines(int count, int columns) => (count + columns - 1) / columns;

    public int Width => Columns * CellWidth + 2 * Padding;
    public int Height => Header + Rows * CellHeight + 2 * Padding;
    /// <summary>The part where apps are visible.</summary>
    public Box View => new(Padding, Padding + Header, Columns * CellWidth, Rows * CellHeight);
    public Box Search => new(Padding, Padding, Columns * CellWidth, Header - Padding / 2);
    /// <summary>The start of the search box, with its symbol. While a folder is open, that is the way back.</summary>
    public Box Symbol => Search with { Width = (int)Math.Round(38 * Scale) };
    public int MaxScroll => Math.Max(0, Lines(Count, Columns) - Rows) * CellHeight;

    /// <summary>An app's place inside the scrolled part, which starts at the corner of View.</summary>
    public Box Cell(int index) => new(index % Columns * CellWidth, index / Columns * CellHeight, CellWidth, CellHeight);

    /// <summary>The app at a point of the panel, or -1.</summary>
    public int At(int x, int y, int scroll)
    {
        if (!View.Contains(x, y)) return -1;
        int index = (y - View.Y + scroll) / CellHeight * Columns + (x - Padding) / CellWidth;
        return index < Count ? index : -1;
    }

    /// <summary>The first app that is at least partly visible, and the one after the last.</summary>
    public (int First, int End) Visible(int scroll) =>
        (Math.Min(Count, scroll / CellHeight * Columns), Math.Min(Count, Lines(scroll + View.Height, CellHeight) * Columns));

    /// <summary>Where the keyboard goes from an app. Left and right continue on the next line; up and down stay in their column.</summary>
    public int Move(int from, LauncherMove move)
    {
        if (Count == 0) return -1;
        int page = Rows * Columns, last = Count - 1;
        return move switch
        {
            LauncherMove.Left => Math.Max(0, from - 1),
            LauncherMove.Right => Math.Min(last, from + 1),
            LauncherMove.Up => from >= Columns ? from - Columns : from,
            LauncherMove.Down => Down(from, Columns),
            LauncherMove.PageUp => from >= page ? from - page : from % Columns,
            LauncherMove.PageDown => Down(from, page),
            LauncherMove.First => 0,
            _ => last,
        };

        // The last line may be too short for this column.
        int Down(int at, int by) => at + by <= last ? at + by : at / Columns < last / Columns ? Math.Min(last, last / Columns * Columns + at % Columns) : at;
    }

    /// <summary>The nearest scroll position that shows an app completely.</summary>
    public int Reveal(int index, int scroll)
    {
        Box cell = Cell(index);
        return Math.Clamp(scroll, Math.Max(0, cell.Bottom - View.Height), cell.Y);
    }
}
