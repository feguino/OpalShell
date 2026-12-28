using OpalShell.Core;

namespace OpalShell.App;

/// <summary>A switch, the paired devices, those nearby, and a page to pair one of them.</summary>
sealed class BluetoothPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, BluetoothStatus bluetooth, Action settings)
    : ControlPanel(theme, scale, Top + LineRow + 6 + Foot, below, screen, cameFrom)
{
    const string Device = "device:";
    BluetoothEntry? chosen; // to pair
    bool all; // also those without a name

    public override string Title => Words.Of("settings.bar.bluetooth");

    protected override void Fill()
    {
        if (Page != null && chosen != null) FillPairing(chosen); else FillAll();
    }

    void FillAll()
    {
        Heading(Title);
        HeadingSwitch("switch", Title, bluetooth.State.On, bluetooth.Turn);
        Lines(() =>
        {
            if (bluetooth.Refused) AddNote(Words.Of("panel.bluetooth.refused"));
            else if (!bluetooth.State.On) AddNote(Words.Of("panel.bluetooth.off"));
            if (!bluetooth.State.On) return;
            List<BluetoothEntry> paired = bluetooth.Devices.Where(d => d.Paired).ToList(), near = bluetooth.Devices.Where(d => !d.Paired).ToList();
            if (paired.Count > 0) AddSection(Words.Of("panel.bluetooth.paired"));
            foreach (BluetoothEntry d in paired)
                AddLine(Device + d.Address, NameOf(d), SymbolOf(d.Kind), () => { Close(false); settings(); }, d.Connected ? Words.Of("panel.bluetooth.connected") : "", d.Connected, below: Below(d));

            AddSection(Words.Of("panel.bluetooth.nearby"));
            List<BluetoothEntry> shown = near.Where(d => all || d.Name != "").ToList();
            foreach (BluetoothEntry d in shown) AddLine(Device + d.Address, NameOf(d), SymbolOf(d.Kind), () => Choose(d), below: Below(d));
            if (near.Count > shown.Count) AddLine("all", Words.Of("panel.bluetooth.all", near.Count - shown.Count), "\uE712", () => ShowAll(near.First(d => d.Name == "")));
            if (bluetooth.Looking) AddNote(Words.Of("panel.bluetooth.looking"));
            else if (near.Count == 0) AddNote(Words.Of("panel.bluetooth.none"));
        }, "settings", Words.Of("bar.menu.bluetooth"), settings);
    }

    /// <param name="first">Where the keyboard goes, as the line it was on is gone.</param>
    void ShowAll(BluetoothEntry first)
    {
        bool keys = HasKeys;
        all = true;
        Refill();
        if (keys) UseKeys(Device + first.Address);
    }

    void Choose(BluetoothEntry device)
    {
        chosen = device;
        OpenPage("pair", Device + device.Address, NameOf(device));
    }

    void FillPairing(BluetoothEntry device)
    {
        string name = NameOf(device);
        Heading(name, 0);
        Lines(() =>
        {
            void Pair(string text) => AddChoice(("pair", text, () => bluetooth.Pair(device.Id), true));
            switch (bluetooth.Pairing)
            {
                case null: AddNote(Words.Of("panel.bluetooth.pair.note")); Pair(Words.Of("panel.bluetooth.pair")); break;
                case { Stage: PairStage.Compare, Code: var code }:
                    AddCode(Words.Of("panel.bluetooth.compare"), code);
                    AddChoice(("same", Words.Of("panel.bluetooth.same"), () => bluetooth.Answer(true), true), ("other", Words.Of("panel.bluetooth.other"), () => bluetooth.Answer(false), false));
                    break;
                case { Stage: PairStage.Type, Code: var code }: AddCode(Words.Of("panel.bluetooth.type"), code); break;
                case { Stage: PairStage.Failed }: AddNote(Words.Of("panel.bluetooth.failed")); Pair(Words.Of("panel.bluetooth.again")); break;
                case { Stage: PairStage.WrongCode }: AddNote(Words.Of("panel.bluetooth.wrongCode")); Pair(Words.Of("panel.bluetooth.again")); break;
                case { Stage: PairStage.Elsewhere }: AddNote(Words.Of("panel.bluetooth.elsewhere")); break;
                default: AddNote(Words.Of("panel.bluetooth.pairing")); break;
            }
        }, "settings", Words.Of("bar.menu.bluetooth"), settings);
    }

    protected override void PageLeft() => bluetooth.StopPairing();

    static string NameOf(BluetoothEntry d) => d.Name == "" ? Words.Of("panel.bluetooth.unnamed") : d.Name;

    /// <summary>What it is, or something to tell devices without a name apart.</summary>
    static string Below(BluetoothEntry d) => d.Kind switch
    {
        BluetoothKind.Keyboard => Words.Of("panel.bluetooth.keyboard"),
        BluetoothKind.Mouse => Words.Of("panel.bluetooth.mouse"),
        BluetoothKind.Controller => Words.Of("panel.bluetooth.controller"),
        BluetoothKind.Headphones => Words.Of("panel.bluetooth.headphones"),
        BluetoothKind.Speaker => Words.Of("panel.bluetooth.speaker"),
        BluetoothKind.Phone => Words.Of("panel.bluetooth.phone"),
        BluetoothKind.Computer => Words.Of("panel.bluetooth.computer"),
        _ => d.Name == "" ? d.Address.ToUpperInvariant() : "",
    };

    static string SymbolOf(BluetoothKind kind) => kind switch
    {
        BluetoothKind.Keyboard => "\uE765", BluetoothKind.Mouse => "\uE962", BluetoothKind.Controller => "\uE7FC", BluetoothKind.Headphones => "\uE7F6",
        BluetoothKind.Speaker => "\uE7F5", BluetoothKind.Phone => "\uE8EA", BluetoothKind.Computer => "\uE7F8", _ => "\uE702",
    };

    /// <summary>There is something new to show.</summary>
    public void Update()
    {
        if (Page != null && bluetooth.Pairing is { Stage: PairStage.Done } && chosen != null)
        {
            string name = NameOf(chosen);
            GoBack(); // it is among the paired ones now
            Say(Words.Of("panel.bluetooth.done", name));
        }
        else if (Page != null && !bluetooth.State.On) GoBack(); // turned off meanwhile
        else Refill();
    }
}
