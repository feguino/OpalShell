using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using OpalShell.Core;

namespace OpalShell.App;

/// <summary>A window whose items screen readers can read and use.</summary>
interface IReadable
{
    nint Handle { get; }
    string Title { get; }
    IReadOnlyList<string> Targets { get; }
    /// <summary>The item the keyboard is on.</summary>
    string? Focused { get; }
    string Describe(string target);
    /// <summary>Where an item is on the screen.</summary>
    Box Bounds(int index);
    void UseKeys(string? target = null);
    /// <summary>Whether it only separates others, and does nothing itself.</summary>
    bool IsLine(string target) => false;
    /// <summary>For a slider: its value, from 0 to 100, and what sets it. Null for a button.</summary>
    (int Value, Action<int> Set)? Range(string target) => null;
    /// <summary>For a switch: whether it is on. Null for anything else.</summary>
    bool? On(string target) => null;
    /// <summary>For a place to type a password: what fills it in. It is never read out. Null for anything else.</summary>
    Action<string>? Secret(string target) => null;
    /// <summary>The heading an item is under.</summary>
    string? SectionOf(string target) => null;
    /// <summary>False if it is scrolled out of view.</summary>
    bool InView(string target) => true;
    /// <summary>Opens an item without making the caller wait.</summary>
    void OpenSoon(string target);
}

/// <summary>
/// OpalShell's own side of ItemsAccess. A class of its own, because .NET loads the libraries that ItemsAccess needs as soon as that
/// class is mentioned; this way they are loaded only once a screen reader or a similar program asks.
/// </summary>
static class ScreenReader
{
    /// <summary>Answers WM_GETOBJECT for UiaRootObjectId.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static nint Answer(IReadable view, ref object? access, nint w, nint l)
    {
        access ??= new ItemsAccess(view);
        return AutomationInteropProvider.ReturnRawElementProvider(view.Handle, w, l, (ItemsAccess)access);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Focused(object access, string target)
    {
        if (!AutomationInteropProvider.ClientsAreListening) return;
        AutomationEvent focus = AutomationElementIdentifiers.AutomationFocusChangedEvent;
        AutomationInteropProvider.RaiseAutomationEvent(focus, ((ItemsAccess)access).Find(target), new AutomationEventArgs(focus));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Switched(object access, string target, bool on)
    {
        if (!AutomationInteropProvider.ClientsAreListening) return;
        ToggleState now = on ? ToggleState.On : ToggleState.Off, was = on ? ToggleState.Off : ToggleState.On;
        AutomationInteropProvider.RaiseAutomationPropertyChangedEvent(((ItemsAccess)access).Find(target), new AutomationPropertyChangedEventArgs(TogglePatternIdentifiers.ToggleStateProperty, was, now));
    }

    /// <summary>Something to read out that isn't an item.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Say(object access, string text)
    {
        if (AutomationInteropProvider.ClientsAreListening) UiaRaiseNotificationEvent((ItemsAccess)access, 4, 1, text, "OpalShell"); // other; the latest one matters
    }

    [DllImport("UIAutomationCore")]
    static extern int UiaRaiseNotificationEvent(IRawElementProviderSimple provider, int kind, int processing, [MarshalAs(UnmanagedType.BStr)] string text, [MarshalAs(UnmanagedType.BStr)] string id);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ItemsChanged(object access)
    {
        if (!AutomationInteropProvider.ClientsAreListening) return;
        var root = (ItemsAccess)access;
        AutomationInteropProvider.RaiseStructureChangedEvent(root, new StructureChangedEventArgs(StructureChangeType.ChildrenInvalidated, [AutomationInteropProvider.AppendRuntimeId, 0]));
    }
}

/// <summary>
/// Describes the dock, the launcher or the menu bar to screen readers and other assistive programs: a button for each item. It is only
/// used through ScreenReader.
/// </summary>
sealed class ItemsAccess : StandardOleMarshalObject, IRawElementProviderFragmentRoot // calls arrive on the window's own thread
{
    readonly IReadable view;
    readonly Dictionary<string, Item> items = new(StringComparer.OrdinalIgnoreCase); // kept, so an item stays the same to the reader

    public ItemsAccess(IReadable view) => this.view = view;

    public IRawElementProviderSimple Find(string target) => Get(target);

    Item Get(string target)
    {
        if (!items.TryGetValue(target, out Item? item)) items[target] = item = new Item(this, target, items.Count + 1);
        return item;
    }

    Item? At(int index) => index >= 0 && index < view.Targets.Count ? Get(view.Targets[index]) : null;

    public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider | ProviderOptions.UseComThreading;
    public IRawElementProviderSimple HostRawElementProvider => AutomationInteropProvider.HostProviderFromHandle(view.Handle);
    public object? GetPatternProvider(int pattern) => null;
    public object? GetPropertyValue(int property) =>
        property == AutomationElementIdentifiers.ControlTypeProperty.Id ? (view is DockWindow or BarWindow ? ControlType.ToolBar : ControlType.Pane).Id
        : property == AutomationElementIdentifiers.NameProperty.Id ? view.Title
        : property == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id ? true
        : null;

    public Rect BoundingRectangle => Rect.Empty; // the window's own
    public IRawElementProviderFragmentRoot FragmentRoot => this;
    public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
    public int[]? GetRuntimeId() => null; // the window's own
    public void SetFocus() => view.UseKeys();
    public IRawElementProviderFragment? Navigate(NavigateDirection direction) => direction switch
    {
        NavigateDirection.FirstChild => At(0),
        NavigateDirection.LastChild => At(view.Targets.Count - 1),
        _ => null,
    };
    public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
    {
        for (int i = 0; i < view.Targets.Count; i++)
            if (view.InView(view.Targets[i]) && view.Bounds(i).Contains((int)x, (int)y)) return At(i);
        return this;
    }
    public IRawElementProviderFragment? GetFocus() => view.Focused is { } target ? Get(target) : null;

    // ---------- a button ----------

    sealed class Item(ItemsAccess root, string target, int number) : StandardOleMarshalObject, IRawElementProviderFragment, IInvokeProvider, IRangeValueProvider, IToggleProvider, IValueProvider
    {
        IReadable View => root.view;
        /// <summary>Its place now, or -1 once it has gone.</summary>
        int Index => View.Targets.ToList().FindIndex(t => t.Equals(target, StringComparison.OrdinalIgnoreCase));

        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider | ProviderOptions.UseComThreading;
        public IRawElementProviderSimple? HostRawElementProvider => null;
        public object? GetPatternProvider(int pattern) => !View.IsLine(target) && pattern == Pattern.Id ? this : null;
        AutomationPattern Pattern => View.Range(target) != null ? RangeValuePatternIdentifiers.Pattern : View.On(target) != null ? TogglePatternIdentifiers.Pattern : View.Secret(target) != null ? ValuePatternIdentifiers.Pattern : InvokePatternIdentifiers.Pattern;
        public object? GetPropertyValue(int property) =>
            property == AutomationElementIdentifiers.ControlTypeProperty.Id ? (View.IsLine(target) ? ControlType.Separator : View.Secret(target) != null ? ControlType.Edit : View.Range(target) == null ? ControlType.Button : ControlType.Slider).Id
            : property == AutomationElementIdentifiers.NameProperty.Id ? View.Describe(target)
            : property == AutomationElementIdentifiers.AutomationIdProperty.Id ? target
            : property == AutomationElementIdentifiers.IsPasswordProperty.Id ? View.Secret(target) != null
            : property == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id ? true
            : property == AutomationElementIdentifiers.HasKeyboardFocusProperty.Id ? target.Equals(View.Focused, StringComparison.OrdinalIgnoreCase)
            : property == AutomationElementIdentifiers.HelpTextProperty.Id ? View.SectionOf(target)
            : property == AutomationElementIdentifiers.IsOffscreenProperty.Id ? !View.InView(target)
            : property == AutomationElementIdentifiers.IsEnabledProperty.Id ? Index >= 0
            : null;

        public Rect BoundingRectangle => Index is >= 0 and var i && View.Bounds(i) is var b ? new(b.X, b.Y, b.Width, b.Height) : Rect.Empty;
        public IRawElementProviderFragmentRoot FragmentRoot => root;
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public int[] GetRuntimeId() => [AutomationInteropProvider.AppendRuntimeId, number];
        public IRawElementProviderFragment? Navigate(NavigateDirection direction) => direction switch
        {
            NavigateDirection.Parent => root,
            NavigateDirection.NextSibling => Index is >= 0 and var i ? root.At(i + 1) : null,
            NavigateDirection.PreviousSibling => root.At(Index - 1),
            _ => null,
        };
        public void SetFocus() => View.UseKeys(target);
        public void Invoke() => View.OpenSoon(target);

        // A switch.
        public ToggleState ToggleState => View.On(target) == true ? ToggleState.On : ToggleState.Off;
        public void Toggle() => View.OpenSoon(target);

        // A place to type a password.
        string IValueProvider.Value => "";
        bool IValueProvider.IsReadOnly => false;
        void IValueProvider.SetValue(string value) => View.Secret(target)?.Invoke(value);

        // A slider.
        public double Value => View.Range(target)?.Value ?? 0;
        public double Minimum => 0;
        public double Maximum => 100;
        public double SmallChange => 2;
        public double LargeChange => 10;
        public bool IsReadOnly => false;
        public void SetValue(double value) => View.Range(target)?.Set((int)Math.Round(Math.Clamp(value, 0, 100)));
    }
}
