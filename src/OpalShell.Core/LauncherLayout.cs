namespace OpalShell.Core;

public enum LauncherMove { Left, Right, Up, Down, PageUp, PageDown, First, Last }

/// <summary>The launcher's buttons outside the grid. All switches between all apps and the pinned ones.</summary>
public enum LauncherButton { All, Account, Settings, Folder, Power }

/// <summary>The user's choices for the grid.</summary>
/// <param name="Columns">The most there are. A narrow screen has room for fewer.</param>
/// <param name="RowSpace">Between two lines of apps, in pixels at 100%.</param>
/// <param name="Names">Below pinned apps and folders. All apps and search results always have them.</param>
public sealed record LauncherLook(int Columns = 7, int RowSpace = 22, bool Names = true)
{
    public const int FewestColumns = 4, MostColumns = 12, LeastSpace = 10, MostSpace = 80;

    /// <summary>With every number inside its limits.</summary>
    public LauncherLook Limited() => this with { Columns = Math.Clamp(Columns, FewestColumns, MostColumns), RowSpace = Math.Clamp(RowSpace, LeastSpace, MostSpace) };
}

/// <summary>Where something that is being dragged would go.</summary>
/// <param name="Index">Into this item, or in front of it.</param>
/// <param name="AtEnd">In front of it, but the pointer is beside the item before, which may be on the line above.</param>
public readonly record struct LauncherPlace(int Index, bool Into, bool AtEnd);

/// <summary>
/// The launcher's search box, the grid below it and the bar at the bottom, in physical pixels from the panel's top left corner. It scrolls by whole pixels; "scroll" is how
/// far the apps have moved up.
/// </summary>
public sealed record LauncherLayout(int Count, int Columns, int Rows, int CellWidth, int RowSpace, int IconSize, int Padding, int Header, int Footer, double Scale)
{
    /// <summary>The items have their names below them. The panel keeps its size without.</summary>
    public bool Names { get; init; } = true;

    int Content(bool names) => names ? Px(94) : IconSize; // a name has two lines
    public int CellHeight => Content(Names) + RowSpace;
    /// <summary>From the top of a cell to its icon.</summary>
    public int IconTop => RowSpace / 2 + (Names ? Px(1) : 0);
    /// <summary>The size of the mark around the selected item, in the middle of its cell.</summary>
    public (int Width, int Height) Selection
    {
        get
        {
            int height = Math.Min(CellHeight - 2 * Px(3), Content(Names) + Px(16));
            return (Names ? CellWidth - 2 * Px(3) : height, height);
        }
    }

    /// <summary>Depends on the user's name.</summary>
    public int AccountWidth { get; init; }

    /// <summary>Of the button that switches between all apps and the pinned ones. Depends on the language.</summary>
    public int ToggleWidth { get; init; } = (int)Math.Round(116 * Scale);

    /// <summary>The other way round, for languages written from right to left. The order of the items stays the same.</summary>
    public bool Mirrored { get; init; }

    Box Turn(Box box, int within) => Mirrored ? box.Mirror(within) : box;

    const int MostRows = 5;

    /// <param name="room">The size of the screen without the taskbar.</param>
    public static LauncherLayout Create(int count, Box room, double scale, LauncherLook? look = null)
    {
        look = (look ?? new()).Limited();
        int Px(double v) => (int)Math.Round(v * scale);
        int width = Px(116), space = Px(look.RowSpace), height = Px(94) + space, padding = Px(20), header = Px(54), footer = Px(60);
        int columns = Math.Clamp(((int)(room.Width * 0.94) - 2 * padding) / width, 1, look.Columns);
        int most = Math.Clamp(((int)(room.Height * 0.85) - padding - header - footer) / height, 1, MostRows);
        return new(count, columns, Math.Clamp(Lines(count, columns), 1, most), width, space, Px(52), padding, header, footer, scale);
    }

    static int Lines(int count, int columns) => (count + columns - 1) / columns;

    public int Width => Columns * CellWidth + 2 * Padding;
    public int Height => Padding + Header + ViewHeight + Footer;
    int ViewHeight => Rows * (Content(names: true) + RowSpace);
    /// <summary>The part where apps are visible.</summary>
    public Box View => new(Padding, Padding + Header, Columns * CellWidth, ViewHeight);
    public Box Search => Turn(new(Padding, Padding, Columns * CellWidth - ToggleWidth - Px(10), Header - Padding / 2), Width);
    int Px(double v) => (int)Math.Round(v * Scale);

    public Box Button(LauncherButton button)
    {
        int size = Px(44), y = Height - Footer + (Footer - size) / 2, edge = Px(13);
        return Turn(button switch
        {
            LauncherButton.All => new(Width - Padding - ToggleWidth, Padding, ToggleWidth, Search.Height),
            LauncherButton.Account => new(edge, y, AccountWidth, size),
            _ => new(Width - edge - size - (LauncherButton.Power - button) * Px(48), y, size, size),
        }, Width);
    }

    /// <summary>The button at a point of the panel, or null.</summary>
    public LauncherButton? ButtonAt(int x, int y)
    {
        foreach (LauncherButton b in Enum.GetValues<LauncherButton>()) if (Button(b).Contains(x, y)) return b;
        return null;
    }
    public int MaxScroll => Math.Max(0, Lines(Count, Columns) * CellHeight - ViewHeight);

    /// <summary>An app's place inside the scrolled part, which starts at the corner of View.</summary>
    public Box Cell(int index) => Turn(new(index % Columns * CellWidth, index / Columns * CellHeight, CellWidth, CellHeight), Columns * CellWidth);

    /// <summary>The app at a point of the panel, or -1.</summary>
    public int At(int x, int y, int scroll)
    {
        if (!View.Contains(x, y)) return -1;
        if (Mirrored) x = Width - 1 - x;
        int index = (y - View.Y + scroll) / CellHeight * Columns + (x - Padding) / CellWidth;
        return index < Count ? index : -1;
    }

    /// <summary>Where a dragged item would go at a point of the panel, or null outside the grid.</summary>
    /// <param name="mayGroup">In the middle of another item, it would go into that.</param>
    public LauncherPlace? Place(int x, int y, int scroll, bool mayGroup)
    {
        if (!View.Contains(x, y)) return null;
        int index = At(x, y, scroll);
        if (index < 0) return new(Count, false, Count > 0); // the free space after the last one
        if (Mirrored) x = Width - 1 - x;
        double part = (double)((x - Padding) % CellWidth) / CellWidth;
        if (mayGroup && part is >= 0.25 and < 0.75) return new(index, true, false);
        return part < 0.5 ? new(index, false, false) : new(index + 1, false, true);
    }

    /// <summary>Where the line goes that marks a place between two items, inside the scrolled part.</summary>
    public (int X, Box Cell) Mark(LauncherPlace place)
    {
        Box cell = Cell(place.AtEnd ? place.Index - 1 : place.Index);
        return (place.AtEnd != Mirrored ? cell.Right : cell.X, cell);
    }

    /// <summary>The first app that is at least partly visible, and the one after the last.</summary>
    public (int First, int End) Visible(int scroll) =>
        (Math.Min(Count, scroll / CellHeight * Columns), Math.Min(Count, Lines(scroll + View.Height, CellHeight) * Columns));

    /// <summary>Where the keyboard goes from an app. Left and right continue on the next line; up and down stay in their column.</summary>
    public int Move(int from, LauncherMove move)
    {
        if (Count == 0) return -1;
        int page = Math.Max(1, ViewHeight / CellHeight) * Columns, last = Count - 1;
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
