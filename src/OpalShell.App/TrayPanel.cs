using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.App;

/// <summary>The icons of other programs that aren't on the bar itself.</summary>
sealed class TrayPanel : PanelWindow
{
    const int Side = 40, Edge = 8;
    readonly Action<TrayIcon, bool, POINT> click;
    IReadOnlyList<TrayPicture> icons;
    readonly int columns, room;

    TrayPanel(Theme theme, double scale, IReadOnlyList<TrayPicture> icons, int columns, int rows, Box below, Box screen, nint cameFrom, Action<TrayIcon, bool, POINT> click)
        : base(theme, scale, (columns * Side + 2 * Edge, rows * Side + 2 * Edge), below, screen, cameFrom) =>
        (this.icons, this.columns, this.click, room) = (icons, columns, click, columns * rows);

    public static TrayPanel Create(Theme theme, double scale, IReadOnlyList<TrayPicture> icons, Box below, Box screen, nint cameFrom, Action<TrayIcon, bool, POINT> click)
    {
        int columns = Math.Clamp((int)Math.Ceiling(Math.Sqrt(icons.Count)), 3, 8), rows = Math.Clamp((icons.Count + columns - 1) / columns, 1, 12);
        return new(theme, scale, icons, columns, rows, below, screen, cameFrom, click);
    }

    public override string Title => Words.Of("bar.hiddenIcons");
    protected override int Columns => columns;

    /// <returns>False if they no longer fit, or there are none.</returns>
    public bool Update(IReadOnlyList<TrayPicture> now)
    {
        if (now.Count == 0 || now.Count > room) return false;
        icons = now;
        Refill();
        return true;
    }

    protected override void Fill()
    {
        for (int i = 0; i < Math.Min(icons.Count, room); i++)
        {
            TrayPicture icon = icons[i];
            Box box = Turn(new(Px(Edge + i % columns * Side), Px(Edge + i / columns * Side), Px(Side), Px(Side)));
            if (icon.Image != null)
            {
                var picture = Compositor.Picture(Surfaces, icon.Image);
                picture.Size = new(Px(16));
                picture.Centre(box);
                Add(picture);
            }
            // The panel closes when the program shows its window. Closing it now could keep that behind other windows. It stays
            // for the program's menu, so that other icons can be used after it.
            AddButton(new(icon.Icon.Key, icon.Name, box, right =>
            {
                if (right) StayFor((nint)icon.Icon.Window);
                click(icon.Icon, right, Middle(box));
            }));
        }
    }
}
