using System.Runtime.InteropServices;
using OpalShell.Core;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace OpalShell.Platform;

/// <summary>
/// The player that Windows' own media keys go to: a music app, or a page in a browser. Windows says when something changes, on
/// threads of its own. Everything but the events can be slow, as the player has to answer: call it from a ShellWorker.
/// </summary>
public sealed class Media : IDisposable
{
    const int MostBytes = 16 << 20;
    static readonly TimeSpan patience = TimeSpan.FromSeconds(3); // for a player that has stopped responding

    readonly GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession? session;
    volatile bool otherSession = true, otherTrack = true;
    string title = "", artist = "", album = "";

    /// <summary>There is something new to read.</summary>
    public event Action? Changed;

    /// <summary>The file with the cover of the current track, or null.</summary>
    public byte[]? Cover { get; private set; }

    public Media()
    {
        manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        manager.CurrentSessionChanged += SessionChanged;
    }

    void SessionChanged(object sender, object args) { otherSession = true; Changed?.Invoke(); }
    void TrackChanged(object sender, object args) { otherTrack = true; Changed?.Invoke(); }
    void StateChanged(object sender, object args) => Changed?.Invoke();

    void Follow(GlobalSystemMediaTransportControlsSession? next)
    {
        if (session is { } old)
        {
            old.MediaPropertiesChanged -= TrackChanged;
            old.PlaybackInfoChanged -= StateChanged;
            old.TimelinePropertiesChanged -= StateChanged;
        }
        session = next;
        if (next == null) return;
        next.MediaPropertiesChanged += TrackChanged;
        next.PlaybackInfoChanged += StateChanged;
        next.TimelinePropertiesChanged += StateChanged;
    }

    /// <summary>What is playing or paused, or null.</summary>
    /// <exception cref="COMException">The player has just closed.</exception>
    /// <exception cref="TimeoutException">The player doesn't answer.</exception>
    public MediaState? Read()
    {
        if (otherSession)
        {
            otherSession = false;
            Follow(manager.GetCurrentSession());
            otherTrack = true;
        }
        if (session is not { } its) return null;
        if (otherTrack)
        {
            otherTrack = false;
            GlobalSystemMediaTransportControlsSessionMediaProperties? track;
            try { track = Wait(its.TryGetMediaPropertiesAsync()); }
            catch { otherTrack = true; throw; } // asked again next time
            (title, artist, album) = (MediaState.Tidy(track?.Title), MediaState.Tidy(track?.Artist), MediaState.Tidy(track?.AlbumTitle));
            Cover = track?.Thumbnail is { } picture ? Load(picture) : null;
        }
        var playback = its.GetPlaybackInfo();
        if (title == "" || playback?.Controls is not { } can || playback.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed) return null;
        var line = its.GetTimelineProperties();
        return new(title, artist, playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            line.EndTime - line.StartTime, line.Position - line.StartTime, line.LastUpdatedTime, playback.PlaybackRate ?? 1)
        {
            Album = album, CanToggle = can.IsPlayPauseToggleEnabled || can.IsPlayEnabled || can.IsPauseEnabled, CanPrevious = can.IsPreviousEnabled, CanNext = can.IsNextEnabled, CanSeek = can.IsPlaybackPositionEnabled,
            CanShuffle = can.IsShuffleEnabled, Shuffle = playback.IsShuffleActive == true, CanRepeat = can.IsRepeatEnabled,
            Repeat = playback.AutoRepeatMode switch { MediaPlaybackAutoRepeatMode.List => MediaRepeat.All, MediaPlaybackAutoRepeatMode.Track => MediaRepeat.One, _ => MediaRepeat.Off },
        };
    }

    static byte[]? Load(IRandomAccessStreamReference picture)
    {
        try
        {
            using var stream = Wait(picture.OpenReadAsync());
            if (stream.Size is 0 or > MostBytes) return null;
            using var reader = new DataReader(stream);
            uint size = (uint)stream.Size, got = Wait(reader.LoadAsync(size));
            var bytes = new byte[got];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception ex) when (ex is COMException or IOException or TimeoutException or UnauthorizedAccessException) { return null; } // music without a cover is fine
    }

    public void Toggle() { if (session is { } its) Wait(its.TryTogglePlayPauseAsync()); }
    public void Previous() { if (session is { } its) Wait(its.TrySkipPreviousAsync()); }
    public void Next() { if (session is { } its) Wait(its.TrySkipNextAsync()); }
    public void Shuffle(bool on) { if (session is { } its) Wait(its.TryChangeShuffleActiveAsync(on)); }
    public void Repeat(MediaRepeat mode)
    {
        if (session is { } its) Wait(its.TryChangeAutoRepeatModeAsync(mode switch { MediaRepeat.All => MediaPlaybackAutoRepeatMode.List, MediaRepeat.One => MediaPlaybackAutoRepeatMode.Track, _ => MediaPlaybackAutoRepeatMode.None }));
    }
    public void Seek(TimeSpan place) { if (session is { } its) Wait(its.TryChangePlaybackPositionAsync((its.GetTimelineProperties().StartTime + place).Ticks)); }

    static T Wait<T>(IAsyncOperation<T> operation) => Task.Run(() => operation.AsTask()).WaitAsync(patience).GetAwaiter().GetResult();
    static uint Wait(DataReaderLoadOperation operation) => Task.Run(() => operation.AsTask()).WaitAsync(patience).GetAwaiter().GetResult();

    public void Dispose()
    {
        manager.CurrentSessionChanged -= SessionChanged;
        Follow(null);
    }
}
