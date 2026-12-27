using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;
using Windows.UI.Composition;

namespace OpalShell.App;

/// <summary>What is playing: its cover, title and place, the buttons of the player, and the PC's volume. Opens below the status island.</summary>
sealed class MediaPanel : ControlPanel
{
    const int Art = 72, Pad = 16, Line = 34, Buttons = 48, Words3 = 88;
    const string Slider = "position", Level = "volume";
    readonly MediaStatus media;
    readonly Action<int> set;
    readonly Action<bool> mute;
    readonly DispatcherQueueTimer clock, seek;
    MediaState now;
    MediaCover? cover;
    VolumeState volume;
    (string Before, string Now, string After)? words; // of the song
    ContainerVisual? wordsPlace;
    TextSpot? passed;
    TimeSpan? chosen; // by the user, and the player hasn't followed yet

    static int High(MediaState state, VolumeState volume, bool words) => Pad + Art + 10 + (words ? Words3 : 0) + (state.HasSlider ? Line : 0) + Buttons + (volume.Available ? SliderRow : 0) + 8;

    /// <param name="set">Sets the volume.</param>
    public MediaPanel(Theme theme, double scale, Box below, Box screen, nint cameFrom, MediaStatus media, VolumeState volume, Action<int> set, Action<bool> mute, (string, string, string)? words)
        : base(theme, scale, High(media.State!, volume, words != null), below, screen, cameFrom)
    {
        (this.media, now, cover, this.volume, this.set, this.mute, this.words) = (media, media.State!, media.Cover, volume, set, mute, words);
        DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
        clock = queue.CreateTimer();
        clock.Interval = TimeSpan.FromSeconds(1);
        clock.Tick += (_, _) => Log.Guard(ShowPlace);
        seek = queue.CreateTimer(); // after the user has let go for a moment, or the sound would stutter
        seek.Interval = TimeSpan.FromMilliseconds(250);
        seek.IsRepeating = false;
        seek.Tick += (_, _) => Log.Guard(() =>
        {
            if (Holds(Slider)) { seek.Start(); return; }
            if (chosen is not { } place) return;
            media.Seek(place);
            now = now with { Position = place, At = DateTimeOffset.Now }; // until the player says so itself
            chosen = null;
        });
        Closed += () => { clock.Stop(); seek.Stop(); };
        Pace();
    }

    public override string Title => Words.Of("panel.media");
    protected override int Columns => int.MaxValue;

    /// <summary>Only counts while something moves.</summary>
    void Pace() { if (now.Playing && now.HasSlider) clock.Start(); else clock.Stop(); }

    protected override void Fill()
    {
        Box art = Turn(new(Px(Pad), Px(Pad), Px(Art), Px(Art)));
        if (cover != null)
        {
            SpriteVisual picture = Compositor.Picture(Surfaces, cover.Large);
            picture.Size = new(art.Width, art.Height);
            picture.Offset = new(art.X, art.Y, 0);
            picture.Clip = Compositor.Rounded(picture.Size, Px(10));
            Add(picture);
        }
        else
        {
            Add(Compositor.Plate(art, Px(10), Theme.Label with { A = 0x1C }));
            AddText(MenuBar.Note, 28, art, face: Visuals.Symbols);
        }
        int left = Pad + Art + 14, room = Wide - Pad - left;
        AddText(now.Title, 15, Turn(new(Px(left), Px(Pad + (now.Artist == "" ? 22 : 10)), Px(room), Px(28))), centred: false);
        if (now.Artist != "") AddText(now.Artist, 13, Turn(new(Px(left), Px(Pad + 38), Px(room), Px(24))), centred: false, colour: Theme.Label with { A = 0xB8 });

        int y = Pad + Art + 10;
        wordsPlace = null;
        if (words != null)
        {
            wordsPlace = AddPlace();
            wordsPlace.Offset = new(0, Px(y), 0);
            DrawWords();
            y += Words3;
        }
        passed = null;
        if (now.HasSlider)
        {
            const int time = 48;
            Box start = Turn(new(Px(Pad - 4), Px(y), Px(time - 4), Px(Line))), end = Turn(new(Px(Wide - Pad - time + 4), Px(y), Px(time), Px(Line)));
            passed = new TextSpot(this, Px(12), start);
            AddText(MediaState.Clock(now.Length), 12, end);
            AddSlider(Slider, Words.Of("panel.media.position"), Turn(new(Px(Pad + time - 4), Px(y), Px(Wide - 2 * Pad - 2 * time + 8), Px(Line))), now.PartAt(DateTimeOffset.Now), Choose, part => passed?.Set(MediaState.Clock(Place(part))));
            ShowPlace();
            y += Line;
        }
        const int side = 44, gap = 12;
        int x = (Wide - 5 * side - 4 * gap) / 2; // these are in the same order in every language
        Switch("shuffle", "\uE8B1", Words.Of(now.Shuffle ? "panel.media.shuffle.on" : "panel.media.shuffle.off"), now.CanShuffle, now.Shuffle, () => media.Shuffle(!now.Shuffle));
        Button("previous", "\uE892", Words.Of("panel.media.previous"), now.CanPrevious, media.Previous);
        Button("toggle", now.Playing ? "\uE769" : "\uE768", Words.Of(now.Playing ? "panel.media.pause" : "panel.media.play"), now.CanToggle, media.Toggle);
        Button("next", "\uE893", Words.Of("panel.media.next"), now.CanNext, media.Next);
        Switch("repeat", now.Repeat == MediaRepeat.One ? "\uE8ED" : "\uE8EE", now.Repeat switch { MediaRepeat.All => Words.Of("panel.media.repeat.all"), MediaRepeat.One => Words.Of("panel.media.repeat.one"), _ => Words.Of("panel.media.repeat.off") },
            now.CanRepeat, now.Repeat != MediaRepeat.Off, () => media.Repeat(now.NextRepeat));
        if (volume.Available) AddSliderRow(y + Buttons, Level, Words.Of("panel.volume"), SoundPanel.Symbol(volume), Words.Of(volume.Muted ? "panel.unmute" : "panel.mute"), () => mute(!volume.Muted), volume.Level, set);

        // Only there if the player has it: many don't.
        void Switch(string key, string symbol, string name, bool can, bool on, Action press)
        {
            Box box = new(Px(x), Px(y + 2), Px(side), Px(side));
            x += side + gap;
            if (!can) return;
            int rim = Px(5);
            if (on) Add(Compositor.Plate(new(box.X + rim, box.Y + rim, box.Width - 2 * rim, box.Height - 2 * rim), Px(8), Theme.ActiveIndicator with { A = 255 }));
            AddText(symbol, 16, box, face: Visuals.Symbols, colour: on ? Theme.OnAccent : Theme.Label with { A = 0xB8 });
            AddButton(new(key, name, box, _ => press()));
        }

        void Button(string key, string symbol, string name, bool can, Action press)
        {
            Box box = new(Px(x), Px(y + 2), Px(side), Px(side));
            x += side + gap;
            AddText(symbol, key == "toggle" ? 24 : 18, box, face: Visuals.Symbols, colour: can ? null : Theme.Label with { A = 0x50 });
            if (can) AddButton(new(key, name, box, _ => press()));
        }
    }

    void DrawWords()
    {
        if (wordsPlace == null || words is not { } w) return;
        Visuals.Clear(wordsPlace);
        Put(w.Before, 12, 0, 20, 0x80, 1);
        Put(w.Now, 14, 20, 44, 0xFF, 2);
        Put(w.After, 12, 64, 20, 0x80, 1);

        void Put(string text, int size, int top, int high, byte ink, int lines)
        {
            if (text == "") return;
            Box box = new(Px(Pad), Px(top), Px(Wide - 2 * Pad), Px(high));
            SpriteVisual visual = Compositor.Text(Surfaces, text, Px(size), box.Width, Theme.Label with { A = 255 }, lines: lines);
            visual.Opacity = ink / 255f;
            visual.Centre(box);
            wordsPlace.Children.InsertAtTop(visual);
        }
    }

    /// <summary>Another line is sung, or there are no lyrics now.</summary>
    public void Update((string, string, string)? words)
    {
        if (words == this.words) return;
        bool resize = words == null != (this.words == null);
        this.words = words;
        if (resize) Resize(Wide, High(now, volume, words != null)); else DrawWords();
    }

    /// <summary>Where the slider stands: exactly while the player moves it, and by its value while the user does.</summary>
    TimeSpan Place(int part) => chosen == null && !Holds(Slider) ? now.PositionAt(DateTimeOffset.Now) : now.PlaceOf(part);

    void Choose(int part)
    {
        chosen = now.PlaceOf(part);
        passed?.Set(MediaState.Clock(chosen.Value));
        seek.Stop();
        seek.Start();
    }

    void ShowPlace()
    {
        if (chosen != null || Holds(Slider) || !now.HasSlider) return;
        ShowSlider(Slider, now.PartAt(DateTimeOffset.Now));
        passed?.Set(MediaState.Clock(now.PositionAt(DateTimeOffset.Now)));
    }

    /// <summary>The player has told something new.</summary>
    public void Update()
    {
        if (media.State is not { } next) { Close(true); return; }
        bool sameTrack = (next.Title, next.Artist, next.Length) == (now.Title, now.Artist, now.Length);
        bool same = sameTrack && media.Cover == cover && next with { Position = now.Position, At = now.At, Rate = now.Rate } == now;
        bool resize = High(next, volume, words != null) != High(now, volume, words != null);
        (now, cover) = (next, media.Cover);
        if (!sameTrack) { chosen = null; seek.Stop(); }
        Pace();
        if (resize) Resize(Wide, High(next, volume, words != null)); // which also draws it
        else if (!same) Refill();
        else ShowPlace();
    }

    /// <summary>The volume has changed, here or somewhere else.</summary>
    public void Update(VolumeState state)
    {
        bool resize = state.Available != volume.Available, same = SoundPanel.Symbol(state) == SoundPanel.Symbol(volume) && state.Muted == volume.Muted;
        volume = state;
        if (resize) Resize(Wide, High(now, volume, words != null));
        else if (same || SliderHeld) ShowSlider(Level, state.Level);
        else Refill();
    }

    protected override void Turned(int notches) => StepSlider(Slider, notches * 2);
}
