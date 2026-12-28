using OpalShell.Core;

public class ModelTests
{
    [Fact]
    public void Pins_match_windows_ignoring_case()
    {
        var m = new DockModel([@"C:\Windows\explorer.exe", "b.exe"]);
        Assert.True(m.Update([new(1, @"C:\WINDOWS\Explorer.EXE")], 1));
        Assert.Equal(2, m.Items.Count);
        Assert.True(m.Items[0] is { Running: true, Active: true, Pinned: true });
        Assert.False(m.Items[1].Running);
    }

    [Fact]
    public void Unpinned_apps_keep_their_order_when_focus_changes()
    {
        var m = new DockModel(["pin"]);
        m.Update([new(1, "a"), new(2, "b")], 1);
        Assert.False(m.Update([new(2, "b"), new(1, "a")], 2));
        Assert.Equal(["pin", "a", "b"], m.Items.Select(i => i.Target));
        Assert.True(m.Items[2].Active);
    }

    [Fact]
    public void Closed_unpinned_app_leaves_the_dock()
    {
        var m = new DockModel([]);
        m.Update([new(1, "a")], 1);
        Assert.True(m.Update([], 0));
        Assert.Empty(m.Items);
    }

    const string Code = @"C:\Apps\Code.exe", CodePin = @"shell:AppsFolder\Code";

    static string Show(DockModel m) => string.Join(" ", m.Items.Select(i => $"{(i.Pinned ? "*" : "")}{i.Target}:{string.Join(",", i.Windows)}"));

    [Fact]
    public void Start_menu_pin_takes_its_programs_windows()
    {
        var m = new DockModel([CodePin, "b"]);
        m.Update([new(1, Code), new(2, "c")], 1);
        Assert.Equal($"*{CodePin}: *b: {Code}:1 c:2", Show(m)); // not known yet
        Assert.True(m.SetProgram(CodePin, Code.ToUpperInvariant()));
        Assert.Equal($"*{CodePin}:1 *b: c:2", Show(m));
        Assert.True(m.Items[0].Active);
        Assert.False(m.SetProgram(CodePin, Code));
        Assert.False(m.Update([new(3, Code), new(1, Code), new(2, "c")], 3));
        Assert.Equal($"*{CodePin}:3,1 *b: c:2", Show(m));
    }

    [Fact]
    public void Exact_pin_comes_before_a_start_menu_pin()
    {
        var m = new DockModel([CodePin, Code]);
        m.SetProgram(CodePin, Code);
        m.Update([new(1, Code)], 1);
        Assert.Equal($"*{CodePin}: *{Code}:1", Show(m));
        m.Unpin(Code);
        Assert.Equal($"*{CodePin}:1", Show(m));
        m.Pin(Code);
        Assert.Equal($"*{CodePin}: *{Code}:1", Show(m));
    }

    [Fact]
    public void Unpinned_start_menu_app_stays_while_it_runs()
    {
        var m = new DockModel(["a", CodePin]);
        m.SetProgram(CodePin, Code);
        m.Update([new(1, Code), new(2, "c")], 1);
        m.Unpin(CodePin);
        Assert.Equal($"*a: c:2 {Code}:1", Show(m));

        m.SetPins([CodePin]);
        Assert.Equal($"*{CodePin}:1 c:2", Show(m));
        m.SetPins(["a"]);
        Assert.Equal($"*a: {Code}:1 c:2", Show(m));
        m.Update([], 0);
        Assert.Equal("*a:", Show(m));
    }

    [Fact]
    public void Program_found_during_a_drag_counts_from_the_next_update()
    {
        var m = new DockModel(["a", CodePin]);
        AppWindow[] windows = [new(1, Code)];
        m.Update(windows, 1);
        m.BeginDrag("a");
        Assert.False(m.SetProgram(CodePin, Code));
        Assert.Equal(3, m.Items.Count);
        m.EndDrag(true);
        Assert.True(m.Update(windows, 1));
        Assert.Equal($"*a: *{CodePin}:1", Show(m));
    }

    [Fact]
    public void Dropped_things_are_pinned_where_they_land()
    {
        var m = new DockModel(["a", CodePin, "b"]);
        m.Update([new(1, "x")], 1);
        m.PinAt(1, ["n1", "n2", "N1"]);
        Assert.Equal(["a", "n1", "n2", CodePin, "b"], m.Pins);
        m.PinAt(5, ["a"]); // already pinned: moves
        Assert.Equal(["n1", "n2", CodePin, "b", "a"], m.Pins);
        m.PinAt(0, ["x"]); // was running unpinned
        Assert.Equal("*x:1", Show(m).Split(' ')[0]);
        Assert.Equal(m.Pins.Count, m.Items.Count);
        m.SetProgram(CodePin, Code);
        m.PinAt(0, [Code]); // the same app under its other name
        Assert.Equal([CodePin, "x", "n1", "n2", "b", "a"], m.Pins);
        m.BeginDrag("a");
        m.PinAt(0, ["z"]);
        Assert.DoesNotContain("z", m.Pins);
    }

    [Fact]
    public void Separators_are_pins_of_their_own()
    {
        var m = new DockModel(["a", "b"]);
        for (int i = 0; i < 2; i++) m.PinAt(1, [PinTarget.NewSeparator(m.Pins)]);
        Assert.Equal(4, m.Pins.Count);
        Assert.Equal([false, true, true, false], m.Pins.Select(PinTarget.IsSeparator));
        Assert.All(m.Pins.Skip(1).Take(2), p => Assert.True(Profile.Allowed(p)));
        string first = m.Pins[1];
        m.Unpin(first);
        Assert.Equal(first, PinTarget.NewSeparator(m.Pins)); // its name is free again
        Assert.False(PinTarget.IsSeparator("opalshell:separator:"));
        Assert.False(PinTarget.IsSeparator("opalshell:separator:x"));
    }

    [Theory]
    [InlineData(38, 0, -1)]  // the middle of the first icon
    [InlineData(95, -1, 2)]  // the middle of one that opens nothing, just right of its center
    [InlineData(92, -1, 1)]
    [InlineData(66, -1, 1)]  // between two
    [InlineData(-5, -1, 0)]
    [InlineData(999, -1, 2)] // after the running apps: still last among the pins
    [InlineData(160, 2, -1)] // a running app
    public void Drops_open_on_an_icon_and_pin_beside_it(double x, int item, int insert)
    {
        var layout = new DockLayout(2, 1, 46, 10, 10); // centers 38, 94 and 160
        Assert.Equal((item, insert), layout.Drop(x, 2, i => i != 1));
        Assert.Equal(66, layout.Before(1));
    }

    [Theory]
    [InlineData("shell:AppsFolder\\Code", null, "SHELL:AppsFolder\\code")] // exactly this one
    [InlineData("shell:AppsFolder\\Other", Code, "SHELL:AppsFolder\\code")] // another entry for the same program
    [InlineData("shell:AppsFolder\\Chat", @"C:\Chat\app-2.0\chat.exe", @"C:\Chat\app-1.0\chat.exe")] // pinned as its program, in an older version
    [InlineData("shell:AppsFolder\\Other", null, null)]
    [InlineData("shell:AppsFolder\\Other", @"C:\other.exe", null)]
    public void Finds_the_pin_of_an_app_under_its_other_names(string target, string? program, string? pin)
    {
        var model = new DockModel([@"C:\Chat\app-1.0\chat.exe", "SHELL:AppsFolder\\code"]);
        model.SetProgram("shell:AppsFolder\\code", Code);
        Assert.Equal(pin, model.PinOf(target, program));
    }

    [Theory]
    [InlineData(Code, null, true)]
    [InlineData(Code, "", true)]
    [InlineData(Code, "--source-shortcut-location=start-menu", true)]
    [InlineData(Code, "--source-shortcut-location=start-menu --app-id=x", false)]
    [InlineData(Code, "/k setup.bat", false)]
    [InlineData(@"C:\Windows\system32\eventvwr.msc", null, false)]
    [InlineData("https://example.com/a.exe", null, false)]
    [InlineData("::{52205FD8-5DFB-447D-801A-D0B52F2E83E1}", null, false)]
    [InlineData(null, null, false)]
    public void Only_plain_links_name_a_program(string? path, string? arguments, bool known) =>
        Assert.Equal(known ? path : null, StartLink.Program(path, arguments));

    [Fact]
    public void Click_launches_activates_minimizes_or_cycles()
    {
        Assert.Equal(new(ClickKind.Launch), DockModel.Click(new("a", true, [], false), 9));
        Assert.Equal(new(ClickKind.Activate, 1), DockModel.Click(new("a", true, [1, 2], false), 9));
        Assert.Equal(new(ClickKind.Minimize, 1), DockModel.Click(new("a", true, [1], true), 1));
        Assert.Equal(new(ClickKind.Activate, 3), DockModel.Click(new("a", true, [1, 2, 3], true), 1));
    }
}
