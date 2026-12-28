using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.App;

/// <summary>The connections of the PC with their addresses, switches for the mobile hotspot and Wi-Fi, the networks nearby, and a page to connect to one.</summary>
/// <param name="open">Opens a page of Windows' settings: its name, and its address.</param>
sealed class NetworkPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, NetworkStatus network, Action<string, string> open)
    : ControlPanel(theme, scale, Top + LineRow + 6 + Foot, below, screen, cameFrom)
{
    const string Adapter = "adapter:", Nearby = "wifi:", Password = "password";
    readonly PanelField password = new();
    WifiNetwork? chosen;
    string? copied; // the adapter whose address was copied last
    bool filled, copyFailed, unfit; // the password can't be one

    public override string Title => Words.Of("settings.bar.network");
    void Settings() => open(Words.Of("bar.menu.network"), "ms-settings:network");

    protected override void Fill()
    {
        if (Page != null && chosen != null) FillNetwork(chosen); else FillAll();
    }

    void FillAll()
    {
        Heading(Title);
        Lines(() =>
        {
            if (!network.Loaded) return;
            if (network.Adapters.Count > 0) AddSection(Words.Of("panel.network.connections"));
            foreach (NetworkAdapter a in network.Adapters)
            {
                string symbol = a.Wireless ? "\uE701" : "\uE839";
                if (a.Address == "") AddLine(Adapter + a.Id, a.Name, symbol, () => { Close(false); Settings(); }, below: Words.Of("panel.network.notConnected"));
                else AddLine(Adapter + a.Id, a.Name, symbol, () => CopyAddress(a), a.Id == copied ? Words.Of("panel.network.copied") : Words.Of("panel.network.copy"), a.InUse, below: a.InUse ? Words.Of("panel.network.using", a.Address) : a.Address);
            }
            if (copyFailed) AddNote(Words.Of("panel.network.copyFailed"));
            FillHotspot(network.Hotspot);
            if (network.Wifi.Available) FillWifi(network.Wifi); else if (network.Adapters.Count == 0) AddNote(Words.Of("panel.network.nothing"));
        }, "settings", Words.Of("bar.menu.network"), Settings);
    }

    void FillHotspot(HotspotState hotspot)
    {
        void Windows() { Close(false); open(Words.Of("panel.network.hotspot.settings"), "ms-settings:network-mobilehotspot"); }
        string title = Words.Of("panel.network.hotspot");
        if (hotspot.Use == HotspotUse.Elsewhere)
        {
            AddSection(title);
            AddLine("hotspot.settings", Words.Of("panel.network.hotspot.settings"), "\uE88A", Windows);
        }
        if (hotspot.Use != HotspotUse.Ready) return; // without internet there is nothing to share
        AddSwitchSection("hotspot", title, hotspot.On, network.TurnHotspot);
        if (network.Turning || hotspot.Changing) AddNote(Words.Of("panel.network.hotspot.turning"));
        else if (network.Turned != HotspotResult.Done)
            AddNote(network.Turned switch { HotspotResult.WifiOff => Words.Of("panel.network.hotspot.wifi"), HotspotResult.Offline => Words.Of("panel.network.hotspot.offline"), _ => Words.Of("panel.network.hotspot.failed") });
        if (hotspot.On || network.Turned == HotspotResult.Failed)
            AddLine("hotspot.settings", hotspot.Name, "\uE88A", Windows, below: hotspot.On ? Words.Of("panel.network.hotspot.devices", hotspot.Devices) : Words.Of("panel.network.hotspot.settings")); // which also show its password
    }

    void FillWifi(WifiState wifi)
    {
        AddSwitchSection("switch", Words.Of("panel.network.wifi"), wifi.On, network.Turn);
        if (network.Refused) AddNote(Words.Of("panel.network.refused"));
        else if (!wifi.On) AddNote(Words.Of("panel.network.off"));
        if (!wifi.On) return;
        if (wifi.NeedsLocation)
        {
            AddNote(Words.Of("panel.network.location"));
            AddChoice(("location", Words.Of("panel.network.location.open"), () => { Close(false); open(Words.Of("panel.network.location.open"), "ms-settings:privacy-location"); }, true));
            return;
        }
        foreach (WifiNetwork n in wifi.Networks)
            AddLine(Nearby + n.Ssid, n.Name, n.Bars switch { 0 => "\uE872", 1 => "\uE873", 2 => "\uE874", _ => "\uE701" }, () => Choose(n),
                n.Connected ? Words.Of("panel.network.connected") : StepOf(n) == WifiStep.Connecting ? Words.Of("panel.network.connecting") : "", n.Connected,
                below: n.Security == WifiSecurity.Open ? Words.Of("panel.network.open") : n.Known ? Words.Of("panel.network.saved") : "");
        if (wifi.Networks.Count == 0) AddNote(network.Looking ? Words.Of("panel.network.looking") : Words.Of("panel.network.none"));
    }

    void CopyAddress(NetworkAdapter adapter)
    {
        copyFailed = !Copy(adapter.Address);
        copied = copyFailed ? null : adapter.Id;
        Refill();
        if (!copyFailed) Say(Words.Of("panel.network.copied"));
    }

    // ---------- the page of one network ----------

    WifiStep? StepOf(WifiNetwork n) => network.Joining is { } now && now.Ssid == n.Ssid ? now.Step : null;

    /// <summary>Whether the user has to type its password: Windows has none, or the one that it has is wrong.</summary>
    bool Asks(WifiNetwork n) => n is { Connected: false, Security: WifiSecurity.Password } && StepOf(n) != WifiStep.Connecting && (!n.Known || StepOf(n) == WifiStep.WrongPassword);

    void Choose(WifiNetwork n)
    {
        network.Forget();
        chosen = n;
        password.Clear();
        unfit = false;
        OpenPage("network", Nearby + n.Ssid, n.Name);
        if (Asks(n)) UseKeys(Password); // to type at once
    }

    void FillNetwork(WifiNetwork n)
    {
        Heading(n.Name, 0);
        Lines(() =>
        {
            WifiStep? step = StepOf(n);
            if (step == WifiStep.Connecting) { AddNote(Words.Of("panel.network.connecting")); return; }
            if (n.Connected)
            {
                AddNote(Words.Of("panel.network.connected"));
                AddChoice(("disconnect", Words.Of("panel.network.disconnect"), network.Disconnect, false));
                return;
            }
            bool other = n.Security == WifiSecurity.Other;
            if (unfit) AddNote(Words.Of("panel.network.unfit"));
            else if (step == WifiStep.WrongPassword && !other) AddNote(Words.Of("panel.network.wrongPassword"));
            else if (step is WifiStep.WrongPassword or WifiStep.Failed) AddNote(Words.Of("panel.network.failed"));
            else if (n.Security == WifiSecurity.Open) AddNote(Words.Of("panel.network.open.note"));
            if (other && (!n.Known || step != null))
            {
                if (step == null) AddNote(Words.Of("panel.network.elsewhere"));
                AddChoice(("windows", Words.Of("bar.menu.networks"), () => { Close(false); open(Words.Of("bar.menu.networks"), "ms-availablenetworks:"); }, true));
                return;
            }
            if (Asks(n)) AddField(Password, Words.Of("panel.network.password"), password, Connect, Words.Of("panel.network.show"));
            AddChoice(("connect", Words.Of("panel.network.connect"), Connect, true));
        }, "settings", Words.Of("bar.menu.network"), Settings);
    }

    void Connect()
    {
        if (chosen is not { } n || StepOf(n) == WifiStep.Connecting) return;
        bool asks = Asks(n);
        unfit = asks && !WifiNetwork.CanBePassword(password.Text);
        if (unfit) { Refill(); UseKeys(Password); }
        else network.Connect(n, asks ? password.Text : null); // which also draws the page again
    }

    protected override void PageLeft() => password.Clear();

    /// <summary>There is something new to show.</summary>
    public void Update()
    {
        if (Page == null || chosen == null)
        {
            bool first = !filled && HasKeys;
            filled = true;
            Refill();
            if (first) UseKeys(); // there was only the link at the bottom before
            return;
        }
        if (network.Wifi.Networks.FirstOrDefault(n => n.Ssid == chosen.Ssid) is { } now) chosen = now; // if it is out of reach for a moment, the page stays
        WifiStep? step = StepOf(chosen);
        if (step == WifiStep.None)
        {
            network.Forget();
            string name = chosen.Name;
            GoBack();
            Say(Words.Of("panel.network.done", name));
        }
        else if (!network.Wifi.On) GoBack(); // turned off meanwhile
        else
        {
            bool asked = Shows(Password);
            Refill();
            if (!asked && Shows(Password)) UseKeys(Password);
        }
    }
}
