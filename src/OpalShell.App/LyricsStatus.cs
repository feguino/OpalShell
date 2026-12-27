using System.Net;
using System.Text.Json;
using OpalShell.Core;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The words of the song that is playing. This is the only part of OpalShell that uses the internet, and it exists only while
/// the user has turned it on. What it has found is kept in memory, and no title is written to the log.
/// </summary>
sealed class LyricsStatus : IDisposable
{
    const int MostKnown = 50;
    static readonly TimeSpan pause = TimeSpan.FromMinutes(1), longPause = TimeSpan.FromMinutes(5);

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1 << 20 };
    readonly DispatcherQueueTimer ask, next;
    readonly Action changed;
    readonly Dictionary<Uri, Lyrics?> known = []; // null: the service has none
    MediaState? state;
    Uri? address, asked; // of this track; the one that is being asked for
    Lyrics? lyrics;
    int line = -1;
    long quietUntil;
    bool disposed;

    /// <param name="changed">Called when there is another line to show.</param>
    public LyricsStatus(Action changed)
    {
        this.changed = changed;
        http.DefaultRequestHeaders.UserAgent.ParseAdd(Updates.Client); // the service asks for a name and an address
        ask = queue.CreateTimer();
        ask.Interval = TimeSpan.FromSeconds(2); // nothing is sent for tracks that are skipped
        ask.IsRepeating = false;
        ask.Tick += (_, _) => Log.Guard(Ask);
        next = queue.CreateTimer();
        next.IsRepeating = false;
        next.Tick += (_, _) => Log.Guard(ShowLine);
    }

    /// <summary>The line that is being sung, empty in between. Null without lyrics.</summary>
    public string? Line => lyrics?[line];

    /// <summary>With the lines before and after it.</summary>
    public (string Before, string Now, string After)? Lines => lyrics is { } l ? (l[line - 1], l[line], l[line + 1]) : null;

    /// <summary>The player has told something new.</summary>
    public void Follow(MediaState? now)
    {
        state = now;
        Uri? its = Lyrics.Address(now);
        if (its != address)
        {
            address = its;
            ask.Stop();
            Use(its == null ? null : known.GetValueOrDefault(its));
        }
        else ShowLine();
        if (its != null && now!.Playing && !known.ContainsKey(its) && asked != its && !ask.IsRunning && Environment.TickCount64 >= quietUntil) ask.Start();
    }

    void Use(Lyrics? found)
    {
        bool same = found == lyrics;
        (lyrics, line) = (found, -1);
        ShowLine();
        if (!same) changed();
    }

    /// <summary>Finds the line of now, and waits for the next one.</summary>
    void ShowLine()
    {
        next.Stop();
        if (disposed || lyrics == null || state is not { } now) return;
        TimeSpan at = now.PositionAt(DateTimeOffset.Now);
        int its = lyrics.IndexAt(at);
        if (now.Playing && lyrics.Start(its + 1) is { } start)
        {
            double left = (start - at).TotalMilliseconds / (now.Rate is > 0 and < 100 ? now.Rate : 1);
            next.Interval = TimeSpan.FromMilliseconds(Math.Clamp(left, 20, 3_600_000));
            next.Start();
        }
        if (its == line) return;
        line = its;
        changed();
    }

    void Ask()
    {
        if (disposed || address is not { } its || state is not { Playing: true }) return;
        asked = its;
        Task.Run(async () =>
        {
            Lyrics? found = null;
            TimeSpan wait = default;
            try
            {
                using HttpResponseMessage answer = await http.GetAsync(its);
                if (answer.IsSuccessStatusCode) found = Lyrics.FromAnswer(await answer.Content.ReadAsStringAsync());
                else if (answer.StatusCode != HttpStatusCode.NotFound)
                {
                    wait = answer.Headers.RetryAfter?.Delta is { } wanted && wanted > longPause ? wanted : longPause;
                    Log.Write($"lyrics: the service answers {(int)answer.StatusCode}");
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or IOException)
            {
                wait = pause;
                if (!disposed) Log.Write($"lyrics: {ex.GetType().Name}"); // its message could name the song
            }
            queue.TryEnqueue(() => Log.Guard(() => Answered(its, found, wait)));
        });
    }

    /// <param name="wait">Above zero if it didn't work: ask nothing for so long.</param>
    void Answered(Uri its, Lyrics? found, TimeSpan wait)
    {
        if (disposed) return;
        if (asked == its) asked = null;
        if (wait > TimeSpan.Zero) { quietUntil = Environment.TickCount64 + (long)wait.TotalMilliseconds; return; }
        if (known.Count >= MostKnown) known.Clear();
        known[its] = found;
        if (its == address) Use(found);
    }

    public void Dispose()
    {
        disposed = true;
        ask.Stop();
        next.Stop();
        http.Dispose(); // which also ends what is under way
    }
}
