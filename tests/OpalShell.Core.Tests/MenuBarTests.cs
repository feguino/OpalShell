using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using OpalShell.Core;

public sealed class MenuBarTests
{
    static readonly DateTime Now = new(2026, 12, 26, 14, 5, 30, 500);
    // Not the user's own changes to a region, which would make the tests depend on the PC.
    static CultureInfo Region(string name) => new(name, useUserOverride: false);

    // ---------- items ----------

    [Fact]
    public void Shows_everything_but_the_speeds_and_the_weather_unless_told_otherwise() =>
        Assert.Equal(Enum.GetValues<BarItem>().Select(i => (i, i is not (BarItem.Download or BarItem.Upload or BarItem.Weather))), BarItems.From(null));

    [Fact]
    public void Odd_settings_still_give_every_item_once()
    {
        var items = BarItems.From([new("clock", false), null, new("moon"), new("sound"), new("CLOCK"), new(null), new("app")]);
        Assert.Equal(Enum.GetValues<BarItem>().Order(), items.Select(i => i.Item).Order());
        Assert.Equal((BarItem.App, true), items[0]);
        Assert.Contains((BarItem.Clock, false), items);
        Assert.True(Place(BarItem.Clock) < Place(BarItem.Sound)); // the user's order

        int Place(BarItem item) => items.Select(i => i.Item).ToList().IndexOf(item);
    }

    [Fact]
    public void Order_and_choices_survive_the_file()
    {
        var items = BarItems.Set(BarItems.Move(BarItems.From(null), BarItem.Clock, BarItem.Battery), BarItem.Network, false);
        Assert.Equal([BarItem.App, BarItem.Island, BarItem.Tray, BarItem.Processor, BarItem.Memory, BarItem.Drive, BarItem.Download, BarItem.Upload, BarItem.Weather, BarItem.Keyboard, BarItem.Bluetooth, BarItem.Network, BarItem.Sound, BarItem.Brightness, BarItem.Clock, BarItem.Battery], items.Select(i => i.Item));
        Assert.Equal(items, BarItems.From(BarItems.Write(items)));
    }

    [Theory]
    [InlineData(BarItem.App, BarItem.Clock)]
    [InlineData(BarItem.Island, BarItem.Tray)]
    [InlineData(BarItem.Tray, BarItem.Island)]
    [InlineData(BarItem.Clock, BarItem.Clock)]
    public void The_active_app_and_the_island_keep_their_places(BarItem item, BarItem place) =>
        Assert.Equal(BarItems.From(null), BarItems.Move(BarItems.From(null), item, place));

    [Fact]
    public void An_item_moves_to_where_another_one_is()
    {
        Assert.Equal([BarItem.Processor, BarItem.Memory, BarItem.Drive, BarItem.Download, BarItem.Upload, BarItem.Weather, BarItem.Keyboard, BarItem.Tray, BarItem.Bluetooth], Move(BarItem.Tray, BarItem.Keyboard).Take(9)); // after it
        Assert.Equal([BarItem.Clock, BarItem.Tray, BarItem.Processor], Move(BarItem.Clock, BarItem.Tray).Take(3)); // before it

        IEnumerable<BarItem> Move(BarItem item, BarItem place) => BarItems.Move(BarItems.From(null), item, place).Select(i => i.Item).Skip(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Buttons_of_an_item_move_as_one(bool mirrored)
    {
        BarLayout bar = BarLayout.Create(1000, new(1), ("app", 100), [("t1", 24), ("t2", 24), ("sound", 24), ("clock", 90)], mirrored);
        var all = bar.Movable(key => key switch { "app" => BarItem.App, "sound" => BarItem.Sound, "clock" => BarItem.Clock, _ => BarItem.Tray }, mirrored);
        Assert.Equal([(BarItem.Tray, new DockSlot(856, 48)), (BarItem.Sound, new DockSlot(892, 24)), (BarItem.Clock, new DockSlot(949, 90))], all);
    }

    [Fact]
    public void Preferences_keep_the_bar()
    {
        string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
        try
        {
            Preferences Open() => new(dir, dir, () => false, _ => { });
            Preferences first = Open();
            Assert.False(first.MenuBar);
            Assert.Equal("Ctrl+Alt+B", first.BarShortcut.ToString());
            first.SetMenuBar(true);
            first.SetBarScreen("all");
            first.SetBarShortcut(null);
            first.SetBarItems(BarItems.Set(first.BarItems, BarItem.Tray, false));
            Preferences again = Open();
            Assert.True(again.MenuBar);
            Assert.Equal("all", again.BarScreen);
            Assert.Null(again.BarShortcut);
            Assert.Equal(first.BarItems, again.BarItems);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Settings_from_before_an_item_get_it_where_it_belongs() =>
        Assert.Equal([BarItem.App, BarItem.Island, BarItem.Clock, BarItem.Tray, BarItem.Processor, BarItem.Memory, BarItem.Drive, BarItem.Download, BarItem.Upload, BarItem.Weather, BarItem.Keyboard, BarItem.Bluetooth, BarItem.Network, BarItem.Sound, BarItem.Brightness, BarItem.Battery],
            BarItems.From([new("app"), new("clock"), new("tray"), new("network"), new("sound"), new("battery")]).Select(i => i.Item));

    // ---------- notifications ----------

    [Theory]
    [InlineData("Ana|Lunch at one?", "Ana", "Lunch at one?", "Ana · Lunch at one?")]
    [InlineData("|Done", "Done", "", "Done")]
    [InlineData("Build|two\r\nlines|more", "Build", "two lines more", "Build · two lines more")]
    [InlineData("abc\u202Edef", "abcdef", "", "abcdef")] // can't reverse what follows it
    public void A_notification_has_a_title_and_a_text(string texts, string title, string body, string line)
    {
        Notice notice = Notice.From(1, null, texts.Split('|'), null, Now)!;
        Assert.Equal((title, body, line, ""), (notice.Title, notice.Body, notice.Text, notice.App));
    }

    [Fact]
    public void A_notification_without_text_is_not_shown() => Assert.Null(Notice.From(1, "App", ["", null, "\n"], null, Now));

    [Fact]
    public void Only_the_latest_new_notification_is_shown()
    {
        DateTimeOffset now = Now;
        (uint, DateTimeOffset)[] all = [(1, now), (2, now.AddSeconds(-5)), (3, now.AddSeconds(-2)), (4, now.AddMinutes(-1))];
        Assert.Equal(3u, Notice.Latest(all, new HashSet<uint> { 1 }, now)?.Id);
        Assert.Null(Notice.Latest(all, new HashSet<uint> { 1, 2, 3 }, now)); // the other is old news
        Assert.Null(Notice.Latest([], new HashSet<uint>(), now));
    }

    // ---------- device alerts ----------

    static string[] Devices(DeviceAlerts alerts, long at, params string[] names) => alerts.Devices(names, at).Select(a => $"{a.Event} {a.Name}").ToArray();

    [Fact]
    public void Tells_which_devices_come_and_go()
    {
        var alerts = new DeviceAlerts();
        Assert.Empty(Devices(alerts, 0, "Mouse")); // there from the start
        Assert.Equal(["Connected Headphones"], Devices(alerts, 1000, "Mouse", "Headphones"));
        Assert.Empty(Devices(alerts, 2000, "Headphones", "Mouse", " "));
        Assert.Equal(["Disconnected Headphones", "Disconnected Mouse"], Devices(alerts, 3000));
    }

    [Fact]
    public void A_poor_connection_is_not_told_again_and_again()
    {
        var alerts = new DeviceAlerts();
        Devices(alerts, 0);
        Assert.Single(Devices(alerts, 1000, "Mouse"));
        Assert.Single(Devices(alerts, 2000));
        Assert.Empty(Devices(alerts, 3000, "Mouse"));
        Assert.Empty(Devices(alerts, 4000));
        Assert.Single(Devices(alerts, 61_000, "Mouse"));
    }

    [Fact]
    public void Tells_of_the_power_and_once_of_a_low_battery()
    {
        var alerts = new DeviceAlerts();
        DeviceEvent? Say(int level, bool pluggedIn) => alerts.Battery(level, pluggedIn)?.Event;
        Assert.Null(Say(50, true)); // as it is at first
        Assert.Equal(DeviceEvent.OnBattery, Say(50, false));
        Assert.Null(Say(21, false));
        Assert.Equal(DeviceEvent.LowBattery, Say(20, false));
        Assert.Null(Say(21, false));
        Assert.Null(Say(19, false));
        Assert.Equal(DeviceEvent.PluggedIn, Say(19, true));
        Assert.Equal(DeviceEvent.LowBattery, Say(19, false)); // matters more than the plug
        Assert.Null(new DeviceAlerts().Battery(5, false));
    }

    [Fact]
    public void Tells_where_the_sound_goes()
    {
        var alerts = new DeviceAlerts();
        Assert.Null(alerts.Sound(null));
        Assert.Equal(new DeviceAlert(DeviceEvent.SoundOutput, "Speakers"), alerts.Sound("Speakers"));
        Assert.Null(alerts.Sound("Speakers"));
        Assert.Null(alerts.Sound(null)); // unplugged, with nothing else
        Assert.Equal("Head\u00ADphones", alerts.Sound("\u202EHead\u00ADphones\n")?.Name);
    }

    // ---------- microphone and camera ----------

    [Fact]
    public void Lists_each_app_that_records_once()
    {
        CaptureUses uses = CaptureUses.From([new("", false), new("Zoom", true), new("Zoom", false), new("Zoom\n", false), new("Discord", false)]);
        Assert.Equal(["Discord", "Zoom", ""], uses.Apps()); // an unknown one last
        Assert.Equal(["Zoom"], uses.Apps(camera: true));
        Assert.Equal(["Discord", "Zoom", ""], uses.Apps(camera: false));
        Assert.Equal((true, true, true), (uses.Any, uses.Microphone, uses.Camera));
        Assert.Equal((false, false, false), (CaptureUses.None.Any, CaptureUses.None.Microphone, CaptureUses.None.Camera));
    }

    [Fact]
    public void Tells_when_more_is_recorded()
    {
        CaptureUses one = CaptureUses.From([new("Zoom", false)]), both = CaptureUses.From([new("Zoom", true), new("Zoom", false)]);
        Assert.True(one.IsMoreThan(CaptureUses.None));
        Assert.True(both.IsMoreThan(one));
        Assert.False(one.IsMoreThan(both));
        Assert.True(CaptureUses.From([new("Teams", false)]).IsMoreThan(both)); // another app instead
        Assert.True(both.Same(CaptureUses.From([new("Zoom", false), new("Zoom", true)]))); // in another order
        Assert.False(both.Same(one));
    }

    // ---------- system information ----------

    [Theory]
    [InlineData("""{ }""", "processor memory drive")] // new
    [InlineData("""{ "barItems": [{ "item": "clock" }, { "item": "system" }, { "item": "sound" }], "barMemory": false, "barSpeed": true }""", "processor drive download upload")]
    [InlineData("""{ "barItems": [{ "item": "clock" }, { "item": "system", "on": false }, { "item": "sound" }], "barSpeed": true }""", "")]
    [InlineData("""{ "barProcessor": false, "barSpeed": true }""", "memory drive download upload")]
    [InlineData("""{ "barProcessor": false, "barMemory": false, "barDrive": false }""", "processor memory drive")]
    [InlineData("""{ "barItems": [{ "item": "upload" }, { "item": "system" }, { "item": "drive", "on": false }] }""", "upload processor memory drive")] // the first mention counts
    public void The_system_information_of_older_settings_becomes_separate_items(string file, string shown)
    {
        string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "settings.json"), file);
            Preferences Open() => new(dir, dir, () => false, _ => { });
            Preferences old = Open();
            Assert.Equal(shown, Shown(old));
            Assert.Equal(Enum.GetValues<BarItem>().Order(), old.BarItems.Select(i => i.Item).Order());
            if (file.Contains("clock")) Assert.Equal([BarItem.Clock, .. BarItems.OfSystem], old.BarItems.Select(i => i.Item).SkipWhile(i => i != BarItem.Clock).Take(6)); // where it was
            old.SetBarItems(BarItems.Set(BarItems.Set(old.BarItems, BarItem.Upload, true), BarItem.Processor, false)); // what it says about them no longer counts
            Assert.Equal(old.BarItems, Open().BarItems);
        }
        finally { Directory.Delete(dir, true); }

        static string Shown(Preferences p) => string.Join(" ", p.BarItems.Where(i => i.On && BarItems.OfSystem.Contains(i.Item)).Select(i => i.Item.ToString().ToLowerInvariant()));
    }

    [Fact]
    public void Chooses_what_the_island_shows()
    {
        string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
        try
        {
            Preferences Open() => new(dir, dir, () => false, _ => { });
            Preferences first = Open();
            Assert.Equal((true, true, true, false), (first.BarNotices, first.BarDevices, first.BarCapture, first.BarLyrics));
            first.SetBarNotices(false);
            first.SetBarDevices(false);
            first.SetBarCapture(false);
            first.SetBarLyrics(true);
            Preferences again = Open();
            Assert.Equal((false, false, false, true), (again.BarNotices, again.BarDevices, again.BarCapture, again.BarLyrics));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(100, 200, 150, 300, 50)] // half of the time idle
    [InlineData(100, 200, 200, 300, 0)]
    [InlineData(100, 200, 100, 300, 100)]
    [InlineData(100, 200, 100, 200, 0)] // no time has passed
    [InlineData(100, 200, 50, 300, 0)] // the counter went back
    [InlineData(100, 200, 400, 300, 0)]
    public void The_processor_is_as_busy_as_it_was_not_idle(int idle, int all, int idleNow, int allNow, int expected) =>
        Assert.Equal(expected, SystemLoad.Busy(new((ulong)idle, (ulong)all), new((ulong)idleNow, (ulong)allNow)));

    [Fact]
    public void Memory_and_drive_are_parts_of_what_there_is()
    {
        var load = new SystemLoad(5, 4UL << 30, 16UL << 30, 999, 0);
        Assert.Equal((25, 0), (load.MemoryPart, load.DrivePart)); // a drive that can't be read
        Assert.Equal(16, SystemLoad.Gigabytes(load.Memory));
    }

    // ---------- network speed ----------

    [Fact]
    public void The_speed_is_what_went_through_between_two_readings()
    {
        Guid cable = Guid.NewGuid();
        var before = new NetworkCount(cable, 1000, 500, 10_000);
        Assert.Equal(new NetworkSpeed(2000, 100), NetworkSpeed.Between(before, new(cable, 11_000, 1000, 15_000)));
        Assert.Equal(new NetworkSpeed(0, 0), NetworkSpeed.Between(before, before with { At = 11_000 }));
        Assert.Null(NetworkSpeed.Between(null, before));
        Assert.Null(NetworkSpeed.Between(before, null)); // no connection
        Assert.Null(NetworkSpeed.Between(before, before)); // no time has gone by
        Assert.Null(NetworkSpeed.Between(before, new(Guid.NewGuid(), 11_000, 1000, 15_000))); // another connection
        Assert.Null(NetworkSpeed.Between(before, new(cable, 10, 1000, 15_000))); // counting began again
    }

    [Theory]
    [InlineData(0, "0 KB/s")]
    [InlineData(120 * 1024, "120 KB/s")]
    [InlineData(999.4 * 1024, "999 KB/s")]
    [InlineData(999.6 * 1024, "1.0 MB/s")]
    [InlineData(2.4 * 1024 * 1024, "2.4 MB/s")]
    [InlineData(9.96 * 1024 * 1024, "10 MB/s")]
    [InlineData(1.2 * 1024 * 1024 * 1024, "1.2 GB/s")]
    public void A_speed_has_the_unit_that_keeps_it_short(double speed, string text) => Assert.Equal(text, NetworkSpeed.Text(speed, CultureInfo.InvariantCulture));

    // ---------- keyboard ----------

    [Theory]
    [InlineData("en-US|es-MX", "EN|ES")]
    [InlineData("en-US|en-GB|fr-FR", "EN-US|EN-GB|FR")]
    [InlineData("en-US|en-US", "EN|EN")]
    [InlineData("zh-Hans-CN|zh-Hant-TW", "ZH-CN|ZH-TW")]
    [InlineData("haw-US|", "HAW|MY ")]
    public void A_keyboard_has_a_short_code(string languages, string codes) =>
        Assert.Equal(codes.Split('|'), KeyboardLayout.Codes(languages.Split('|').Select((l, i) => new KeyboardLayout(i + 1, l, "My keys")).ToList()));

    [Theory]
    [InlineData("es-MX", "Latin American", "Español (México), Latin American")]
    [InlineData("fr-FR", "", "Français (France)")]
    [InlineData("", "My keys", "My keys")]
    [InlineData("not a language", "My keys", "My keys")]
    public void A_keyboard_is_named_in_its_own_language(string language, string keys, string name) => Assert.Equal(name, new KeyboardLayout(1, language, keys).FullName);

    [Fact]
    public void A_keyboard_has_its_language_and_its_keys_on_two_lines()
    {
        var known = new KeyboardLayout(1, "es-MX", "Latin American");
        var unknown = new KeyboardLayout(1, "", "My keys");
        Assert.Equal(("Español (México)", "Latin American"), (known.Title, known.Below));
        Assert.Equal(("My keys", ""), (unknown.Title, unknown.Below));
    }

    // ---------- layout ----------

    [Fact]
    public void App_is_at_the_left_and_the_rest_at_the_right()
    {
        BarLayout bar = BarLayout.Create(1000, new(1.5), ("app", 200), [("sound", 50), ("clock", 150)]);
        Assert.Equal(48, bar.Height);
        Assert.Equal(new Box(9, 0, 200, 48), bar.Find("app"));
        Assert.Equal(new Box(841, 0, 150, 48), bar.Find("clock"));
        Assert.Equal("sound", bar.At(840, 47));
        Assert.Null(bar.At(500, 10));
        Assert.Null(bar.Find("tray"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Kinds_of_items_stand_apart(bool mirrored)
    {
        static int GroupOf(string key) => BarItems.GroupOf(Enum.Parse<BarItem>(key));
        BarLayout bar = BarLayout.Create(1000, new(1), null, [("Tray", 24), ("Network", 26), ("Sound", 26), ("Clock", 90)], mirrored, groupOf: GroupOf);
        (string, int)[] expected = [("Tray", 808), ("Network", 842), ("Sound", 868), ("Clock", 904)];
        Assert.Equal(expected.Select(e => mirrored ? 1000 - e.Item2 - bar.Find(e.Item1)!.Value.Width : e.Item2), expected.Select(e => bar.Find(e.Item1)!.Value.X));
        Assert.Equal(["Clock"], BarLayout.Create(130, new(1), null, [("Sound", 26), ("Clock", 90)], groupOf: GroupOf).Cells.Select(c => c.Key)); // the room counts too
    }

    [Fact]
    public void Narrow_bar_shortens_the_app_and_keeps_the_clock()
    {
        BarLayout bar = BarLayout.Create(400, new(1), ("app", 300), [("sound", 50), ("clock", 150)]);
        Assert.Equal(182, bar.Find("app")!.Value.Width);
        BarLayout tiny = BarLayout.Create(190, new(1), ("app", 300), [("sound", 50), ("clock", 150)]);
        Assert.Equal(["clock"], tiny.Cells.Select(c => c.Key));
    }

    [Fact]
    public void Island_is_in_the_middle_while_there_is_room()
    {
        BarLayout bar = BarLayout.Create(1000, new(1), ("app", 200), [("clock", 150)], middle: [("island", 300)]);
        Assert.Equal(new Box(350, 0, 300, 32), bar.Find("island"));
        Assert.Equal(["app", "island", "clock"], bar.Cells.Select(c => c.Key)); // for the keyboard

        bar = BarLayout.Create(1000, new(1), ("app", 500), [("clock", 450)], middle: [("island", 300)]); // moves aside, and the app gets shorter
        Assert.Equal(new Box(238, 0, 300, 32), bar.Find("island"));
        Assert.Equal(new Box(6, 0, 226, 32), bar.Find("app"));

        Assert.Null(BarLayout.Create(300, new(1), ("app", 200), [("clock", 150)], middle: [("island", 300)]).Find("island"));
        Assert.Equal(350, BarLayout.Create(1000, new(1), null, [("clock", 150)], true, [("island", 300)]).Find("island")!.Value.X);
    }

    [Fact]
    public void Bar_buttons_never_overlap()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
            for (int width = 100; width <= 2000; width += 37)
                for (int island = 40; island <= 400; island += 60)
                {
                    var cells = BarLayout.Create(width, new(scale), ("app", 180), [("sound", 40), ("clock", 150)], middle: [("timer", 84), ("island", island)]).Cells;
                    for (int i = 0; i < cells.Count; i++) Assert.True(cells[i].Box.X >= (i == 0 ? 0 : cells[i - 1].Box.Right) && cells[i].Box.Right <= width);
                }
    }

    [Theory]
    [InlineData("", "Sat, Dec 26", true)]
    [InlineData("ddd D MMM   HH:mm", "Sat 26 Dec", true)]
    [InlineData("HH:mm", "", true)]
    [InlineData("HH:mm   ddd", "", false)] // an own one stays whole
    public void The_clock_has_the_time_apart_from_the_date(string format, string date, bool timeOnly)
    {
        var (first, last) = BarClock.Parts(Now, format, Region("en-US"));
        Assert.Equal(date, first);
        Assert.Equal(timeOnly, !last.Contains("   "));
        Assert.Equal(BarClock.Text(Now, format, Region("en-US")), first == "" ? last : $"{first}   {last}");
    }

    // ---------- status island ----------

    [Fact]
    public void Music_goes_on_between_two_reports_of_the_player()
    {
        DateTimeOffset at = new(Now);
        var song = new MediaState("Song", "Band", true, TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(50), at) { CanSeek = true };
        Assert.Equal(60, song.PositionAt(at.AddSeconds(10)).TotalSeconds);
        Assert.Equal(30, song.PartAt(at.AddSeconds(10)));
        Assert.Equal(200, song.PositionAt(at.AddHours(1)).TotalSeconds); // not beyond the end
        Assert.Equal(50, song.PositionAt(at.AddHours(-1)).TotalSeconds); // the PC's clock was changed
        Assert.Equal(50, (song with { Playing = false }).PositionAt(at.AddSeconds(10)).TotalSeconds);
        Assert.Equal(50, (song with { At = default }).PositionAt(at).TotalSeconds); // the player didn't say when
        Assert.Equal(50, (song with { Rate = double.NaN }).PositionAt(at.AddSeconds(10)).TotalSeconds);
        Assert.Equal(100, song.PlaceOf(50).TotalSeconds);
        Assert.True(song.HasSlider);
        Assert.False((song with { Length = default }).HasSlider); // live
        Assert.Equal(0, (song with { Length = default }).PartAt(at));
        Assert.Equal(("Song \u00B7 Band", "Song"), (song.Text, (song with { Artist = "" }).Text));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(187, "3:07")]
    [InlineData(3765, "1:02:45")]
    public void Times_are_short(int seconds, string text) => Assert.Equal(text, MediaState.Clock(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Finds_the_line_that_is_sung()
    {
        Lyrics words = Lyrics.Parse("[ar:Band]\r\n[00:10.50] First\r\n[00:20.00][01:00.00]Again <00:20.50>and\u202E again\r\n[00:30]\r\nno time\r\n[00:05.00] Early")!;
        string At(double seconds) => words[words.IndexAt(TimeSpan.FromSeconds(seconds))];
        Assert.Equal(["", "Early", "First", "Again and again", "", "Again and again"], new[] { 0, 5, 10.5, 29.9, 30, 5000 }.Select(At));
        Assert.Equal(TimeSpan.FromSeconds(5), words.Start(words.IndexAt(TimeSpan.Zero) + 1));
        Assert.Null(words.Start(5));
        Assert.Null(Lyrics.Parse(null));
        Assert.Null(Lyrics.Parse("only words"));
        Assert.Null(Lyrics.Parse("[00:10.00] "));
        Assert.Equal("Hi", Lyrics.FromAnswer("""{ "id": 1, "plainLyrics": "x", "syncedLyrics": "[00:01.00] Hi" }""")?[0]);
        Assert.Null(Lyrics.FromAnswer("""{ "instrumental": true, "syncedLyrics": null }"""));
        Assert.Throws<System.Text.Json.JsonException>(() => Lyrics.FromAnswer("<html>"));
    }

    [Fact]
    public void Asks_for_lyrics_of_songs_only()
    {
        var song = new MediaState("Me & You?", "The B/and", true, TimeSpan.FromSeconds(200.6)) { Album = "One" };
        Assert.Equal("https://lrclib.net/api/get?artist_name=The%20B%2Fand&track_name=Me%20%26%20You%3F&duration=201", Lyrics.Address(song)?.AbsoluteUri);
        Assert.Null(Lyrics.Address(null));
        Assert.Null(Lyrics.Address(song with { Album = "" })); // a video in a browser
        Assert.Null(Lyrics.Address(song with { Artist = "" }));
        Assert.Null(Lyrics.Address(song with { Length = default })); // live
        Assert.Null(Lyrics.Address(song with { Length = TimeSpan.FromHours(2) }));
    }

    [Fact]
    public void Repeat_goes_round()
    {
        var song = new MediaState("Song", "", true);
        Assert.Equal([MediaRepeat.All, MediaRepeat.One, MediaRepeat.Off], new[] { MediaRepeat.Off, MediaRepeat.All, MediaRepeat.One }.Select(r => (song with { Repeat = r }).NextRepeat));
    }

    [Fact]
    public void One_turn_of_the_wheel_is_one_track()
    {
        var wheel = new TrackWheel();
        Assert.Equal(1, wheel.Turn(-2, 1000)); // down: the next one
        Assert.Equal(0, wheel.Turn(-2, 1200)); // a touchpad goes on for a while
        Assert.Equal(0, wheel.Turn(-2, 1450));
        Assert.Equal(-1, wheel.Turn(2, 1750)); // after a pause, up
        Assert.Equal(0, wheel.Turn(-1, 3000)); // half a notch
        Assert.Equal(1, wheel.Turn(-1, 3100));
        Assert.Equal(0, wheel.Turn(-1, 5000));
        Assert.Equal(0, wheel.Turn(-1, 6000)); // the first half is long forgotten
        Assert.Equal(-1, wheel.Turn(6, 7000));
        Assert.Equal(1, new TrackWheel().Turn(-2, 0)); // the PC has just started
    }

    [Fact]
    public void Timer_stays_when_there_is_no_room_for_the_music()
    {
        BarLayout bar = BarLayout.Create(1000, new(1), null, [("clock", 150)], middle: [("timer", 84), ("island", 300)]);
        Assert.Equal((new Box(305, 0, 84, 32), new Box(395, 0, 300, 32)), (bar.Find("timer"), bar.Find("island")));
        bar = BarLayout.Create(400, new(1), null, [("clock", 150)], middle: [("timer", 84), ("island", 300)]);
        Assert.Equal((84, 142), (bar.Find("timer")!.Value.Width, bar.Find("island")!.Value.Width));
        bar = BarLayout.Create(300, new(1), null, [("clock", 150)], middle: [("timer", 84), ("island", 300)]);
        Assert.Equal(["timer", "clock"], bar.Cells.Select(c => c.Key));
    }

    [Fact]
    public void Timer_counts_down_pauses_and_ends()
    {
        Countdown t = Countdown.Start(TimeSpan.FromMinutes(5), 1000);
        Assert.Equal(("5:00", "5:00", "4:59"), (t.Text(1000), t.Text(1999), t.Text(2000)));
        Assert.Equal((1000, 1, 1000), (t.UntilNextSecond(1000), t.UntilNextSecond(1999), t.UntilNextSecond(2000)));
        Countdown paused = t.Pause(61_000);
        Assert.Equal(("4:00", "4:00"), (paused.Text(61_000), paused.Text(999_000)));
        Assert.Equal(0.8, paused.Part(0));
        Countdown on = paused.Resume(999_000);
        Assert.Equal("3:00", on.Text(1_059_000));
        Assert.False(on.IsOver(999_000 + 239_999));
        Assert.True(on.IsOver(999_000 + 240_000));
        Assert.Equal("0:00", on.Text(long.MaxValue / 2)); // the PC was asleep
        Assert.Same(on, on.Resume(0));
        Assert.False(on.Pause(long.MaxValue / 2).Paused); // nothing left to pause
    }

    [Fact]
    public void Timer_can_get_more_time_but_not_more_than_a_day()
    {
        Countdown t = Countdown.Start(TimeSpan.FromMinutes(1), 0);
        Assert.Equal("1:30", t.Add(TimeSpan.FromMinutes(1), 30_000).Text(30_000));
        Assert.Equal("1:30", t.Pause(30_000).Add(TimeSpan.FromMinutes(1), 90_000).Text(500_000));
        Assert.Equal("1:00", t.Add(TimeSpan.FromMinutes(1), 90_000).Text(90_000)); // after it was over
        Assert.Equal("24:00:00", Countdown.Start(TimeSpan.FromDays(1), 0).Add(TimeSpan.FromMinutes(1), 0).Text(0));
    }

    [Theory]
    [InlineData("", 0, "")]
    [InlineData("", 7, "7")]
    [InlineData("2", 5, "25")]
    [InlineData("144", 0, "1440")]
    [InlineData("144", 1, "144")]
    [InlineData("1440", 9, "1440")]
    public void Minutes_can_be_typed(string typed, int digit, string expected) => Assert.Equal(expected, Countdown.Type(typed, digit));

    // ---------- clock and calendar ----------

    [Theory]
    [InlineData("en-US", "Sat, Dec 26", "2:05 PM")]
    [InlineData("en-GB", "Sat 26 Dec", "14:05")]
    [InlineData("fr-FR", "Sam 26 déc", "14:05")]
    [InlineData("de-DE", "Sa 26 Dez", "14:05")]
    public void Clock_follows_the_region(string region, string date, string time)
    {
        Assert.Equal(date, Plain(BarClock.Date(Now, Region(region))));
        Assert.Equal(time, Plain(BarClock.Time(Now, Region(region))));

        // Windows versions differ in kinds of spaces and in dots after short names.
        static string Plain(string text) => text.Replace('\u202F', ' ').Replace('\u00A0', ' ').Replace(".", "");
    }

    [Theory]
    [InlineData("en-US", "ddd D MMM, yy | hh:mm A", "Sat 26 Dec, 26 | 02:05 PM")]
    [InlineData("en-US", "DD/MM/YYYY HH:mm", "26/12/2026 14:05")]
    [InlineData("en-US", "h:m a", "2:5 pm")]
    [InlineData("en-US", "D", "26")]
    [InlineData("en-US", "[day] D [", "day 26 [")]
    [InlineData("en-US", "\\ \"H\" '%' HH:mm:ss", "\\ \"14\" '%' 14:05:ss")]
    [InlineData("fr-FR", "dddd D MMMM", "Samedi 26 décembre")]
    [InlineData("pl-PL", "D MMMM", "26 grudnia")] // another form of the name than in "grudzień 2026"
    [InlineData("pl-PL", "MMMM", "Grudzień")]
    [InlineData("fr-FR", "h A", "2 PM")]
    public void Date_format_can_be_chosen(string region, string format, string expected) => Assert.Equal(expected, BarClock.Text(Now, format, Region(region)));

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("[ ]")]
    public void Without_a_format_the_region_decides(string format) =>
        Assert.Equal($"{BarClock.Date(Now, Region("en-US"))}   {BarClock.Time(Now, Region("en-US"))}", BarClock.Text(Now, format, Region("en-US")));

    [Theory]
    [InlineData("en-US")]
    [InlineData("ar-SA")]
    [InlineData("ja-JP")]
    public void Ready_made_formats_work_everywhere(string region)
    {
        Assert.All(BarClock.Formats.Append(BarClock.Example), f =>
        {
            Assert.Equal(f, BarClock.Clean(f));
            Assert.NotEqual("", BarClock.Text(Now, f, Region(region)).Trim());
        });
        Assert.Equal(60, BarClock.Clean("\n" + new string('D', 99)).Length);
    }

    [Fact]
    public void Clock_wakes_up_just_after_the_minute()
    {
        DateTime next = Now.AddMilliseconds(BarClock.UntilNextMinute(Now));
        Assert.Equal(6, next.Minute);
        Assert.Equal(0, next.Second);
    }

    [Theory]
    [InlineData("en-US", 29, DayOfWeek.Sunday)]
    [InlineData("fr-FR", 30, DayOfWeek.Monday)]
    public void Calendar_starts_on_the_regions_first_day(string region, int first, DayOfWeek day)
    {
        CalendarMonth month = CalendarMonth.Create(Now, 0, Region(region));
        Assert.Equal(42, month.Days.Count);
        Assert.Equal((first.ToString(), day, false), (month.Days[0].Text, month.Days[0].Date.DayOfWeek, month.Days[0].InMonth));
        Assert.Equal(26, month.Days.Single(d => d.Today).Date.Day);
        Assert.Equal(31, month.Days.Count(d => d.InMonth));
    }

    [Theory]
    [InlineData(DayOfWeek.Sunday, "S", 29)]
    [InlineData(DayOfWeek.Monday, "M", 30)]
    [InlineData(DayOfWeek.Saturday, "S", 28)]
    public void Calendar_can_start_on_another_day(DayOfWeek first, string name, int day)
    {
        foreach (string region in new[] { "en-US", "en-GB" })
        {
            CalendarMonth month = CalendarMonth.Create(Now, 0, Region(region), first);
            Assert.Equal((first, day), (month.Days[0].Date.DayOfWeek, month.Days[0].Date.Day));
            Assert.StartsWith(name, month.Weekdays[0]);
        }
    }

    [Theory]
    [InlineData(-10, 28)] // February 2026
    [InlineData(2, 28)]
    [InlineData(14, 29)] // February 2028
    public void Calendar_goes_to_other_months(int months, int days)
    {
        CalendarMonth month = CalendarMonth.Create(new(2026, 12, 31), months, Region("en-US"));
        Assert.Equal(days, month.Days.Count(d => d.InMonth));
        Assert.DoesNotContain(month.Days, d => d.Today);
    }

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    [InlineData("th-TH")]
    [InlineData("he-IL")]
    [InlineData("ja-JP")]
    public void Other_calendars_work_as_far_as_one_can_go(string region)
    {
        foreach (int months in new[] { 0, 1, -1, CalendarMonth.Furthest, -CalendarMonth.Furthest })
        {
            CalendarMonth month = CalendarMonth.Create(Now, months, Region(region));
            Assert.Equal(1, month.Days.Count(d => d.InMonth && d.Text == 1.ToString(Region(region))));
            Assert.InRange(month.Days.Count(d => d.InMonth), 28, 32);
        }
    }

    // ---------- windows ----------

    [Theory]
    [InlineData(2, 1, false, 2)]
    [InlineData(9, 1, false, 1)] // a menu, or the bar itself
    [InlineData(9, 1, true, 0)] // the desktop
    [InlineData(9, 7, false, 0)] // closed
    public void Active_app_stays_until_another_one_or_the_desktop_is_used(int front, int last, bool desktop, int expected) =>
        Assert.Equal(expected, (int)(AppWindow.InUse([new(1, "a"), new(2, "b")], front, last, desktop)?.Handle ?? 0));


    [Fact]
    public void Window_keeps_its_place_on_another_screen()
    {
        Box from = new(0, 32, 1920, 1048), to = new(1920, -476, 1080, 1920);
        Assert.Equal(new Box(1920, -476, 800, 600), Screen.Carry(new(0, 32, 800, 600), from, to));
        Assert.Equal(new Box(2200, 844, 800, 600), Screen.Carry(new(1120, 480, 800, 600), from, to));
        Box large = Screen.Carry(new(-8, 24, 1936, 1064), from, to);
        Assert.Equal((1920, 1080), (large.X, large.Width));
    }

    // ---------- tray icons ----------

    const uint Callback = 1, Icon = 2, Tip = 4, State = 8, Id = 0x20;

    static byte[] Bytes(TrayAction action, uint window, uint number, uint flags = 0, uint callback = 0, uint icon = 0, string tip = "", bool hidden = false, uint version = 0, Guid id = default)
    {
        var data = new byte[1484];
        void Put(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        Put(0, 0x34753423); Put(4, (uint)action); Put(8, 956); Put(12, window); Put(16, number); Put(20, flags); Put(24, callback); Put(28, icon);
        Encoding.Unicode.GetBytes(tip, data.AsSpan(32, 256));
        Put(288, hidden ? 1u : 0); Put(292, 1); Put(808, version);
        id.TryWriteBytes(data.AsSpan(944));
        return data;
    }

    static TrayMessage Message(TrayAction action, uint window, uint number, uint flags = 0, uint callback = 0, uint icon = 0, string tip = "", bool hidden = false, uint version = 0, Guid id = default) =>
        TrayMessage.Read(Bytes(action, window, number, flags, callback, icon, tip, hidden, version, id))!;

    [Fact]
    public void Tray_icon_comes_changes_and_goes()
    {
        var list = new TrayList();
        list.Apply(Message(TrayAction.Add, 10, 5, Callback | Icon | Tip, 0x8001, 77, "Backup\r\nUp to date"));
        list.Apply(Message(TrayAction.SetVersion, 10, 5, version: 4));
        TrayIcon icon = list.Apply(Message(TrayAction.Change, 10, 5, Icon, icon: 78))!;
        Assert.Equal(("Backup", 0x8001u, 78u, 4u), (icon.Name, icon.Callback, icon.Icon, icon.Version));
        Assert.True(list.Apply(Message(TrayAction.Change, 10, 5, State, hidden: true))!.Hidden);
        list.Apply(Message(TrayAction.Remove, 10, 5));
        Assert.Empty(list.Icons);
    }

    [Fact]
    public void Icon_with_an_id_is_found_without_its_window()
    {
        Guid id = Guid.NewGuid();
        var list = new TrayList();
        list.Apply(Message(TrayAction.Add, 10, 0, Id | Tip, tip: "One", id: id));
        list.Apply(Message(TrayAction.Change, 0, 0, Id | Tip, tip: "Two", id: id));
        Assert.Equal((10u, "Two"), (list.Icons.Single().Window, list.Icons.Single().Tip));
        list.Apply(Message(TrayAction.Add, 20, 0, Id, id: id)); // started again
        Assert.Equal(20u, list.Icons.Single().Window);
        list.Apply(Message(TrayAction.Remove, 0, 0, Id, id: id));
        Assert.Empty(list.Icons);
    }

    [Fact]
    public void Nonsense_adds_nothing()
    {
        var list = new TrayList();
        Assert.Null(TrayMessage.Read([]));
        Assert.Null(TrayMessage.Read(Bytes(TrayAction.Add, 1, 1).AsSpan(0, 963)));
        Assert.Null(TrayMessage.Read(Bytes((TrayAction)9, 1, 1)));
        Assert.Null(TrayMessage.Read(new byte[2000]));
        list.Apply(Message(TrayAction.Add, 0, 1, Icon)); // no window to tell of clicks
        list.Apply(Message(TrayAction.SetVersion, 1, 1, version: 4));
        list.Apply(Message(TrayAction.Add, 1, 1, Id, id: new("7820AE73-23E3-4229-82C1-E41CB67D5B9C"))); // Windows' own sound icon
        Assert.Empty(list.Icons);
        for (uint i = 0; i < 1000; i++) list.Apply(Message(TrayAction.Add, 1, i, Icon));
        Assert.InRange(list.Icons.Count, 1, 300);
        Assert.Equal(128, Message(TrayAction.Add, 1, 1, Tip, tip: new string('x', 128)).Tip!.Length); // with no end
    }

    [Fact]
    public void Icons_of_ended_programs_are_dropped()
    {
        var list = new TrayList();
        list.Apply(Message(TrayAction.Add, 1, 1));
        list.Apply(Message(TrayAction.Add, 2, 1));
        Assert.True(list.Sweep(w => w == 2));
        Assert.False(list.Sweep(w => w == 2));
        Assert.Equal(2u, list.Icons.Single().Window);
    }

    [Fact]
    public void Clicks_are_told_in_the_way_the_program_expects()
    {
        var old = new TrayIcon("a", 1, 7, default);
        Assert.Equal((7u, 0x202u), old.Message(0x202, 100, 20));
        Assert.Equal((100u | 0xFFF6u << 16, 0x202u | 7u << 16), (old with { Version = 4 }).Message(0x202, 100, -10));
    }
}
