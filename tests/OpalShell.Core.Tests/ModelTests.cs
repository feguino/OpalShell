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

    [Fact]
    public void Click_launches_activates_minimises_or_cycles()
    {
        Assert.Equal(new(ClickKind.Launch), DockModel.Click(new("a", true, [], false), 9));
        Assert.Equal(new(ClickKind.Activate, 1), DockModel.Click(new("a", true, [1, 2], false), 9));
        Assert.Equal(new(ClickKind.Minimize, 1), DockModel.Click(new("a", true, [1], true), 1));
        Assert.Equal(new(ClickKind.Activate, 3), DockModel.Click(new("a", true, [1, 2, 3], true), 1));
    }
}
