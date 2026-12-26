using System.IO;
using System.Windows;
using System.Windows.Controls;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.SettingsUI;

/// <summary>
/// Changes the settings file and tells the Dock, which runs in another process. The window has a process of its own, so the
/// Dock never loads WPF.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    public const string WindowTitle = "OpalShell Settings"; // the Dock finds the window by it

    readonly Preferences preferences;
    readonly Action changed;
    readonly Action<string> log;
    bool showing; // the controls are being filled in, not used

    SettingsWindow(Preferences preferences, bool hasIcons, Action changed, Action<string> log)
    {
        (this.preferences, this.changed, this.log) = (preferences, changed, log);
        InitializeComponent();
        Title = WindowTitle;
        if (!hasIcons) IconsBox.Visibility = Visibility.Collapsed;
        ShowCurrent();
        Activated += (_, _) => Try(Reload, tell: false); // the Dock's own menu may have changed something
    }

    /// <summary>Shows the window and returns when it is closed. Needs an STA thread.</summary>
    /// <param name="changed">Called after each change is saved.</param>
    public static void Run(Preferences preferences, bool hasIcons, Action changed, Action<string> log)
    {
        var app = new Application { ThemeMode = ThemeMode.System };
        app.Run(new SettingsWindow(preferences, hasIcons, changed, log));
    }

    void Reload()
    {
        preferences.Reload();
        ShowCurrent();
    }

    void ShowCurrent()
    {
        showing = true;
        try
        {
            IReadOnlyList<ThemeEntry> themes = preferences.Themes;
            ThemeBox.ItemsSource = themes;
            ThemeBox.SelectedIndex = themes.ToList().FindIndex(t => t.Id.Equals(preferences.ThemeId, StringComparison.OrdinalIgnoreCase));
            MatchBox.IsChecked = preferences.MatchWindows;
            IconsBox.IsChecked = preferences.IconSet;
            PreviewsBox.IsChecked = preferences.Previews;
            StartupBox.IsChecked = Startup.Enabled;
        }
        finally { showing = false; }
    }

    /// <summary>Makes one change to the settings as they are now, and shows the result.</summary>
    void Change(Action change)
    {
        if (showing) return;
        Try(() =>
        {
            preferences.Reload();
            change();
            changed();
        });
        Try(ShowCurrent);
    }

    /// <param name="tell">Show a message. Not when activated: closing the message would activate the window again.</param>
    void Try(Action action, bool tell = true)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log($"settings window: {ex.Message}");
            if (tell) MessageBox.Show(this, ex.Message, "OpalShell", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void ThemeChosen(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeBox.SelectedItem is ThemeEntry theme) Change(() => preferences.UseTheme(theme.Id));
    }

    void MatchChanged(object sender, RoutedEventArgs e) => Set(MatchBox, preferences.SetMatchWindows);
    void IconsChanged(object sender, RoutedEventArgs e) => Set(IconsBox, preferences.SetIconSet);
    void PreviewsChanged(object sender, RoutedEventArgs e) => Set(PreviewsBox, preferences.SetPreviews);
    void StartupChanged(object sender, RoutedEventArgs e) => Set(StartupBox, Startup.Set);

    void Set(CheckBox box, Action<bool> set)
    {
        bool on = box.IsChecked == true;
        Change(() => set(on));
    }
}
