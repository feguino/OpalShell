using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Provider;

namespace OpalShell.App;

/// <summary>
/// The dock's side of DockAccess. A class of its own, because .NET loads the libraries that DockAccess needs as soon as that
/// class is mentioned; this way they are loaded only once a screen reader or a similar program asks.
/// </summary>
static class ScreenReader
{
    /// <summary>Answers WM_GETOBJECT for UiaRootObjectId.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static nint Answer(DockWindow dock, ref object? access, nint w, nint l)
    {
        access ??= new DockAccess(dock);
        return AutomationInteropProvider.ReturnRawElementProvider(dock.Handle, w, l, (DockAccess)access);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Focused(object access, string target)
    {
        if (!AutomationInteropProvider.ClientsAreListening) return;
        AutomationEvent focus = AutomationElementIdentifiers.AutomationFocusChangedEvent;
        AutomationInteropProvider.RaiseAutomationEvent(focus, ((DockAccess)access).Find(target), new AutomationEventArgs(focus));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ItemsChanged(object access)
    {
        if (!AutomationInteropProvider.ClientsAreListening) return;
        var root = (DockAccess)access;
        AutomationInteropProvider.RaiseStructureChangedEvent(root, new StructureChangedEventArgs(StructureChangeType.ChildrenInvalidated, [AutomationInteropProvider.AppendRuntimeId, 0]));
    }
}

/// <summary>
/// Describes a dock to screen readers and other assistive programs: a toolbar with a button for each item. It is only
/// used through ScreenReader.
/// </summary>
sealed class DockAccess : StandardOleMarshalObject, IRawElementProviderFragmentRoot // calls arrive on the dock's own thread
{
    readonly DockWindow dock;
    readonly Dictionary<string, Item> items = new(StringComparer.OrdinalIgnoreCase); // kept, so an item stays the same to the reader

    public DockAccess(DockWindow dock) => this.dock = dock;

    public IRawElementProviderSimple Find(string target) => Get(target);

    Item Get(string target)
    {
        if (!items.TryGetValue(target, out Item? item)) items[target] = item = new Item(this, target, items.Count + 1);
        return item;
    }

    Item? At(int index) => index >= 0 && index < dock.Items.Count ? Get(dock.Items[index].Target) : null;

    public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider | ProviderOptions.UseComThreading;
    public IRawElementProviderSimple HostRawElementProvider => AutomationInteropProvider.HostProviderFromHandle(dock.Handle);
    public object? GetPatternProvider(int pattern) => null;
    public object? GetPropertyValue(int property) =>
        property == AutomationElementIdentifiers.ControlTypeProperty.Id ? ControlType.ToolBar.Id
        : property == AutomationElementIdentifiers.NameProperty.Id ? "OpalShell Dock"
        : property == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id ? true
        : null;

    public Rect BoundingRectangle => Rect.Empty; // the window's own
    public IRawElementProviderFragmentRoot FragmentRoot => this;
    public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
    public int[]? GetRuntimeId() => null; // the window's own
    public void SetFocus() => dock.UseKeys();
    public IRawElementProviderFragment? Navigate(NavigateDirection direction) => direction switch
    {
        NavigateDirection.FirstChild => At(0),
        NavigateDirection.LastChild => At(dock.Items.Count - 1),
        _ => null,
    };
    public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
    {
        for (int i = 0; i < dock.Items.Count; i++)
            if (dock.Bounds(i).Contains((int)x, (int)y)) return At(i);
        return this;
    }
    public IRawElementProviderFragment? GetFocus() => dock.Focused is { } target ? Get(target) : null;

    // ---------- a button ----------

    sealed class Item(DockAccess root, string target, int number) : StandardOleMarshalObject, IRawElementProviderFragment, IInvokeProvider
    {
        DockWindow Dock => root.dock;
        /// <summary>Its place now, or -1 once it has gone.</summary>
        int Index => Dock.Items.ToList().FindIndex(i => i.Target.Equals(target, StringComparison.OrdinalIgnoreCase));

        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider | ProviderOptions.UseComThreading;
        public IRawElementProviderSimple? HostRawElementProvider => null;
        public object? GetPatternProvider(int pattern) => pattern == InvokePatternIdentifiers.Pattern.Id ? this : null;
        public object? GetPropertyValue(int property) =>
            property == AutomationElementIdentifiers.ControlTypeProperty.Id ? ControlType.Button.Id
            : property == AutomationElementIdentifiers.NameProperty.Id ? Dock.Describe(target)
            : property == AutomationElementIdentifiers.AutomationIdProperty.Id ? target
            : property == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id ? true
            : property == AutomationElementIdentifiers.HasKeyboardFocusProperty.Id ? target.Equals(Dock.Focused, StringComparison.OrdinalIgnoreCase)
            : property == AutomationElementIdentifiers.IsEnabledProperty.Id ? Index >= 0
            : null;

        public Rect BoundingRectangle => Index is >= 0 and var i && Dock.Bounds(i) is var b ? new(b.X, b.Y, b.Width, b.Height) : Rect.Empty;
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
        public void SetFocus() => Dock.UseKeys(target);
        public void Invoke() => Dock.OpenSoon(target);
    }
}
