using Xunit;

namespace OpalShell.Core.Tests;

public class SoundTests
{
    static SoundDevice Device(string id = "a", int level = 50, bool muted = false, bool music = true, params SoundApp[] apps) =>
        new(id, "Speakers", SoundKind.Speakers, false, level, muted, music, true, apps);

    [Fact]
    public void An_app_with_several_sounds_is_listed_once()
    {
        var apps = SoundApp.Join([new("C:\\b.exe", "Browser", 30, true), new("c:\\B.exe", "Browser", 80, false), new("C:\\a.exe", "Album", 10, true)]);
        Assert.Equal([new("C:\\a.exe", "Album", 10, true), new SoundApp("C:\\b.exe", "Browser", 80, false)], apps);
    }

    [Fact]
    public void Windows_own_sounds_come_last() =>
        Assert.Equal(["Zither", "Sounds"], SoundApp.Join([new(SoundApp.System, "Sounds", 100, false), new("z", "Zither", 100, false)]).Select(a => a.Name));

    [Fact]
    public void Levels_alone_do_not_need_a_new_drawing()
    {
        var app = new SoundApp("x", "X", 20, false);
        Assert.True(SoundDevice.OnlyLevelsDiffer([Device(apps: app)], [Device(level: 9, apps: app with { Level = 90 })]));
        Assert.True(SoundDevice.OnlyLevelsDiffer([], []));
    }

    [Fact]
    public void Anything_else_does()
    {
        var app = new SoundApp("x", "X", 20, false);
        SoundDevice[] before = [Device(apps: app)];
        Assert.False(SoundDevice.OnlyLevelsDiffer(before, []));
        Assert.False(SoundDevice.OnlyLevelsDiffer(before, [Device("b", apps: app)]));
        Assert.False(SoundDevice.OnlyLevelsDiffer(before, [Device(muted: true, apps: app)]));
        Assert.False(SoundDevice.OnlyLevelsDiffer(before, [Device(music: false, apps: app)]));
        Assert.False(SoundDevice.OnlyLevelsDiffer(before, [Device()]));
        Assert.False(SoundDevice.OnlyLevelsDiffer(before, [Device(apps: app with { Muted = true })]));
    }
}
