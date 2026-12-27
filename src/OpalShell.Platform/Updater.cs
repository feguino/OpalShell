using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Asks GitHub for a newer OpalShell, and gets it. Nothing is opened before its signature has been checked.</summary>
public static class Updater
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpalShell", "update");

    /// <summary>Whether this copy came from the installer, and can check what it downloads. Others get the web page.</summary>
    public static bool CanInstall => UpdateKey.Public != "" && File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    static HttpClient Client()
    {
        var http = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { Timeout = patience, MaxResponseContentBufferSize = 4 << 20 }; // it never follows from https to http
        http.DefaultRequestHeaders.UserAgent.ParseAdd(Updates.Client);
        return http;
    }

    /// <returns>A version newer than this one, or null.</returns>
    /// <exception cref="HttpRequestException">GitHub can't be reached, or refuses.</exception>
    public static async Task<Version?> Look()
    {
        using HttpClient http = Client();
        using HttpResponseMessage answer = await http.GetAsync(Updates.Latest).ConfigureAwait(false);
        if (answer.StatusCode == HttpStatusCode.NotFound) return null; // nothing is published
        answer.EnsureSuccessStatusCode();
        return Updates.FromAnswer(await answer.Content.ReadAsStringAsync().ConfigureAwait(false)) is { } version && version > Updates.Current ? version : null;
    }

    /// <summary>Downloads a setup file and checks it.</summary>
    /// <param name="progress">Told how much there is, in hundredths.</param>
    /// <exception cref="InvalidDataException">It isn't from OpalShell's makers.</exception>
    /// <exception cref="HttpRequestException">It can't be downloaded.</exception>
    public static async Task<ReadySetup> Download(Version version, IProgress<int> progress, CancellationToken cancel)
    {
        using HttpClient http = Client();
        using HttpResponseMessage first = await http.GetAsync(Updates.Signature(version), cancel).ConfigureAwait(false);
        if (first.StatusCode == HttpStatusCode.NotFound) throw new InvalidDataException("there is no signature");
        first.EnsureSuccessStatusCode();
        UpdateSignature signature = UpdateSignature.Read(await first.Content.ReadAsStringAsync(cancel).ConfigureAwait(false), version, UpdateKey.Public) ?? throw new InvalidDataException("the signature is wrong");
        Clean();
        string folder = Path.Combine(Folder, Guid.NewGuid().ToString("N")); // alone in a new folder, so nothing beside it is loaded along
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, Updates.SetupName(version));
        try
        {
            using HttpResponseMessage answer = await http.GetAsync(Updates.Setup(version), HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            answer.EnsureSuccessStatusCode();
            await using (Stream from = await answer.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var part = new byte[128 << 10];
                long got = 0;
                using var stuck = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                while (true)
                {
                    stuck.CancelAfter(patience); // for each part, as the whole can take long
                    int read = await from.ReadAsync(part, stuck.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    got += read;
                    if (got > signature.Size) throw new InvalidDataException("the setup is larger than it should be");
                    await to.WriteAsync(part.AsMemory(0, read), cancel).ConfigureAwait(false);
                    progress.Report((int)(100 * got / signature.Size));
                }
            }
            // From here on nobody can write to it, so what is checked is also what is opened.
            var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (!signature.Fits(await SHA256.HashDataAsync(held, cancel).ConfigureAwait(false), held.Length)) throw new InvalidDataException("the setup is not the signed one");
                return new ReadySetup(file, held);
            }
            catch { held.Dispose(); throw; }
        }
        catch { Clean(); throw; }
    }

    /// <summary>Removes what earlier downloads left. One that is still going on, or open, stays.</summary>
    public static void Clean()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // it is in use
    }
}

/// <summary>A setup file that has been checked. Nobody can change it until this is disposed.</summary>
public sealed class ReadySetup(string file, FileStream held) : IDisposable
{
    /// <summary>Opens it. It shows its own pages, and asks OpalShell to close.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">Windows doesn't want to open it.</exception>
    public void Open() => Process.Start(new ProcessStartInfo(file) { WorkingDirectory = Path.GetDirectoryName(file) })?.Dispose();

    public void Dispose() => held.Dispose();
}
