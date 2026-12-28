using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.SettingsUI;

/// <summary>What is pinned to Windows' taskbar, to choose from for the Dock.</summary>
sealed partial class TaskbarPinsWindow : Window
{
    const int IconSize = 24;
    IReadOnlyList<TaskbarPin> chosen = [];

    TaskbarPinsWindow(Window owner, IReadOnlyList<string> pins, string copies, Action<string> log)
    {
        InitializeComponent();
        (Owner, FontFamily, FlowDirection) = (owner, owner.FontFamily, owner.FlowDirection);
        SourceInitialized += (_, _) => Look.Dress(this);
        Loaded += async (_, _) =>
        {
            CancelButton.Focus();
            int pixels = (int)Math.Ceiling(IconSize * VisualTreeHelper.GetDpi(this).DpiScaleX);
            var read = new TaskCompletionSource<List<(TaskbarPin, IconImage?)>>();
            using var worker = new ShellWorker(ex => { log($"taskbar pins: {ex.Message}"); read.TrySetResult([]); });
            worker.Run(() => read.TrySetResult([.. TaskbarPinList.Read(pins, copies).Select(p => (p, Picture(p.Target, pixels)))]));
            Show(await read.Task);
        };
    }

    /// <returns>Those to add, in the order of the taskbar.</returns>
    /// <param name="pins">Those of the Dock.</param>
    /// <param name="copies">For TaskbarPinList.</param>
    public static IReadOnlyList<TaskbarPin> Choose(Window owner, IReadOnlyList<string> pins, string copies, Action<string> log)
    {
        var window = new TaskbarPinsWindow(owner, pins, copies, log);
        return window.ShowDialog() == true ? window.chosen : [];
    }

    static IconImage? Picture(string target, int pixels)
    {
        try { return ShellIcon.Load(target, pixels); }
        catch (Exception) { return null; } // Windows has many reasons; the name is enough
    }

    void Show(List<(TaskbarPin Pin, IconImage? Icon)> found)
    {
        State.Text = Words.Of("taskbar.pins.none");
        State.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (pin, icon) in found)
        {
            string name = pin.OnDock ? Words.Of("taskbar.pins.has", pin.Name) : pin.Name;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new Image
            {
                Width = IconSize, Height = IconSize, Margin = new(4, 0, 10, 0), FlowDirection = FlowDirection.LeftToRight, // or it would be mirrored
                Source = icon == null ? null : BitmapSource.Create(icon.Width, icon.Height, 96, 96, PixelFormats.Pbgra32, null, icon.Pixels, icon.Width * 4),
            });
            line.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            var box = new CheckBox { Content = line, Tag = pin, IsChecked = true, IsEnabled = !pin.OnDock, Padding = new(4, 6, 4, 6), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, name);
            box.Checked += Changed;
            box.Unchecked += Changed;
            Items.Children.Add(box);
        }
        Changed(this, new());
        if (CancelButton.IsFocused) Items.Children.OfType<CheckBox>().FirstOrDefault(b => b.IsEnabled)?.Focus();
    }

    void Changed(object sender, RoutedEventArgs e)
    {
        chosen = [.. Items.Children.OfType<CheckBox>().Where(b => b is { IsEnabled: true, IsChecked: true }).Select(b => (TaskbarPin)b.Tag)];
        AddButton.IsEnabled = chosen.Count > 0;
    }

    void AddClicked(object sender, RoutedEventArgs e) => DialogResult = true;
}
