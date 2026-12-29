using System.Net;
using System.Text.Json;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>The service that knows the weather. It is asked only for what the user has turned on or is looking for.</summary>
public sealed class OpenMeteo : IDisposable
{
    readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1 << 20 };

    public OpenMeteo() => http.DefaultRequestHeaders.UserAgent.ParseAdd(Updates.Client);

    /// <exception cref="HttpRequestException">It can't be reached, or refuses. The status says which.</exception>
    /// <exception cref="JsonException">It answers something else.</exception>
    public async Task<WeatherReport> Forecast(WeatherPlace place) => WeatherReport.FromAnswer(await Ask(WeatherReport.Forecast(place)).ConfigureAwait(false));

    /// <summary>Places with this name. The exceptions are the same.</summary>
    public async Task<IReadOnlyList<WeatherPlace>> Search(string name, string language) => WeatherReport.Places(await Ask(WeatherReport.Search(name, language)).ConfigureAwait(false));

    async Task<string> Ask(Uri address)
    {
        using HttpResponseMessage answer = await http.GetAsync(address).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        return await answer.Content.ReadAsStringAsync().ConfigureAwait(false);
    }

    /// <summary>What can go wrong with the network or the answer, and is no fault in OpalShell.</summary>
    public static bool IsExpected(Exception ex) => ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or IOException;

    /// <summary>For the log: the message itself could name the place.</summary>
    public static string Describe(Exception ex) => ex is HttpRequestException { StatusCode: { } status } ? $"the service answers {(int)status}" : ex.GetType().Name;

    /// <summary>It is asked too much, or not at all in the way it wants, so asking again soon is no use.</summary>
    public static bool Refuses(Exception ex) => ex is HttpRequestException { StatusCode: >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError };

    public void Dispose() => http.Dispose(); // which also ends what is under way
}
