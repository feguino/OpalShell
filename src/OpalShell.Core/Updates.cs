using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>What GitHub says of the newest release. It says more, but nothing else is used.</summary>
sealed record ReleaseAnswer
{
    [JsonPropertyName("tag_name")] public string? Tag { get; init; }
    public bool Draft { get; init; }
    public bool Prerelease { get; init; }
}

/// <summary>Where new versions are, and which one is newest.</summary>
public static partial class Updates
{
    public const string Home = "https://github.com/feguino/OpalShell";

    public static Uri Latest { get; } = new("https://api.github.com/repos/feguino/OpalShell/releases/latest");

    /// <summary>The version that runs now.</summary>
    public static Version Current { get; } = typeof(Updates).Assembly.GetName().Version is { } v ? new(v.Major, v.Minor, v.Build) : new(0, 0, 0);

    /// <summary>What OpalShell calls itself when it asks a website for something.</summary>
    public static string Client => $"OpalShell/{Current} (+{Home})";

    /// <summary>For the user to read, and to download from.</summary>
    public static string Page(Version version) => $"{Home}/releases/tag/v{version}";

    public static string SetupName(Version version) => $"OpalShell-{version}-setup.exe";

    // Made from the version, never taken from an answer, so that nothing can lead elsewhere.
    public static Uri Setup(Version version) => new($"{Home}/releases/download/v{version}/{SetupName(version)}");
    public static Uri Signature(Version version) => new(Setup(version).AbsoluteUri + ".sig");

    /// <returns>The version of the newest release, or null if there is none that everyone should have.</returns>
    /// <exception cref="JsonException">It isn't an answer of GitHub.</exception>
    public static Version? FromAnswer(string json) =>
        JsonSerializer.Deserialize(json, Json.Default.ReleaseAnswer) is { Draft: false, Prerelease: false, Tag: ['v', .. var number] } ? Read(number) : null;

    /// <summary>Only three plain numbers, as it becomes part of an address and of a file name.</summary>
    public static Version? Read(string text) => Three().IsMatch(text) ? Version.Parse(text) : null;

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\z", RegexOptions.CultureInvariant)] private static partial Regex Three();
}

/// <summary>
/// Says that a setup file comes from OpalShell's makers. A checksum beside the file would not: who can replace one can replace
/// both. The private key is not on GitHub, so taking over the project's page there is not enough either. The version is
/// signed too, or an old setup with a known fault could be passed off as a new one.
/// </summary>
public sealed record UpdateSignature(Version Version, string Sha256, long Size)
{
    const string Kind = "OpalShell update 1";
    const long MostBytes = 500L << 20;

    /// <summary>A file with more than this isn't one of these.</summary>
    public const int LongestText = 1000;

    string Signed => string.Create(CultureInfo.InvariantCulture, $"{Kind}\n{Version}\n{Sha256}\n{Size}\n");

    /// <summary>The file that goes beside the setup.</summary>
    public string Sign(ECDsa key) => Signed + Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(Signed), HashAlgorithmName.SHA256)) + "\n";

    /// <param name="wanted">The version it has to be for.</param>
    /// <param name="publicKey">As in UpdateKey.</param>
    /// <returns>Null if it isn't exactly right.</returns>
    public static UpdateSignature? Read(string text, Version wanted, string publicKey)
    {
        if (publicKey == "" || text.Length > LongestText) return null;
        string[] lines = text.Split('\n');
        if (lines.Length != 6 || lines[5] != "" || lines[0] != Kind || Updates.Read(lines[1]) is not { } version || version != wanted) return null;
        if (lines[2].Length != 64 || !lines[2].All(char.IsAsciiHexDigitLower)) return null;
        if (!long.TryParse(lines[3], NumberStyles.None, CultureInfo.InvariantCulture, out long size) || size is < 1 or > MostBytes) return null;
        var its = new UpdateSignature(version, lines[2], size);
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(Encoding.UTF8.GetBytes(its.Signed), Convert.FromBase64String(lines[4]), HashAlgorithmName.SHA256) ? its : null;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException) { return null; }
    }

    /// <param name="sha256">Of the file that was downloaded.</param>
    public bool Fits(byte[] sha256, long size) => size == Size && Convert.ToHexStringLower(sha256) == Sha256;
}
