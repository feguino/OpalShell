using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OpalShell.Platform;

namespace OpalShell.SettingsUI;

/// <summary>A list of the fonts on this PC, each in its own letters.</summary>
sealed partial class FontWindow : Window
{
    sealed record Entry(string Name, FontFamily Family) { public override string ToString() => Name; } // what a screen reader says

    List<Entry> all = [];

    FontWindow(Window owner, string? current)
    {
        InitializeComponent();
        (Owner, FontFamily, FlowDirection) = (owner, owner.FontFamily, owner.FlowDirection);
        SourceInitialized += (_, _) => Look.Dress(this);
        Loaded += async (_, _) =>
        {
            SearchBox.Focus();
            all = await Task.Run(List); // reads every font file
            Show(current);
        };
    }

    /// <returns>The name of a font family, or null.</returns>
    public static string? Choose(Window owner, string? current)
    {
        var window = new FontWindow(owner, current);
        return window.ShowDialog() == true ? (window.Fonts.SelectedItem as Entry)?.Name : null;
    }

    /// <summary>Only those that can write words, and that the Dock can use too.</summary>
    static List<Entry> List() => [.. System.Windows.Media.Fonts.SystemFontFamilies.Where(f => HasLetters(f) && TextFont.Exists(f.Source))
        .Select(f => new Entry(f.Source, f)).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)];

    static bool HasLetters(FontFamily family)
    {
        try
        {
            return family.GetTypefaces().FirstOrDefault() is { } face && face.TryGetGlyphTypeface(out GlyphTypeface glyphs) && !glyphs.Symbol && "Aaz09".All(c => glyphs.CharacterToGlyphMap.ContainsKey(c));
        }
        catch (Exception ex) when (ex is IOException or FormatException or UnauthorizedAccessException or COMException) { return false; } // a damaged file is not offered
    }

    void Show(string? selected)
    {
        List<Entry> found = [.. all.Where(f => f.Name.Contains(SearchBox.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))];
        Fonts.ItemsSource = found;
        Fonts.SelectedItem = found.Find(f => f.Name.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? (SearchBox.Text.Trim() == "" ? null : found.FirstOrDefault());
        if (Fonts.SelectedItem != null) Fonts.ScrollIntoView(Fonts.SelectedItem);
        Nothing.Visibility = all.Count > 0 && found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Searched(object sender, TextChangedEventArgs e) => Show((Fonts.SelectedItem as Entry)?.Name);

    /// <summary>The arrows move through the list while typing.</summary>
    void SearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Down or Key.Up) || Fonts.Items.Count == 0) return;
        Fonts.SelectedIndex = Math.Clamp(Fonts.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Fonts.Items.Count - 1);
        Fonts.ScrollIntoView(Fonts.SelectedItem);
        e.Handled = true;
    }

    void Selected(object sender, SelectionChangedEventArgs e) => ChooseButton.IsEnabled = Fonts.SelectedItem != null;
    void ChooseClicked(object sender, RoutedEventArgs e) => DialogResult = true;

    void DoubleClicked(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Fonts, (DependencyObject)e.OriginalSource) is ListBoxItem) DialogResult = true; // not the scroll bar
    }
}
