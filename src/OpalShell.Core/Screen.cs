namespace OpalShell.Core;

/// <param name="Id">Stays the same when the screen is unplugged and connected again.</param>
/// <param name="Number">Windows' own number for it.</param>
/// <param name="Work">The part that isn't taken by the taskbar.</param>
public sealed record Screen(string Id, int Number, Box Area, Box Work, bool Main)
{
    /// <summary>The choice that follows Windows' main screen, and the one for a dock on every screen.</summary>
    public const string MainScreen = "main", AllScreens = "all";

    public string Name => Words.Of("screen", Number, Area.Width, Area.Height);

    /// <summary>The screens that get a dock. A chosen screen that isn't connected is replaced by the main one.</summary>
    public static IReadOnlyList<Screen> Pick(IReadOnlyList<Screen> screens, string choice)
    {
        if (choice.Equals(AllScreens, StringComparison.OrdinalIgnoreCase)) return screens;
        Screen? one = screens.FirstOrDefault(s => s.Id.Equals(choice, StringComparison.OrdinalIgnoreCase)) ?? screens.FirstOrDefault(s => s.Main) ?? screens.FirstOrDefault();
        return one == null ? [] : [one];
    }

    /// <summary>Where a window goes when it moves to another screen: the same place in proportion, and never larger than that screen.</summary>
    public static Box Carry(Box window, Box from, Box to)
    {
        int width = Math.Min(window.Width, to.Width), height = Math.Min(window.Height, to.Height);
        return new(to.X + Along(window.X - from.X, from.Width - window.Width, to.Width - width), to.Y + Along(window.Y - from.Y, from.Height - window.Height, to.Height - height), width, height);

        static int Along(int at, int room, int newRoom) => room <= 0 ? 0 : (int)Math.Round(Math.Clamp((double)at / room, 0, 1) * newRoom);
    }
}
