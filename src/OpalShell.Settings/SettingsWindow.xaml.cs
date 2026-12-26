using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using OpalShell.Core;
using OpalShell.Platform;
using DockPosition = OpalShell.Core.DockPosition;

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
    readonly Action<Adjustable, double> tryOut;
    readonly Action<string> log;
    readonly List<(Adjustable Adjustable, Slider Slider)> sliders = [];
    readonly Dictionary<Adjustable, double> unsaved = [];
    readonly DispatcherTimer saving = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool showing; // the controls are being filled in, not used

    SettingsWindow(Preferences preferences, bool hasIcons, Action changed, Action<Adjustable, double> tryOut, Action<string> log)
    {
        (this.preferences, this.changed, this.tryOut, this.log) = (preferences, changed, tryOut, log);
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height; // scrolls if the screen is too small
        AddSlider(Adjustable.IconSize, "Icon size", 1, v => $"{v:0} px");
        AddSlider(Adjustable.Spacing, "Spacing", 1, v => $"{v:0} px");
        AddSlider(Adjustable.Magnification, "Magnification", 0.05, v => v == 1 ? "Off" : $"{v * 100:0}%");
        AddSlider(Adjustable.AnimationMs, "Animation time", 10, v => $"{v:0} ms");
        saving.Tick += (_, _) => Try(SaveSliders);
        Closing += (_, _) => Try(SaveSliders);
        Title = WindowTitle;
        if (!hasIcons) IconsBox.Visibility = Visibility.Collapsed;
        ShowCurrent();
        Activated += (_, _) => Try(Reload, tell: false); // the Dock's own menu may have changed something
    }

    /// <summary>Shows the window and returns when it is closed. Needs an STA thread.</summary>
    /// <param name="changed">Called after each change is saved.</param>
    /// <param name="tryOut">Called while a slider moves, before anything is saved.</param>
    public static void Run(Preferences preferences, bool hasIcons, Action changed, Action<Adjustable, double> tryOut, Action<string> log)
    {
        var app = new Application { ThemeMode = ThemeMode.System };
        app.Run(new SettingsWindow(preferences, hasIcons, changed, tryOut, log));
    }

    // ---------- sliders ----------

    void AddSlider(Adjustable measure, string name, double step, Func<double, string> show)
    {
        var (min, max) = Theme.Range(measure);
        var slider = new Slider { Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step, LargeChange = step * 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(slider, name);
        var value = new TextBlock { Width = 56, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = name, Width = 120, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, e) =>
        {
            value.Text = show(e.NewValue);
            if (showing) return;
            unsaved[measure] = e.NewValue;
            ResetButton.IsEnabled = true;
            tryOut(measure, e.NewValue);
            saving.Stop(); // saved once the slider has been still for a moment
            saving.Start();
        };
        value.Text = show(slider.Value);
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        System.Windows.Controls.DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(value);
        row.Children.Add(slider);
        Sliders.Children.Add(row);
        sliders.Add((measure, slider));
    }

    void SaveSliders()
    {
        saving.Stop();
        if (unsaved.Count == 0) return;
        preferences.Reload();
        Adjustments all = preferences.Adjustments;
        foreach (var (measure, value) in unsaved) all = all.With(measure, value);
        unsaved.Clear();
        preferences.SetAdjustments(all);
        changed();
    }

    void ResetClicked(object sender, RoutedEventArgs e)
    {
        unsaved.Clear();
        Change(() => preferences.SetAdjustments(new()));
    }

    // ---------- everything else ----------

    void Reload()
    {
        SaveSliders();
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
            PositionBox.SelectedIndex = (int)preferences.Position; // listed in the same order
            ShowScreens();
            ShortcutBox.Text = preferences.Shortcut?.ToString() ?? "Off";
            ShortcutNote.Text = "Select the box and press a combination such as Ctrl+Alt+D. Backspace turns it off.";
            LauncherBox.Text = preferences.LauncherShortcut?.ToString() ?? "Off";
            LauncherNote.Text = "Shows all your apps. Ctrl+Alt+A is a good choice. For a button, right-click the Dock and choose Add to Dock > App launcher.";
            HideBox.IsChecked = preferences.AutoHide;
            TaskbarBox.IsChecked = preferences.HideTaskbar;
            PreviewsBox.IsChecked = preferences.Previews;
            BadgesBox.IsChecked = preferences.Badges;
            StartupBox.IsChecked = Startup.Enabled;
            foreach (var (measure, slider) in sliders) slider.Value = preferences.Theme.Get(measure);
            ResetButton.IsEnabled = preferences.Adjustments.Any;
        }
        finally { showing = false; }
    }

    sealed record ScreenEntry(string Id, string Name) { public override string ToString() => Name; } // read out by screen readers

    void ShowScreens()
    {
        IReadOnlyList<Core.Screen> screens = Screens.List();
        List<ScreenEntry> entries = [new(Core.Screen.MainScreen, "Main screen"), new(Core.Screen.AllScreens, "All screens"), .. screens.Select(s => new ScreenEntry(s.Id, s.Name))];
        int chosen = entries.FindIndex(e => e.Id.Equals(preferences.Screen, StringComparison.OrdinalIgnoreCase));
        if (chosen < 0)
        {
            chosen = entries.Count;
            entries.Add(new(preferences.Screen, "Screen not connected"));
        }
        ScreenBox.ItemsSource = entries;
        ScreenBox.SelectedIndex = chosen;
        ScreenRow.Visibility = screens.Count > 1 || chosen > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ScreenChosen(object sender, SelectionChangedEventArgs e)
    {
        if (ScreenBox.SelectedItem is ScreenEntry screen) Change(() => preferences.SetScreen(screen.Id));
    }

    /// <summary>Makes one change to the settings as they are now, and shows the result.</summary>
    void Change(Action change)
    {
        if (showing) return;
        Try(() =>
        {
            SaveSliders();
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

    void PositionChosen(object sender, SelectionChangedEventArgs e)
    {
        var position = (DockPosition)PositionBox.SelectedIndex;
        if (Enum.IsDefined(position)) Change(() => preferences.SetPosition(position));
    }

    void ShortcutPressed(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key; // System: Alt is held
        if (key is Key.Tab or Key.Escape || (key == Key.F4 && Keyboard.Modifiers == ModifierKeys.Alt)) return; // these keep their meaning
        e.Handled = true;
        bool launcher = sender == LauncherBox;
        Action<Shortcut?> set = launcher ? preferences.SetLauncherShortcut : preferences.SetShortcut;
        if (key is Key.Back or Key.Delete) { Change(() => set(null)); return; }
        var held = (ShortcutKeys)(int)Keyboard.Modifiers; // both have Windows' values
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) held |= ShortcutKeys.Win;
        var pressed = new Shortcut(held, KeyInterop.VirtualKeyFromKey(key));
        if (!pressed.Usable || pressed == (launcher ? preferences.LauncherShortcut : preferences.Shortcut)) return; // perhaps not finished yet
        if (!Hotkey.IsFree(pressed)) { (launcher ? LauncherNote : ShortcutNote).Text = $"{pressed} is already used by Windows or another app."; return; }
        Change(() => set(pressed));
    }

    void MatchChanged(object sender, RoutedEventArgs e) => Set(MatchBox, preferences.SetMatchWindows);
    void IconsChanged(object sender, RoutedEventArgs e) => Set(IconsBox, preferences.SetIconSet);
    void HideChanged(object sender, RoutedEventArgs e) => Set(HideBox, preferences.SetAutoHide);
    void TaskbarChanged(object sender, RoutedEventArgs e) => Set(TaskbarBox, preferences.SetHideTaskbar);
    void PreviewsChanged(object sender, RoutedEventArgs e) => Set(PreviewsBox, preferences.SetPreviews);
    void BadgesChanged(object sender, RoutedEventArgs e) => Set(BadgesBox, preferences.SetBadges);
    void StartupChanged(object sender, RoutedEventArgs e) => Set(StartupBox, Startup.Set);

    void Set(CheckBox box, Action<bool> set)
    {
        bool on = box.IsChecked == true;
        Change(() => set(on));
    }
}
