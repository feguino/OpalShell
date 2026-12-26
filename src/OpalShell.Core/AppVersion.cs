using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>Follows apps that move to a new folder with each version, such as ...\Discord\app-1.0.9\Discord.exe.</summary>
public static partial class AppVersion
{
    [GeneratedRegex(@"^(?:(?<kind>app-)(?<number>\d+(?:\.\d+)*)|(?<kind>v?)(?<number>\d+(?:\.\d+)+))(?<rest>[-+a-z][\w.+-]*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Folder { get; }

    /// <summary>Treats all versions of an app as the same.</summary>
    public static IEqualityComparer<string> AnyVersion { get; } = new Comparer(_ => true);

    /// <summary>
    /// The same, but only for "app-" folders. Those belong to an updater (Squirrel) that keeps one version in use, and a
    /// launcher beside them. Plain numbers may be versions installed side by side on purpose.
    /// </summary>
    public static IEqualityComparer<string> SameInstall { get; } = new Comparer(IsUpdaters);

    /// <summary>Where the program is now, or null if the path is still right or nothing better is found. Reads folders.</summary>
    public static string? Find(string path)
    {
        if (!IsProgram(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        string[] parts = path.Split('\\');
        List<Match> versions = parts.SkipLast(1).Select(p => Folder.Match(p)).Where(m => m.Success).ToList();
        if (versions.Count == 0 || (!versions.Any(IsUpdaters) && File.Exists(path))) return null;
        string? found = Newest(parts[0] + "\\", 1);
        return string.Equals(found, path, StringComparison.OrdinalIgnoreCase) ? null : found;

        string? Newest(string folder, int at)
        {
            for (; at < parts.Length - 1; at++)
            {
                if (Folder.Match(parts[at]) is not { Success: true } version) { folder = Path.Combine(folder, parts[at]); continue; }
                string kind = version.Groups["kind"].Value;
                return Folders(folder).Select(name => (Name: name, Version: Folder.Match(name)))
                    .Where(f => f.Version.Success && f.Version.Groups["kind"].Value.Equals(kind, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.Version, ByVersion)
                    .Select(f => Newest(Path.Combine(folder, f.Name), at + 1)).FirstOrDefault(f => f != null);
            }
            string file = Path.Combine(folder, parts[^1]);
            return File.Exists(file) ? file : null;
        }
    }

    static bool IsProgram(string path) => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); // a document in "1.0" is not one in "2.0"

    static List<string> Folders(string folder)
    {
        try { return Directory.EnumerateDirectories(folder).Select(d => Path.GetFileName(d)).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; } // gone, or not ours to list
    }

    static bool IsUpdaters(Match version) => version.Groups["kind"].Value.Equals("app-", StringComparison.OrdinalIgnoreCase);

    static readonly Comparer<Match> ByVersion = Comparer<Match>.Create((a, b) =>
    {
        int order = Numbers(a.Groups["number"].Value, b.Groups["number"].Value);
        if (order != 0) return order;
        string x = a.Groups["rest"].Value, y = b.Groups["rest"].Value;
        if (x == "" || y == "") return (x == "").CompareTo(y == ""); // 2.0 is newer than 2.0-beta
        order = Numbers(x, y);
        return order != 0 ? order : string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
    });

    static int Numbers(string a, string b)
    {
        List<string> x = Parts(a), y = Parts(b);
        for (int i = 0; i < Math.Max(x.Count, y.Count); i++)
        {
            string p = i < x.Count ? x[i] : "", q = i < y.Count ? y[i] : "";
            int order = p.Length != q.Length ? p.Length.CompareTo(q.Length) : string.CompareOrdinal(p, q); // any length, without overflow
            if (order != 0) return order;
        }
        return 0;

        static List<string> Parts(string text) => Regex.Matches(text, "[0-9]+").Select(m => m.Value.TrimStart('0')).ToList();
    }

    sealed class Comparer(Predicate<Match> leaveOut) : IEqualityComparer<string>
    {
        public bool Equals(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
            || (a != null && b != null && string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase));

        public int GetHashCode(string path) => StringComparer.OrdinalIgnoreCase.GetHashCode(Plain(path));

        /// <summary>The path without its version folders. That is also where an updater puts its launcher.</summary>
        string Plain(string path)
        {
            if (!IsProgram(path)) return path;
            string[] parts = path.Split('\\');
            return string.Join('\\', parts.Where((p, i) => i == parts.Length - 1 || Folder.Match(p) is not { Success: true } m || !leaveOut(m)));
        }
    }
}
