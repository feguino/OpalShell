using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    /// <summary>The Dock finds the window by it.</summary>
    public const string Mark = "OpalShell.Settings";
    /// <summary>A message for the open window: show what is pinned to the taskbar.</summary>
    public const uint TaskbarPinsMessage = Native.WM_APP + 1;

    readonly Preferences preferences;
    readonly LanguageStore languages;
    readonly IconPackStore packs;
    string language; // the choice that is in use
    readonly Action changed;
    readonly Action<Adjustable, double> tryOut;
    readonly Action quit;
    readonly Action<string> log;
    readonly List<(Slider Slider, Func<double> Saved, Action Show)> sliders = [];
    readonly Dictionary<Adjustable, double> unsaved = [];
    LauncherLook? unsavedLook;
    (int Show, int Hide)? unsavedDelays;
    string? unsavedFormat;
    readonly DispatcherTimer saving = new() { Interval = TimeSpan.FromMilliseconds(400) };
    bool showing; // the controls are being filled in, not used

    SettingsWindow(Preferences preferences, LanguageStore languages, IconPackStore packs, bool menuBar, bool widgets, bool update, bool taskbarPins, Action changed, Action<Adjustable, double> tryOut, Action quit, Action<string> log)
    {
        (this.preferences, this.languages, this.packs, language, this.changed, this.tryOut, this.quit, this.log) = (preferences, languages, packs, preferences.Language, changed, tryOut, quit, log);
        InitializeComponent();
        Loaded += (_, _) =>
        {
            FitScreen();
            (Pages.SelectedItem as UIElement)?.Focus();
        };
        AddSlider(Adjustable.Transparency, "settings.background.dock", 1, v => Words.Of("settings.unit.percent", $"{v:0}"));
        AddSlider(Adjustable.BarTransparency, "settings.background.bar", 1, v => Words.Of("settings.unit.percent", $"{v:0}"));
        AddSlider(Adjustable.IconSize, "settings.size.icon", 1, v => Words.Of("settings.unit.px", $"{v:0}"));
        AddSlider(Adjustable.Spacing, "settings.size.spacing", 1, v => Words.Of("settings.unit.px", $"{v:0}"));
        AddSlider(Adjustable.Magnification, "settings.size.magnification", 0.05, v => v == 1 ? Words.Of("off") : Words.Of("settings.unit.percent", $"{v * 100:0}"));
        AddSlider(Adjustable.AnimationMs, "settings.size.animation", 10, v => Words.Of("settings.unit.ms", $"{v:0}"));
        AddSlider(Adjustable.BarItemSize, "settings.bar.size.items", 1, v => Words.Of("settings.unit.px", $"{v:0}"));
        AddSlider(Adjustable.BarItemSpace, "settings.bar.size.space", 1, v => Words.Of("settings.unit.px", $"{v:0}"));
        AddSlider(LauncherSliders, "settings.launcher.columns", (LauncherLook.FewestColumns, LauncherLook.MostColumns), 1, v => $"{v:0}", () => preferences.LauncherLook.Columns,
            v => LookMoved(look => look with { Columns = (int)v }));
        AddSlider(LauncherSliders, "settings.launcher.space", (LauncherLook.LeastSpace, LauncherLook.MostSpace), 1, v => Words.Of("settings.unit.px", $"{v:0}"), () => preferences.LauncherLook.RowSpace,
            v => LookMoved(look => look with { RowSpace = (int)v }));
        AddSlider(DelaySliders, "settings.hide.show", (0, Settings.LongestDelay), 50, v => Words.Of("settings.unit.ms", $"{v:0}"), () => preferences.ShowDelay,
            v => unsavedDelays = (unsavedDelays ?? (0, preferences.HideDelay)) with { Show = (int)v });
        AddSlider(DelaySliders, "settings.hide.hide", (0, Settings.LongestDelay), 50, v => Words.Of("settings.unit.ms", $"{v:0}"), () => preferences.HideDelay,
            v => unsavedDelays = (unsavedDelays ?? (preferences.ShowDelay, 0)) with { Hide = (int)v });
        saving.Tick += (_, _) => Try(SaveSliders);
        Closing += (_, _) => Try(SaveSliders);
        SourceInitialized += (_, _) =>
        {
            WindowMark.Set(Handle, Mark);
            HwndSource.FromHwnd(Handle).AddHook((nint _, int message, nint _, nint _, ref bool _) =>
            {
                if (message == TaskbarPinsMessage && OwnedWindows.Count == 0) Dispatcher.BeginInvoke(ShowTaskbarPins);
                return 0;
            });
            Look.Dress(this);
        };
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.HighContrast)) Look.Use(this.preferences.Theme); };
        Turn();
        ShowCurrent();
        Pages.SelectedItem = menuBar ? BarTab : widgets ? WidgetsTab : taskbarPins ? DockTab : update ? AboutTab : GeneralTab;
        if (taskbarPins) ContentRendered += (_, _) => ShowTaskbarPins();
        if (widgets) ContentRendered += (_, _) => AgendaPart.BringIntoView(); // it comes from the agenda
        if (update) Loaded += async (_, _) => await LookForUpdate();
        Activated += (_, _) => Try(Reload, tell: false); // the Dock's own menu may have changed something
    }

    /// <summary>Shows the window and returns when it is closed. Needs an STA thread.</summary>
    /// <param name="menuBar">Start at the part about the menu bar.</param>
    /// <param name="widgets">Start at the calendars for the agenda.</param>
    /// <param name="update">Start by looking for a new version.</param>
    /// <param name="taskbarPins">Start by showing what is pinned to the taskbar.</param>
    /// <param name="changed">Called after each change is saved.</param>
    /// <param name="tryOut">Called while a slider moves, before anything is saved.</param>
    /// <param name="quit">Closes the Dock, which then closes this window.</param>
    public static void Run(Preferences preferences, LanguageStore languages, IconPackStore packs, bool menuBar, bool widgets, bool update, bool taskbarPins, Action changed, Action<Adjustable, double> tryOut, Action quit, Action<string> log)
    {
        var app = new Application { ThemeMode = ThemeMode.System };
        app.Run(new SettingsWindow(preferences, languages, packs, menuBar, widgets, update, taskbarPins, changed, tryOut, quit, log));
    }

    /// <summary>Keeps the title in view on a screen that is lower than the main one.</summary>
    void FitScreen()
    {
        if (ScreenHere is not { } screen) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY, room = screen.Work.Height / scale;
        Height = Math.Min(Height, room);
        Top = screen.Work.Y / scale + (room - Height) / 2;
    }

    /// <summary>The one with the middle of this window.</summary>
    Core.Screen? ScreenHere
    {
        get
        {
            Native.GetWindowRect(Handle, out RECT at);
            return Screens.List().FirstOrDefault(s => s.Area.Contains((at.Left + at.Right) / 2, (at.Top + at.Bottom) / 2));
        }
    }

    // ---------- pages ----------

    void PageChosen(object sender, SelectionChangedEventArgs e)
    {
        foreach (var (tab, page) in new[] { (GeneralTab, GeneralPage), (AppearanceTab, AppearancePage), (DockTab, DockPage), (BarTab, BarPage), (LauncherTab, LauncherPage), (WidgetsTab, WidgetsPage), (KeysTab, KeysPage), (AboutTab, AboutPage) })
        {
            page.Visibility = tab.IsSelected ? Visibility.Visible : Visibility.Collapsed;
            if (tab.IsSelected) PageTitle.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding { Source = tab, Path = new(AutomationProperties.NameProperty) });
        }
        StackPanel home = WidgetsTab.IsSelected ? WidgetWeather : BarWeather; // both pages need it, and it is there once
        if (WeatherPart.Parent != home)
        {
            ((Panel)WeatherPart.Parent).Children.Remove(WeatherPart);
            home.Children.Add(WeatherPart);
        }
        Scroller.ScrollToTop();
        if (AboutTab.IsSelected) Try(ShowAbout);
        if (!BarTab.IsSelected || looked) return;
        looked = true;
        Dispatcher.BeginInvoke(LookForHardware); // once the window runs: before that, it would go on in another thread
    }

    void ShowAbout()
    {
        Assembly program = typeof(Licences).Assembly; // all of OpalShell has the same version
        VersionText.Text = Words.Of("about.version", program.GetName().Version!.ToString(3));
        if (Logo.Source == null)
        {
            ProductName.Text = program.GetCustomAttribute<AssemblyProductAttribute>()?.Product;
            CopyrightText.Text = program.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright;
            using Stream icon = Application.GetResourceStream(new("/OpalShell.Settings;component/opalshell.ico", UriKind.Relative)).Stream;
            Logo.Source = BitmapDecoder.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth); // the largest of its sizes
        }
        int chosen = Math.Max(LicenceBox.SelectedIndex, 0);
        LicenceBox.ItemsSource = Licences.List(Path.Combine(AppContext.BaseDirectory, "licences")); // again each time, as a name follows the language
        LicenceBox.SelectedIndex = chosen;
        ShowUpdate();
    }

    void LicenceChosen(object sender, SelectionChangedEventArgs e)
    {
        if (LicenceBox.SelectedItem is not Licence licence) return;
        Try(() => LicenceText.Text = File.ReadAllText(licence.File).Trim());
        LicenceText.ScrollToHome();
    }

    // ---------- sliders ----------

    /// <summary>For a part of the theme.</summary>
    void AddSlider(Adjustable measure, string name, double step, Func<double, string> show)
    {
        var (list, reset) = GroupOf(measure);
        AddSlider(list, name, Theme.Range(measure), step, show, () => preferences.Theme.Get(measure), v =>
        {
            unsaved[measure] = v;
            reset.IsEnabled = true;
            tryOut(measure, v);
        });
    }

    void LookMoved(Func<LauncherLook, LauncherLook> change)
    {
        unsavedLook = change(unsavedLook ?? preferences.LauncherLook);
        LauncherResetButton.IsEnabled = true;
    }

    /// <param name="name">Of its text.</param>
    /// <param name="saved">The value to show when the settings have been read.</param>
    /// <param name="moved">Keeps a new value until it is saved.</param>
    void AddSlider(Panel list, string name, (double Min, double Max) range, double step, Func<double, string> show, Func<double> saved, Action<double> moved)
    {
        var (min, max) = range;
        var slider = new Slider { Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step, LargeChange = step * 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        slider.SetBinding(AutomationProperties.NameProperty, LiveWords.Bind(name));
        var value = new TextBlock { Margin = new(12, 0, 0, 0), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        label.SetBinding(TextBlock.TextProperty, LiveWords.Bind(name));
        slider.ValueChanged += (_, e) =>
        {
            value.Text = show(e.NewValue);
            if (showing) return;
            moved(e.NewValue);
            saving.Stop(); // saved once the slider has been still for a moment
            saving.Start();
        };
        value.Text = show(slider.Value);
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto, MinWidth = 120, SharedSizeGroup = "Names" }); // as wide as the longest, so the sliders start at the same place
        row.ColumnDefinitions.Add(new());
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto, MinWidth = 56, SharedSizeGroup = "Values" });
        foreach (UIElement part in new UIElement[] { label, slider, value })
        {
            Grid.SetColumn(part, row.Children.Count);
            row.Children.Add(part);
        }
        list.Children.Add(row);
        sliders.Add((slider, saved, () => value.Text = show(slider.Value)));
    }

    /// <summary>Where its slider is, and the button there that brings back the theme's values.</summary>
    (Panel List, Button Reset) GroupOf(Adjustable measure) => measure switch
    {
        Adjustable.Transparency or Adjustable.BarTransparency => (BackgroundSliders, BackgroundResetButton),
        Adjustable.BarItemSize or Adjustable.BarItemSpace => (BarSliders, BarResetButton),
        _ => (Sliders, ResetButton),
    };

    void SaveSliders()
    {
        saving.Stop();
        if (unsaved.Count == 0 && unsavedLook == null && unsavedDelays == null && unsavedFormat == null) return;
        preferences.Reload();
        if (unsavedDelays is { } delays) preferences.SetDelays(delays.Show, delays.Hide);
        if (unsavedFormat != null) preferences.SetDateFormat(unsavedFormat);
        (unsavedDelays, unsavedFormat) = (null, null);
        if (unsavedLook is { } look) preferences.SetLauncherLook(look);
        unsavedLook = null;
        if (unsaved.Count > 0)
        {
            Adjustments all = preferences.Adjustments;
            foreach (var (measure, value) in unsaved) all = all.With(measure, value);
            unsaved.Clear();
            preferences.SetAdjustments(all);
        }
        changed();
    }

    void ResetClicked(object sender, RoutedEventArgs e) => Reset(ResetButton, a => a.WithoutSizes());
    void BackgroundResetClicked(object sender, RoutedEventArgs e) => Reset(BackgroundResetButton, a => a.WithoutBackground());
    void BarResetClicked(object sender, RoutedEventArgs e) => Reset(BarResetButton, a => a.WithoutBarSizes());

    void Reset(Button button, Func<Adjustments, Adjustments> without)
    {
        foreach (Adjustable measure in unsaved.Keys.Where(m => GroupOf(m).Reset == button).ToList()) unsaved.Remove(measure);
        Change(() => preferences.SetAdjustments(without(preferences.Adjustments)));
    }

    void LauncherResetClicked(object sender, RoutedEventArgs e)
    {
        unsavedLook = null;
        Change(() => preferences.SetLauncherLook(new() { Names = preferences.LauncherLook.Names }));
    }

    void LauncherNamesChanged(object sender, RoutedEventArgs e) => Set(LauncherNamesBox, on => preferences.SetLauncherLook(preferences.LauncherLook with { Names = on }));

    void BlurChanged(object sender, RoutedEventArgs e) => Set(BlurBox, on => preferences.SetAdjustments(preferences.Adjustments with { Blur = on }));

    // ---------- font ----------

    sealed record FontEntry(AppFont Font, FontFamily Family) { public override string ToString() => Font.Name; } // read out by screen readers

    static readonly FontFamily windowsFont = new("Segoe UI Variable Text, Segoe UI");

    static FontFamily Family(AppFont font) => font.Family == null ? windowsFont
        : font.IsInstalled ? new($"{font.Family.Replace(",", ",,")}, {windowsFont.Source}")
        : new(new Uri(Path.Combine(AppContext.BaseDirectory, "fonts") + Path.DirectorySeparatorChar), $"./#{font.Family}, {windowsFont.Source}"); // the second one is for letters it doesn't have

    void ShowFont()
    {
        AppFont font = preferences.Font;
        if (font.IsInstalled && !TextFont.Exists(font.Family!)) font = AppFont.Find(AppFont.Default); // as the Dock does
        List<FontEntry> fonts = AppFont.All.Concat(font.IsInstalled ? [font] : []).Select(f => new FontEntry(f, Family(f))).ToList();
        FontBox.ItemsSource = fonts;
        FontBox.SelectedIndex = fonts.FindIndex(f => f.Font == font);
        FontFamily = fonts[FontBox.SelectedIndex].Family;
    }

    void FontChosen(object sender, SelectionChangedEventArgs e)
    {
        if (FontBox.SelectedItem is FontEntry chosen) Change(() => preferences.SetFont(chosen.Font));
    }

    void OtherFontClicked(object sender, RoutedEventArgs e) => Try(() =>
    {
        if (FontWindow.Choose(this, preferences.Font.Family) is { } family) Change(() => preferences.SetFont(AppFont.Installed(family)));
    });

    // ---------- everything else ----------

    void Reload()
    {
        SaveSliders();
        preferences.Reload();
        if (preferences.Language != language) UseLanguage();
        ShowCurrent();
    }

    // ---------- language ----------

    void UseLanguage()
    {
        language = preferences.Language;
        Words.Current = languages.Load(language);
        LiveWords.All.Refresh();
        foreach (var (_, _, show) in sliders) show();
        Turn();
    }

    void Turn() => FlowDirection = Words.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    void LanguageChosen(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedItem is LanguageEntry chosen) Change(() =>
        {
            preferences.SetLanguage(chosen.Id);
            UseLanguage();
        });
    }

    void ShowCurrent()
    {
        showing = true;
        try
        {
            List<LanguageEntry> choices = [new("", Words.Of("language.windows")), .. languages.List()];
            LanguageBox.ItemsSource = choices;
            LanguageBox.SelectedIndex = choices.FindIndex(l => l.Id.Equals(preferences.Language, StringComparison.OrdinalIgnoreCase));
            Look.Use(preferences.Theme);
            ShowThemes();
            ShowFont();
            ShowAccent();
            BlurBox.IsChecked = preferences.Theme.Blur;
            MatchBox.IsChecked = preferences.MatchWindows;
            UpdateBox.IsChecked = preferences.LookForUpdates;
            string pack = packs.InUse(preferences.IconPack);
            List<IconPackEntry> iconChoices = [new("", Words.Of("menu.icons.own")), .. packs.List()];
            IconsBox.ItemsSource = iconChoices;
            IconsBox.SelectedIndex = iconChoices.FindIndex(p => p.Id.Equals(pack, StringComparison.OrdinalIgnoreCase));
            PositionBox.ItemsSource = new[] { Words.Of("menu.position.bottom"), Words.Of("menu.position.left"), Words.Of("menu.position.right") };
            PositionBox.SelectedIndex = (int)preferences.Position; // listed in the same order
            ShowScreens(ScreenBox, ScreenRow, preferences.Screen);
            ShowBar();
            ShowWidgets();
            ShowAgenda();
            ShowKeys();
            LauncherNote.Text = Words.Of("settings.launcher.note", Words.Of("settings.keys"));
            HideBox.ItemsSource = WaysToHide;
            HideBox.SelectedIndex = (int)preferences.Hide; // listed in the same order
            DelaySliders.IsEnabled = preferences.Hide != HideWhen.Never || preferences.MenuBar && preferences.BarHide != HideWhen.Never;
            OnDesktopBox.IsEnabled = WithLauncherBox.IsEnabled = preferences.Hide != HideWhen.Never;
            OnDesktopBox.IsChecked = preferences.ShowOnDesktop;
            WithLauncherBox.IsChecked = preferences.ShowWithLauncher;
            TaskbarBox.IsChecked = preferences.HideTaskbar;
            PreviewsBox.IsChecked = preferences.Previews;
            BadgesBox.IsChecked = preferences.Badges;
            GenieBox.IsChecked = preferences.Genie;
            GenieKeysBox.IsChecked = preferences.GenieKeys;
            BinBox.IsChecked = preferences.Pins.Any(PinTarget.IsBin);
            LauncherButtonBox.IsChecked = preferences.Pins.Any(PinTarget.IsLauncher);
            StartupBox.IsChecked = Startup.Enabled;
            foreach (var (slider, saved, _) in sliders) slider.Value = saved();
            LauncherNamesBox.IsChecked = preferences.LauncherLook.Names;
            LauncherResetButton.IsEnabled = preferences.LauncherLook != new LauncherLook { Names = preferences.LauncherLook.Names };
            Adjustments own = preferences.Adjustments;
            ResetButton.IsEnabled = own != own.WithoutSizes();
            BackgroundResetButton.IsEnabled = own != own.WithoutBackground();
            BarResetButton.IsEnabled = own != own.WithoutBarSizes();
        }
        finally { showing = false; }
    }

    // ---------- themes ----------

    /// <summary>A theme in the list, with the colors for its picture.</summary>
    sealed record ThemeTile(string Id, string Name, string Look)
    {
        public Brush? Dock { get; init; }
        public Brush? Edge { get; init; }
        public Brush? Bar { get; init; }
        public override string ToString() => Name; // what a screen reader says
        public bool Equals(ThemeTile? other) => other != null && (Id, Name, Look) == (other.Id, other.Name, other.Look);
        public override int GetHashCode() => Id.GetHashCode();
    }

    void ShowThemes()
    {
        List<ThemeTile> tiles = preferences.Themes.Select(t => preferences.LoadTheme(t.Id) is { } theme ? new ThemeTile(t.Id, t.Name, theme.ToJson())
        {
            Dock = Colours(theme.Tint, theme.Vertical), Edge = Colours(theme.Border, theme.Vertical), Bar = Colours(theme.Bar, true),
        } : null).OfType<ThemeTile>().ToList();
        if (ThemeBox.ItemsSource is not List<ThemeTile> shown || !shown.SequenceEqual(tiles)) ThemeBox.ItemsSource = tiles; // only then: a new list loses the keyboard's place
        ThemeBox.SelectedIndex = tiles.FindIndex(t => t.Id.Equals(preferences.ThemeId, StringComparison.OrdinalIgnoreCase));
    }

    static LinearGradientBrush Colours(IReadOnlyList<Argb> colours, bool down)
    {
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = down ? new(0, 1) : new(1, 0) };
        for (int i = 0; i < colours.Count; i++) brush.GradientStops.Add(new(Color.FromArgb(colours[i].A, colours[i].R, colours[i].G, colours[i].B), colours.Count == 1 ? 0 : i / (colours.Count - 1.0)));
        brush.Freeze();
        return brush;
    }

    void ThemeChosen(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeBox.SelectedItem is ThemeTile theme) Change(() => preferences.UseTheme(theme.Id));
    }

    // ---------- accent color ----------

    string? ownAccent; // the last one, for when the user comes back to it

    void ShowAccent()
    {
        AccentBox.ItemsSource = new[] { Words.Of("settings.accent.theme"), Words.Of("settings.accent.windows"), Words.Of("settings.accent.own") };
        bool own = Accent.Color(preferences.Accent) != null;
        AccentBox.SelectedIndex = own ? 2 : preferences.Accent == Accent.FromWindows ? 1 : 0;
        AccentButton.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        if (own) ownAccent = preferences.Accent;
    }

    /// <summary>An own color is at first the one in use. The button changes it, so the arrow keys never open a dialog.</summary>
    void AccentChosen(object sender, SelectionChangedEventArgs e)
    {
        int chosen = AccentBox.SelectedIndex;
        if (chosen >= 0) Change(() => preferences.SetAccent(chosen switch { 0 => Accent.FromTheme, 1 => Accent.FromWindows, _ => ownAccent ?? Accent.Of(preferences.Theme.ActiveIndicator) }));
    }

    void AccentClicked(object sender, RoutedEventArgs e)
    {
        Argb? color = null;
        Try(() => color = Dialogs.Color(Handle, Accent.Color(preferences.Accent) ?? preferences.Theme.ActiveIndicator));
        if (color is { } chosen) Change(() => preferences.SetAccent(Accent.Of(chosen)));
    }

    // ---------- screens ----------

    sealed record ScreenEntry(string Id, string Name) { public override string ToString() => Name; } // read out by screen readers

    static void ShowScreens(ComboBox box, FrameworkElement row, string choice)
    {
        IReadOnlyList<Core.Screen> screens = Screens.List();
        List<ScreenEntry> entries = [new(Core.Screen.MainScreen, Words.Of("screen.main")), new(Core.Screen.AllScreens, Words.Of("screen.all")), .. screens.Select(s => new ScreenEntry(s.Id, s.Name))];
        int chosen = entries.FindIndex(e => e.Id.Equals(choice, StringComparison.OrdinalIgnoreCase));
        if (chosen < 0)
        {
            chosen = entries.Count;
            entries.Add(new(choice, Words.Of("screen.gone")));
        }
        box.ItemsSource = entries;
        box.SelectedIndex = chosen;
        row.Visibility = screens.Count > 1 || chosen > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ScreenChosen(object sender, SelectionChangedEventArgs e)
    {
        if (ScreenBox.SelectedItem is ScreenEntry screen) Change(() => preferences.SetScreen(screen.Id));
    }

    // ---------- menu bar ----------

    sealed record Hardware(bool Bluetooth, bool Brightness, bool Notices);
    Hardware? found; // null until it is known
    bool looked;

    /// <summary>Finds out what the bar has no use for on this PC. That is slow, so only once, and the list is there before it.</summary>
    async void LookForHardware()
    {
        try
        {
            found = await Task.Run(() =>
            {
                using var bluetooth = new Bluetooth();
                return new Hardware(bluetooth.Read().Available, Screens.List().Any(s => Brightness.Read(s, own: true) != null), Notices.CanRead());
            });
            ShowBarItems();
        }
        catch (Exception ex) { log($"settings window: {ex.Message}"); } // the list stays as it is
    }

    static string[] WaysToHide => [Words.Of("hide.never"), Words.Of("hide.overlapped"), Words.Of("hide.always")];

    void ShowBar()
    {
        BarHideBox.ItemsSource = WaysToHide;
        BarHideBox.SelectedIndex = (int)preferences.BarHide; // listed in the same order
        BarBox.IsChecked = preferences.MenuBar;
        BarOptions.IsEnabled = preferences.MenuBar;
        ShowScreens(BarScreenBox, BarScreenRow, preferences.BarScreen);
        ShowBarItems();
        ShowWeather();
        ShowClock();
    }

    /// <summary>A date format in the list, shown as the date it gives now. Null for the user's own.</summary>
    sealed record FormatEntry(string? Format, string Name) { public override string ToString() => Name; } // read out by screen readers
    bool ownFormat; // chosen here, also while it is the same as a ready-made one

    void ShowClock()
    {
        string format = preferences.DateFormat;
        ownFormat |= format != "" && !BarClock.Formats.Contains(format);
        List<FormatEntry> formats = [new("", Words.Of("language.windows")), .. BarClock.Formats.Select(f => new FormatEntry(f, Result(f))), new(null, Words.Of("settings.bar.format.custom"))];
        FormatBox.ItemsSource = formats;
        FormatBox.SelectedIndex = ownFormat ? formats.Count - 1 : formats.FindIndex(f => f.Format == format);
        OwnFormatRow.Visibility = ownFormat ? Visibility.Visible : Visibility.Collapsed;
        if (BarClock.Clean(OwnFormatBox.Text) != format) OwnFormatBox.Text = format; // otherwise it may still be being typed in
        FormatResult.Text = Result(format);
        FirstDayBox.ItemsSource = CalendarMonth.FirstDays.Select(d => d switch
        {
            DayOfWeek.Sunday => Words.Of("settings.bar.sunday"), DayOfWeek.Monday => Words.Of("settings.bar.monday"), DayOfWeek.Saturday => Words.Of("settings.bar.saturday"), _ => Words.Of("language.windows"),
        }).ToList();
        FirstDayBox.SelectedIndex = CalendarMonth.FirstDays.ToList().IndexOf(preferences.FirstDay);
    }

    static string Result(string format) => BarClock.Text(DateTime.Now, format, CultureInfo.CurrentCulture);

    void FormatChosen(object sender, SelectionChangedEventArgs e)
    {
        if (showing || FormatBox.SelectedItem is not FormatEntry chosen) return;
        Change(() =>
        {
            ownFormat = chosen.Format == null;
            if (chosen.Format != null || preferences.DateFormat == "") preferences.SetDateFormat(chosen.Format ?? BarClock.Example);
        });
    }

    void OwnFormatTyped(object sender, TextChangedEventArgs e)
    {
        if (showing) return;
        unsavedFormat = BarClock.Clean(OwnFormatBox.Text);
        FormatResult.Text = Result(unsavedFormat);
        saving.Stop(); // saved once nothing has been typed for a moment
        saving.Start();
    }

    void FirstDayChosen(object sender, SelectionChangedEventArgs e)
    {
        int chosen = FirstDayBox.SelectedIndex;
        if (chosen >= 0) Change(() => preferences.SetFirstDay(CalendarMonth.FirstDays[chosen]));
    }

    void ShowBarItems()
    {
        var had = (Keyboard.FocusedElement as FrameworkElement)?.Tag; // the list is made again, so the keyboard has to find its place
        BarItemList.Children.Clear();
        for (int i = 0; i < preferences.BarItems.Count; i++)
        {
            if (i > 0) BarItemList.Children.Add(new Border { Style = (Style)FindResource("Line") });
            var (item, on) = preferences.BarItems[i];
            BarItemList.Children.Add(ItemRow(item, on));
            if (item == BarItem.Island)
            {
                AddPart(Words.Of(found is { Notices: false } ? "settings.bar.notices.denied" : "settings.bar.notices"), "notices", on, preferences.BarNotices, preferences.SetBarNotices);
                AddPart(Words.Of("settings.bar.devices"), "devices", on, preferences.BarDevices, preferences.SetBarDevices);
                AddPart(Words.Of("settings.bar.capture"), "capture", on, preferences.BarCapture, preferences.SetBarCapture);
                AddPart(Words.Of("settings.bar.lyrics"), "lyrics", on, preferences.BarLyrics, preferences.SetBarLyrics);
            }
        }
        if (had is not (BarItem or "notices" or "devices" or "capture" or "lyrics")) return;
        BarItemList.Children.OfType<DockPanel>().SelectMany(r => r.Children.OfType<Control>()).FirstOrDefault(c => had.Equals(c.Tag))?.Focus();
    }

    /// <summary>A choice that belongs to the item above it.</summary>
    void AddPart(string name, object tag, bool enabled, bool on, Action<bool> set)
    {
        var box = new CheckBox { Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap }, IsChecked = on, IsEnabled = enabled, Tag = tag, Padding = new(0, 5, 8, 5) };
        AutomationProperties.SetName(box, name);
        box.Checked += Changed;
        box.Unchecked += Changed;
        void Changed(object _, RoutedEventArgs e)
        {
            bool now = box.IsChecked == true;
            Change(() => set(now));
        }
        var row = new DockPanel { Margin = new Thickness(42, 0, 14, 5) };
        row.Children.Add(box);
        BarItemList.Children.Add(row);
    }

    DockPanel ItemRow(BarItem item, bool on)
    {
        string name = item switch
        {
            BarItem.App => Words.Of("settings.bar.app"), BarItem.Island => Words.Of("settings.bar.island"), BarItem.Tray => Words.Of("settings.bar.tray"), BarItem.Processor => Words.Of("panel.processor"), BarItem.Memory => Words.Of("panel.memory"), BarItem.Drive => Words.Of("panel.drive"),
            BarItem.Download => Words.Of("settings.bar.download"), BarItem.Upload => Words.Of("settings.bar.upload"), BarItem.Weather => Words.Of("settings.bar.weather"), BarItem.Keyboard => Words.Of("settings.bar.keyboard"),
            BarItem.Bluetooth => Words.Of("settings.bar.bluetooth"), BarItem.Network => Words.Of("settings.bar.network"), BarItem.Sound => Words.Of("settings.bar.sound"), BarItem.Brightness => Words.Of("settings.bar.brightness"),
            BarItem.Battery => Words.Of("settings.bar.battery"), _ => Words.Of("settings.bar.clock"),
        };
        string shown = item switch
        {
            BarItem.Keyboard when Keyboards.Handles().Length < 2 => Words.Of("settings.bar.keyboard.none"),
            BarItem.Weather when preferences.WeatherPlace == null => Words.Of("settings.bar.weather.none"),
            BarItem.Bluetooth when found is { Bluetooth: false } => Words.Of("settings.bar.bluetooth.none"),
            BarItem.Brightness when found is { Brightness: false } => Words.Of("settings.bar.brightness.none"),
            _ => name,
        };
        var row = new DockPanel { Margin = new Thickness(14, 5, 14, 5) };
        var box = new CheckBox { Content = new TextBlock { Text = shown, TextWrapping = TextWrapping.Wrap }, IsChecked = on, Tag = item, Padding = new(0, 5, 8, 5), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, shown);
        box.Checked += Changed; // not Click, which a screen reader does not raise
        box.Unchecked += Changed;
        void Changed(object _, RoutedEventArgs e)
        {
            bool now = box.IsChecked == true;
            Change(() => preferences.SetBarItems(BarItems.Set(preferences.BarItems, item, now)));
        }
        row.Children.Add(box);
        return row;
    }

    // ---------- weather ----------

    int searches; // so that only the last one is shown

    void ShowWeather()
    {
        WidgetWeather.Visibility = preferences.Cards.Any(c => c.Kind == CardKind.Weather) ? Visibility.Visible : Visibility.Collapsed;
        if (PlaceList.Children.Count == 0) PlaceResult.Text = preferences.WeatherPlace is { } place ? Words.Of("settings.weather.now", place.FullName) : Words.Of("settings.weather.empty");
        DegreesBox.ItemsSource = new[] { Words.Of("language.windows"), Words.Of("settings.weather.celsius"), Words.Of("settings.weather.fahrenheit") };
        DegreesBox.SelectedIndex = preferences.Fahrenheit switch { null => 0, false => 1, true => 2 };
    }

    void DegreesChosen(object sender, SelectionChangedEventArgs e)
    {
        int chosen = DegreesBox.SelectedIndex;
        if (chosen >= 0) Change(() => preferences.SetFahrenheit(chosen switch { 1 => false, 2 => true, _ => null }));
    }

    void PlaceTyped(object sender, TextChangedEventArgs e) => PlaceButton.IsEnabled = PlaceBox.Text.Trim().Length > 1; // the service finds nothing for one letter

    void PlaceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !PlaceButton.IsEnabled) return;
        e.Handled = true;
        FindPlaceClicked(sender, e);
    }

    /// <summary>Asks the service for places with the name, only when the user wants it to.</summary>
    async void FindPlaceClicked(object sender, RoutedEventArgs e)
    {
        int mine = ++searches;
        PlaceList.Children.Clear();
        PlaceResult.Text = Words.Of("settings.weather.finding");
        IReadOnlyList<WeatherPlace>? all = null;
        try
        {
            using var service = new OpenMeteo();
            all = await service.Search(PlaceBox.Text, Words.Current.Id);
        }
        catch (Exception ex) when (OpenMeteo.IsExpected(ex)) { log($"settings window: weather: {OpenMeteo.Describe(ex)}"); }
        if (mine != searches) return;
        PlaceResult.Text = Words.Of(all == null ? "settings.weather.failed" : all.Count == 0 ? "settings.weather.nothing" : "settings.weather.choose");
        foreach (WeatherPlace place in all ?? [])
        {
            var button = new Button { Content = new TextBlock { Text = place.FullName, TextWrapping = TextWrapping.Wrap }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 6) };
            AutomationProperties.SetName(button, place.FullName);
            button.Click += (_, _) =>
            {
                PlaceList.Children.Clear();
                PlaceBox.Clear();
                PlaceBox.Focus();
                Change(() => preferences.SetWeatherPlace(place, bar: !WidgetsTab.IsSelected));
            };
            PlaceList.Children.Add(button);
        }
    }

    void BarScreenChosen(object sender, SelectionChangedEventArgs e)
    {
        if (BarScreenBox.SelectedItem is ScreenEntry screen) Change(() => preferences.SetBarScreen(screen.Id));
    }

    void BarHideChosen(object sender, SelectionChangedEventArgs e)
    {
        var when = (HideWhen)BarHideBox.SelectedIndex;
        if (Enum.IsDefined(when)) Change(() => preferences.SetBarHide(when));
    }

    void BarChanged(object sender, RoutedEventArgs e) => Set(BarBox, preferences.SetMenuBar);

    // ---------- changes ----------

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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"settings window: {ex.Message}");
            if (tell) MessageBox.Show(this, ex.Message, "OpalShell", MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK, Words.RightToLeft ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
        }
    }

    void IconsChosen(object sender, SelectionChangedEventArgs e)
    {
        if (IconsBox.SelectedItem is IconPackEntry pack) Change(() => preferences.SetIconPack(pack.Id));
    }

    void NewPackClicked(object sender, RoutedEventArgs e)
    {
        Try(() => Launcher.Open(packs.Create(preferences.Pins)));
        Try(ShowCurrent);
    }

    void IconFolderClicked(object sender, RoutedEventArgs e) => Try(() => Launcher.Open(Directory.CreateDirectory(packs.UserFolder).FullName));

    // ---------- pins, profiles and quitting ----------

    nint Handle => new WindowInteropHelper(this).Handle;

    void Pin(Func<string?> choose)
    {
        string? target = null;
        Try(() => target = choose());
        if (target != null) Change(() => { if (!preferences.Pins.Contains(target, StringComparer.OrdinalIgnoreCase)) preferences.SavePins([.. preferences.Pins, target]); });
    }

    void AddFileClicked(object sender, RoutedEventArgs e) => Pin(() => Dialogs.OpenFile(Handle, Words.Of("dialog.file")));
    void AddFolderClicked(object sender, RoutedEventArgs e) => Pin(() => Dialogs.OpenFolder(Handle, Words.Of("dialog.folder")));
    void AddLinkClicked(object sender, RoutedEventArgs e) => Pin(() => PinTarget.FindLink(OpalShell.Platform.Clipboard.Text(Handle)) ?? throw new IOException(Words.Of("error.link")));

    void AddTaskbarClicked(object sender, RoutedEventArgs e) => ShowTaskbarPins();

    void ShowTaskbarPins()
    {
        DockTab.IsSelected = true;
        string copies = Path.Combine(preferences.Folder, "shortcuts");
        IReadOnlyList<TaskbarPin> chosen = TaskbarPinsWindow.Choose(this, preferences.Pins, copies, log);
        if (chosen.Count == 0) return;
        Change(() =>
        {
            List<string> pins = [.. preferences.Pins, .. chosen.Select(p => TaskbarPinList.Keep(p, copies))];
            preferences.SavePins([.. pins.Distinct(StringComparer.OrdinalIgnoreCase)]);
        });
    }

    void BinChanged(object sender, RoutedEventArgs e) => Set(BinBox, on => SetPinned(PinTarget.RecycleBin, PinTarget.IsBin, on));
    void LauncherButtonChanged(object sender, RoutedEventArgs e) => Set(LauncherButtonBox, on => SetPinned(PinTarget.Launcher, PinTarget.IsLauncher, on));

    void SetPinned(string target, Func<string, bool> same, bool on)
    {
        List<string> others = preferences.Pins.Where(p => !same(p)).ToList();
        if (on != preferences.Pins.Any(same)) preferences.SavePins(on ? [.. others, target] : others);
    }

    void ExportClicked(object sender, RoutedEventArgs e) => Try(() =>
    {
        SaveSliders();
        preferences.Reload();
        ProfileFiles.Export(Handle, preferences);
    });

    void ImportClicked(object sender, RoutedEventArgs e)
    {
        Try(() =>
        {
            SaveSliders();
            preferences.Reload();
            if (ProfileFiles.Import(Handle, preferences, log)) changed();
        });
        Try(ShowCurrent);
    }

    void QuitClicked(object sender, RoutedEventArgs e)
    {
        Try(SaveSliders);
        quit();
        Close();
    }

    // ---------- the others ----------

    void PositionChosen(object sender, SelectionChangedEventArgs e)
    {
        var position = (DockPosition)PositionBox.SelectedIndex;
        if (Enum.IsDefined(position)) Change(() => preferences.SetPosition(position));
    }

    void HideChosen(object sender, SelectionChangedEventArgs e)
    {
        var when = (HideWhen)HideBox.SelectedIndex;
        if (Enum.IsDefined(when)) Change(() => preferences.SetHide(when));
    }

    // ---------- desktop widgets ----------

    /// <summary>What can be changed of a widget in the list.</summary>
    sealed record WidgetRow(CardKind Kind, TextBlock Where, ComboBox Size, CheckBox? Seconds, Button Remove);
    readonly List<WidgetRow> widgetRows = []; // in the order of the settings
    Language? widgetLanguage; // of the texts in the lists

    void ShowWidgets()
    {
        WidgetsBox.IsChecked = preferences.Widgets;
        WidgetsNote.Text = preferences.WidgetShortcut is { } keys ? Words.Of("settings.widgets.show.keys", keys.Text) : Words.Of("settings.widgets.show.note");
        IReadOnlyList<Card> cards = preferences.Cards;
        if (widgetLanguage != Words.Current)
        {
            widgetLanguage = Words.Current;
            WidgetKinds.Children.Clear();
            foreach (CardKind kind in Enum.GetValues<CardKind>()) AddRow(WidgetKinds, KindRow(kind));
            widgetRows.Clear();
        }
        // Rows are only made again if they are for other widgets: a new one loses the keyboard's place.
        if (widgetRows.Count == 0 || !widgetRows.Select(r => r.Kind).SequenceEqual(cards.Select(c => c.Kind)))
        {
            widgetRows.Clear();
            WidgetList.Children.Clear();
            foreach (Card card in cards) AddRow(WidgetList, CardRow(card.Kind, widgetRows.Count));
        }
        NoWidgets.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        IReadOnlyList<Core.Screen> screens = Screens.List();
        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];
            string corner = card.Corner switch
            {
                CardCorner.TopLeft => Words.Of("settings.widgets.topLeft"), CardCorner.TopRight => Words.Of("settings.widgets.topRight"),
                CardCorner.BottomLeft => Words.Of("settings.widgets.bottomLeft"), _ => Words.Of("settings.widgets.bottomRight"),
            };
            string where = screens.FirstOrDefault(s => s.Id == card.Screen) is not { } screen ? Words.Of("screen.gone") : screens.Count > 1 ? $"{corner} \u00B7 {screen.Name}" : corner;
            WidgetRow row = widgetRows[i];
            row.Where.Text = where;
            row.Size.SelectedIndex = Card.SizesOf(card.Kind).ToList().IndexOf(card.Size);
            if (row.Seconds != null) row.Seconds.IsChecked = card.Seconds;
            foreach (Control part in new Control?[] { row.Size, row.Seconds, row.Remove }.OfType<Control>()) AutomationProperties.SetHelpText(part, $"{Card.NameOf(card.Kind)}, {where}"); // which of the clocks it is for
        }
    }

    // ---------- the calendars of the agenda ----------

    IReadOnlyList<string>? shownFiles; // the rows are for these
    IReadOnlyList<AgendaLink> shownLinks = [];
    Language? agendaLanguage;

    void ShowAgenda()
    {
        IReadOnlyList<string> files = preferences.AgendaFiles;
        IReadOnlyList<AgendaLink> links = preferences.AgendaLinks;
        AgendaPart.Visibility = files.Count + links.Count > 0 || preferences.Cards.Any(c => c.Kind == CardKind.Agenda) ? Visibility.Visible : Visibility.Collapsed;
        NoCalendars.Visibility = files.Count + links.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AddCalendar.IsEnabled = files.Count < Agenda.MostFiles;
        LinkTyped(this, null);
        if (AgendaPart.Visibility != Visibility.Visible || agendaLanguage == Words.Current && shownFiles != null && files.SequenceEqual(shownFiles) && links.SequenceEqual(shownLinks)) return;
        (shownFiles, shownLinks, agendaLanguage) = (files, links, Words.Current);
        CalendarList.Children.Clear();
        foreach (string file in files)
        {
            TextBlock note = Calendar(Path.GetFileName(file), Path.GetDirectoryName(file) ?? "", () => preferences.SetAgendaFiles(preferences.AgendaFiles.Where(f => !f.Equals(file, StringComparison.OrdinalIgnoreCase))));
            Count();

            async void Count() => note.Text = $"{Path.GetDirectoryName(file)}\n{(await ReadCalendar(file)).Text}";
        }
        // Only the service is named: the rest of a link is secret.
        foreach (AgendaLink link in links)
            Calendar(link.Name, Agenda.Address(Secrets.Read(link.Secret)) is { } address ? Words.Of("settings.agenda.link.online", address.Host) : Words.Of("settings.agenda.link.lost"), () => preferences.SetAgendaLinks(preferences.AgendaLinks.Where(l => l != link)));

        TextBlock Calendar(string name, string text, Action forget)
        {
            var remove = new Button { Content = Words.Of("widget.remove"), Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetHelpText(remove, name);
            remove.Click += (_, _) =>
            {
                CalendarResult.Text = LinkResult.Text = "";
                Change(forget);
                AddCalendar.Focus();
            };
            var row = new DockPanel { Style = (Style)FindResource("Row") };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var (all, note) = Named(name, text);
            row.Children.Add(all);
            AddRow(CalendarList, row);
            return note;
        }
    }

    bool readingLink;

    void LinkTyped(object sender, TextChangedEventArgs? e) => LinkButton.IsEnabled = !readingLink && LinkBox.Text.Trim() != "" && preferences.AgendaLinks.Count < Agenda.MostFiles;

    void LinkKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !LinkButton.IsEnabled) return;
        e.Handled = true;
        AddOnlineClicked(sender, e);
    }

    /// <summary>Reads the calendar once, and keeps the link only if that works.</summary>
    async void AddOnlineClicked(object sender, RoutedEventArgs e)
    {
        if (Agenda.Address(LinkBox.Text) is not { } address) { LinkResult.Text = Words.Of("settings.agenda.link.https"); return; }
        if (preferences.AgendaLinks.Any(l => Agenda.Address(Secrets.Read(l.Secret)) == address)) { LinkResult.Text = Words.Of("settings.agenda.link.there"); return; }
        readingLink = true;
        LinkTyped(this, null);
        LinkResult.Text = Words.Of("settings.agenda.link.reading");
        CalendarRead? read = null;
        string failed = "";
        try
        {
            DateTime now = DateTime.Now;
            read = await Task.Run(async () =>
            {
                using var service = new OnlineCalendar();
                return (await service.Read(address, now, Agenda.Until(now), TimeZoneInfo.Local)).Read;
            });
        }
        catch (Exception ex) when (OnlineCalendar.IsExpected(ex))
        {
            log($"settings window: an online calendar: {OnlineCalendar.Describe(ex)}");
            failed = ex is FormatException ? Words.Of("settings.agenda.link.wrong") : OnlineCalendar.Refuses(ex) ? Words.Of("settings.agenda.link.refused") : Words.Of("settings.weather.failed");
        }
        readingLink = false;
        LinkTyped(this, null);
        LinkResult.Text = failed;
        if (read == null) return;
        LinkBox.Clear();
        LinkBox.IsUndoEnabled = false; // which also forgets the link
        LinkBox.IsUndoEnabled = true;
        LinkResult.Text = Found(read);
        Change(() => preferences.SetAgendaLinks([.. preferences.AgendaLinks, new(read.Name == "" ? address.Host : read.Name, Secrets.Protect(address.AbsoluteUri))]));
    }

    static string Found(CalendarRead read)
    {
        string found = Words.Of("settings.agenda.found", read.Items.Count);
        return read.Incomplete ? $"{found} {Words.Of("settings.agenda.incomplete")}" : found;
    }

    /// <summary>What there is in a calendar file.</summary>
    static async Task<(bool Good, string Text)> ReadCalendar(string file)
    {
        DateTime now = DateTime.Now;
        try
        {
            CalendarRead read = await Task.Run(() => CalendarFile.Load(file, now, Agenda.Until(now), TimeZoneInfo.Local));
            return (true, Found(read));
        }
        catch (FormatException) { return (false, Words.Of("settings.agenda.wrong")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (false, Words.Of("settings.agenda.broken")); }
    }

    async void AddCalendarClicked(object sender, RoutedEventArgs e)
    {
        string? file = null;
        Try(() => file = Dialogs.OpenCalendar(Handle, Words.Of("dialog.calendar")));
        if (file == null) return;
        AddCalendar.IsEnabled = false; // until it has been read
        var (good, text) = await ReadCalendar(file);
        CalendarResult.Text = good ? "" : $"{Path.GetFileName(file)}: {text}";
        if (good) Change(() => preferences.SetAgendaFiles([.. preferences.AgendaFiles, file]));
        AddCalendar.IsEnabled = preferences.AgendaFiles.Count < Agenda.MostFiles;
    }

    void AddRow(Panel list, UIElement row)
    {
        if (list.Children.Count > 0) list.Children.Add(new Border { Style = (Style)FindResource("Line") });
        list.Children.Add(row);
    }

    /// <summary>A name with a smaller text below it.</summary>
    (StackPanel All, TextBlock Note) Named(string name, string note)
    {
        var below = new TextBlock { Text = note, Style = (Style)FindResource("Note") };
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        all.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap });
        all.Children.Add(below);
        return (all, below);
    }

    /// <summary>A kind of widget that can be added.</summary>
    DockPanel KindRow(CardKind kind)
    {
        var add = new Button { Content = Words.Of("settings.widgets.add"), Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(add, Words.Of("menu.widgets.add", Card.NameOf(kind)));
        add.Click += (_, _) => AddWidget(kind);
        var row = new DockPanel { Style = (Style)FindResource("Row") };
        DockPanel.SetDock(add, Dock.Right);
        row.Children.Add(add);
        row.Children.Add(Named(Card.NameOf(kind), kind switch { CardKind.Date => Words.Of("settings.widgets.date.note"), CardKind.Calendar => Words.Of("settings.widgets.calendar.note"), CardKind.Agenda => Words.Of("settings.widgets.agenda.note"), CardKind.Player => Words.Of("settings.widgets.player.note"), CardKind.Weather => Words.Of("settings.widgets.weather.note"), _ => Words.Of("settings.widgets.clock.note") }).All);
        return row;
    }

    /// <summary>A widget that is on the desktop.</summary>
    StackPanel CardRow(CardKind kind, int at)
    {
        var size = new ComboBox { ItemsSource = Card.SizesOf(kind).Select(Card.NameOf).ToList(), MinWidth = 110, Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        if (size.Items.Count < 2) size.Visibility = Visibility.Collapsed; // nothing to choose
        AutomationProperties.SetName(size, Words.Of("widget.size"));
        size.SelectionChanged += (_, _) => { if (size.SelectedIndex >= 0) ResizeWidget(at, Card.SizesOf(kind)[size.SelectedIndex]); };
        var remove = new Button { Content = Words.Of("widget.remove"), Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        remove.Click += (_, _) => RemoveWidget(at);
        var row = new DockPanel { Style = (Style)FindResource("Row") };
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(size, Dock.Right);
        var (name, where) = Named(Card.NameOf(kind), "");
        (size.TabIndex, remove.TabIndex) = (0, 1); // as they are seen, and not as they are docked
        KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Local);
        row.Children.Add(remove);
        row.Children.Add(size);
        row.Children.Add(name);
        var all = new StackPanel();
        all.Children.Add(row);
        CheckBox? seconds = null;
        if (kind == CardKind.Clock)
        {
            seconds = new CheckBox { Content = new TextBlock { Text = Words.Of("widget.seconds"), TextWrapping = TextWrapping.Wrap }, Padding = new(14, 0, 14, 12) };
            AutomationProperties.SetName(seconds, Words.Of("widget.seconds"));
            seconds.Checked += (_, _) => ChangeWidget(at, c => c with { Seconds = true });
            seconds.Unchecked += (_, _) => ChangeWidget(at, c => c with { Seconds = false });
            all.Children.Add(seconds);
        }
        widgetRows.Add(new(kind, where, size, seconds, remove));
        return all;
    }

    void WidgetsChanged(object sender, RoutedEventArgs e) => Set(WidgetsBox, preferences.SetWidgets);

    /// <summary>It goes on the screen where this window is, and all widgets show.</summary>
    void AddWidget(CardKind kind) => Change(() =>
    {
        Card? card = ScreenHere is { } screen ? new CardSpace(screen.Work, Screens.ScaleOf(screen)).Added(kind, screen.Id, preferences.Cards) : null;
        WidgetResult.Text = card == null ? Words.Of("widget.full") : Words.Of("settings.widgets.added", Card.NameOf(kind));
        if (card == null) return;
        preferences.SetCards([.. preferences.Cards, card]);
        preferences.SetWidgets(true);
    });

    /// <param name="to">Null to leave it as it is.</param>
    void ChangeWidget(int at, Func<Card, Card?> to) => Change(() =>
    {
        WidgetResult.Text = "";
        List<Card> all = [.. preferences.Cards];
        if (!widgetRows.Select(r => r.Kind).SequenceEqual(all.Select(c => c.Kind))) return; // added or removed on the desktop meanwhile
        if (to(all[at]) is not { } changed) return;
        all[at] = changed;
        preferences.SetCards(all);
    });

    void ResizeWidget(int at, CardSize size) => ChangeWidget(at, card =>
    {
        if (Screens.List().FirstOrDefault(s => s.Id == card.Screen) is not { } screen) return card with { Size = size }; // it gets its place once the screen is back
        Card? changed = new CardSpace(screen.Work, Screens.ScaleOf(screen)).Resized(preferences.Cards, at, size);
        if (changed == null) WidgetResult.Text = Words.Of("widget.full");
        return changed;
    });

    void RemoveWidget(int at)
    {
        Change(() =>
        {
            WidgetResult.Text = "";
            List<Card> all = [.. preferences.Cards];
            if (!widgetRows.Select(r => r.Kind).SequenceEqual(all.Select(c => c.Kind))) return;
            all.RemoveAt(at);
            preferences.SetCards(all);
        });
        if (widgetRows.Count > 0) widgetRows[Math.Min(at, widgetRows.Count - 1)].Remove.Focus(); // its own button is gone
        else WidgetKinds.Children.OfType<DockPanel>().First().Children.OfType<Button>().First().Focus();
    }

    // ---------- keyboard shortcuts ----------

    void ShowKeys()
    {
        ShortcutBox.Text = preferences.Shortcut?.Text ?? Words.Of("off");
        BarShortcutBox.Text = preferences.BarShortcut?.Text ?? Words.Of("off");
        LauncherBox.Text = preferences.LauncherShortcut?.Text ?? Words.Of("off");
        BarShortcutRow.IsEnabled = preferences.MenuBar;
        WidgetShortcutBox.Text = preferences.WidgetShortcut?.Text ?? Words.Of("off");
        WidgetShortcutRow.IsEnabled = preferences.Widgets;
        ShortcutNote.Text = Words.Of("settings.shortcut.note");
        List(ItemKeys, ("keys.arrows", "keys.arrows.do"), ("keys.enter", "keys.enter.do"), ("keys.menu", "keys.menu.do"), ("keys.move", "keys.move.do"), ("keys.letter", "keys.letter.do"), ("keys.esc", "keys.esc.do"));
        List(LauncherKeys, ("keys.tab", "keys.tab.do"), ("keys.sides", "keys.sides.do"), ("keys.f2", "keys.f2.do"));

        static void List(StackPanel into, params (string Keys, string Does)[] all)
        {
            into.Children.Clear(); // the language may be another one
            foreach (var (keys, does) in all)
            {
                var row = new DockPanel { Margin = new(14, 6, 14, 6) };
                row.Children.Add(new TextBlock { Text = Words.Of(keys), Width = 190, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
                row.Children.Add(new TextBlock { Text = Words.Of(does), TextWrapping = TextWrapping.Wrap });
                into.Children.Add(row);
            }
        }
    }

    void ShortcutPressed(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key; // System: Alt is held
        if (key is Key.Tab or Key.Escape || (key == Key.F4 && Keyboard.Modifiers == ModifierKeys.Alt)) return; // these keep their meaning
        e.Handled = true;
        var (now, set) = sender == LauncherBox ? (preferences.LauncherShortcut, (Action<Shortcut?>)preferences.SetLauncherShortcut)
            : sender == BarShortcutBox ? (preferences.BarShortcut, preferences.SetBarShortcut) : sender == WidgetShortcutBox ? (preferences.WidgetShortcut, preferences.SetWidgetShortcut) : (preferences.Shortcut, preferences.SetShortcut);
        if (key is Key.Back or Key.Delete) { Change(() => set(null)); return; }
        var held = (ShortcutKeys)(int)Keyboard.Modifiers; // both have Windows' values
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) held |= ShortcutKeys.Win;
        var pressed = new Shortcut(held, KeyInterop.VirtualKeyFromKey(key));
        if (!pressed.Usable || pressed == now) return; // perhaps not finished yet
        if (pressed == preferences.Shortcut || pressed == preferences.BarShortcut || pressed == preferences.WidgetShortcut || pressed == preferences.LauncherShortcut) { ShortcutNote.Text = Words.Of("settings.shortcut.own", pressed.Text); return; }
        if (!Hotkey.IsFree(pressed)) { ShortcutNote.Text = Words.Of("settings.shortcut.used", pressed.Text); return; }
        Change(() => set(pressed));
    }

    void MatchChanged(object sender, RoutedEventArgs e) => Set(MatchBox, preferences.SetMatchWindows);
    void TaskbarChanged(object sender, RoutedEventArgs e) => Set(TaskbarBox, preferences.SetHideTaskbar);
    void OnDesktopChanged(object sender, RoutedEventArgs e) => Set(OnDesktopBox, preferences.SetShowOnDesktop);
    void WithLauncherChanged(object sender, RoutedEventArgs e) => Set(WithLauncherBox, preferences.SetShowWithLauncher);
    void PreviewsChanged(object sender, RoutedEventArgs e) => Set(PreviewsBox, preferences.SetPreviews);
    void GenieChanged(object sender, RoutedEventArgs e) => Set(GenieBox, preferences.SetGenie);
    void GenieKeysChanged(object sender, RoutedEventArgs e) => Set(GenieKeysBox, preferences.SetGenieKeys);

    void BadgesChanged(object sender, RoutedEventArgs e) => Set(BadgesBox, preferences.SetBadges);
    void StartupChanged(object sender, RoutedEventArgs e) => Set(StartupBox, Startup.Set);

    void Set(CheckBox box, Action<bool> set)
    {
        bool on = box.IsChecked == true;
        Change(() => set(on));
    }
}
