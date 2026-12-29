using System.Collections;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.SettingsUI;

/// <summary>
/// Gives OpalShell's own windows the colors of its theme. The controls stay WPF's: only the brushes they are drawn with are
/// changed, each for the theme's color with the same job. A Windows contrast theme goes before all of it.
/// </summary>
static class Look
{
    static string? used;
    static Brush? back;
    static Color caption, title;
    static bool dark;
    static readonly List<object> changed = [];

    /// <summary>Takes the theme's colors for every window, also those that open later through Dress.</summary>
    public static void Use(Theme theme)
    {
        bool contrast = HighContrast.Colours != null;
        string wanted = contrast ? "" : theme.ToJson();
        if (wanted == used) return;
        used = wanted;
        ResourceDictionary own = Application.Current.Resources;
        foreach (object key in changed) own.Remove(key);
        changed.Clear();
        ThemeMode mode = contrast ? ThemeMode.System : theme.IsDark ? ThemeMode.Dark : ThemeMode.Light;
        if (Application.Current.ThemeMode != mode) Application.Current.ThemeMode = mode;
        back = null;
        Mark(contrast ? SystemColors.HighlightBrush : Gradient(theme.Mark.Select(Solid).ToList(), down: true));
        if (!contrast)
        {
            List<Color> surface = theme.Panel.Select(Solid).ToList();
            (dark, caption, title) = (theme.IsDark, surface[0], Solid(theme.Label));
            back = Gradient(surface, theme.Vertical);
            List<(string Key, Brush Brush)> all = Brushes(own).ToList();
            var accents = all.Where(b => b.Key.StartsWith("AccentFillColor", StringComparison.Ordinal) && !b.Key.Contains("Disabled")).Select(b => b.Brush).OfType<SolidColorBrush>().Select(b => b.Color with { A = 255 }).ToHashSet();
            var paint = new Paint(theme, Middle(surface), accents);
            foreach (var (key, brush) in all)
                if (paint.Of(key, brush) is { } other) { own[key] = other; changed.Add(key); }
        }
        foreach (Window window in Application.Current.Windows) Dress(window);
    }

    /// <summary>The brush of the line beside what is selected.</summary>
    static void Mark(Brush brush)
    {
        Application.Current.Resources["GlintBrush"] = brush;
        changed.Add("GlintBrush");
    }

    /// <summary>The background and the title bar of a window. Again once it has a handle, if it has none yet.</summary>
    public static void Dress(Window window)
    {
        if (back == null) window.ClearValue(System.Windows.Controls.Control.BackgroundProperty); else window.Background = back;
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        const int standard = -1; // DWMWA_COLOR_DEFAULT
        if (back != null) Set(20, dark ? 1 : 0); // DWMWA_USE_IMMERSIVE_DARK_MODE
        Set(35, back == null ? standard : Ref(caption)); // DWMWA_CAPTION_COLOR
        Set(36, back == null ? standard : Ref(title)); // DWMWA_TEXT_COLOR

        void Set(int what, int value) => _ = Native.DwmSetWindowAttribute(handle, what, value, 4); // Windows 10 doesn't know the last two
        static int Ref(Color c) => c.R | c.G << 8 | c.B << 16;
    }

    /// <summary>Every brush of WPF's own look, the one in use for each name.</summary>
    static IEnumerable<(string Key, Brush Brush)> Brushes(ResourceDictionary all)
    {
        var seen = new HashSet<string>();
        return Inside(all);

        IEnumerable<(string, Brush)> Inside(ResourceDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
                if (entry is { Key: string key, Value: Brush brush } && seen.Add(key)) yield return (key, brush);
            foreach (ResourceDictionary part in dictionary.MergedDictionaries.Reverse())
                foreach (var found in Inside(part)) yield return found;
        }
    }

    /// <param name="accents">Windows' own, which some brushes have under another name.</param>
    sealed class Paint(Theme theme, Color surface, HashSet<Color> accents)
    {
        public Brush? Of(string key, Brush brush)
        {
            if (key.StartsWith("SystemColor", StringComparison.Ordinal)) return null;
            Brush other;
            if (brush is SolidColorBrush solid) other = new SolidColorBrush(Of(key, solid.Color)) { Opacity = solid.Opacity };
            else if (brush is LinearGradientBrush)
            {
                var many = (LinearGradientBrush)brush.Clone();
                foreach (GradientStop stop in many.GradientStops) stop.Color = Of(key, stop.Color);
                other = many;
            }
            else return null;
            other.Freeze();
            return other;
        }

        Color Of(string key, Color c)
        {
            int most = Math.Max(c.R, Math.Max(c.G, c.B)), least = Math.Min(c.R, Math.Min(c.G, c.B));
            bool grey = most - least < 12;
            if (key.Contains("OnAccent") || key.StartsWith("AccentButtonForeground", StringComparison.Ordinal)) return key.Contains("Disabled") ? c : Solid(theme.OnAccent) with { A = c.A };
            if (key.Contains("Accent") && !key.Contains("Disabled") || !grey && accents.Contains(c with { A = 255 })) return Solid(theme.ActiveIndicator) with { A = c.A };
            if (!grey || c.A == 0) return c; // red for a mistake keeps its meaning
            bool text = most > 128 == theme.IsDark; // or another strong color: white in the dark, black in the light
            if (c.A < 255 && text || key.StartsWith("TextFill", StringComparison.Ordinal)) return Solid(theme.Label) with { A = c.A };
            if (c.A < 255) return c; // a shadow, or a light surface
            // A solid surface: as much lighter than the window as it was.
            double by = theme.IsDark ? (most - 0x20) / 255.0 : (most - 0xF3) / 12.0;
            return Mix(surface, theme.IsDark ? Solid(theme.Label) : Colors.White, Math.Clamp(by, 0, 1));
        }
    }

    static Color Solid(Argb c) => Color.FromRgb(c.R, c.G, c.B);
    static Color Mix(Color a, Color b, double part) => Color.FromRgb((byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));
    static Color Middle(List<Color> all) => Color.FromRgb((byte)all.Average(c => c.R), (byte)all.Average(c => c.G), (byte)all.Average(c => c.B));

    static LinearGradientBrush Gradient(List<Color> colours, bool down)
    {
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = down ? new(0, 1) : new(1, 0) };
        for (int i = 0; i < colours.Count; i++) brush.GradientStops.Add(new(colours[i], colours.Count == 1 ? 0 : i / (colours.Count - 1.0)));
        brush.Freeze();
        return brush;
    }
}
