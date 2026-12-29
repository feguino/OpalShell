using System.Net;
using System.Net.Http.Headers;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Reads calendars from links that the user has added. A link works like a password, so it is never written to the log.</summary>
public sealed class OnlineCalendar : IDisposable
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(60);

    // Another address is only followed if it is secure too.
    readonly HttpClient http = new(new SocketsHttpHandler { MaxAutomaticRedirections = 5, UseCookies = false, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan };
    readonly CancellationTokenSource closed = new();

    public OnlineCalendar() => http.DefaultRequestHeaders.UserAgent.ParseAdd(Updates.Client);

    /// <param name="version">What came with the last answer, to be told if nothing has changed since. Or null.</param>
    /// <returns>The appointments, or null if nothing has changed, and the version.</returns>
    /// <exception cref="FormatException">It isn't a calendar.</exception>
    /// <remarks>For the other exceptions, see IsExpected.</remarks>
    public async Task<(CalendarRead? Read, string? Version)> Read(Uri address, DateTime from, DateTime to, TimeZoneInfo here, string? version = null)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        end.CancelAfter(patience);
        using var question = new HttpRequestMessage(HttpMethod.Get, address);
        if (version != null && EntityTagHeaderValue.TryParse(version, out EntityTagHeaderValue? tag)) question.Headers.IfNoneMatch.Add(tag);
        using HttpResponseMessage answer = await http.SendAsync(question, HttpCompletionOption.ResponseHeadersRead, end.Token).ConfigureAwait(false);
        if (answer.StatusCode == HttpStatusCode.NotModified && version != null) return (null, version);
        answer.EnsureSuccessStatusCode();
        if (answer.Content.Headers.ContentLength > CalendarFile.MostBytes) throw new IOException("The calendar is too large.");
        using var all = new MemoryStream();
        using (Stream stream = await answer.Content.ReadAsStreamAsync(end.Token).ConfigureAwait(false))
        {
            var part = new byte[1 << 16];
            for (int got; (got = await stream.ReadAsync(part, end.Token).ConfigureAwait(false)) > 0; all.Write(part, 0, got))
                if (all.Length + got > CalendarFile.MostBytes) throw new IOException("The calendar is too large."); // counted after it is unpacked
        }
        all.Position = 0;
        using var text = new StreamReader(all);
        return (CalendarFile.Read(text, from, to, here), answer.Headers.ETag?.ToString());
    }

    /// <summary>What can go wrong with the network or the answer, and is no fault in OpalShell.</summary>
    public static bool IsExpected(Exception ex) => ex is HttpRequestException or OperationCanceledException or IOException or FormatException or ObjectDisposedException;

    /// <summary>For the log: the message itself could name the service.</summary>
    public static string Describe(Exception ex) => ex is HttpRequestException { StatusCode: { } status } ? $"the service answers {(int)status}" : ex.GetType().Name;

    /// <summary>The service answers, but not to this link.</summary>
    public static bool Refuses(Exception ex) => ex is HttpRequestException { StatusCode: >= HttpStatusCode.Moved and < HttpStatusCode.InternalServerError and not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests) };

    public void Dispose()
    {
        closed.Cancel();
        http.Dispose();
    }
}
