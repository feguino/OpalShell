using System.Globalization;
using System.Text;

namespace OpalShell.Core;

/// <summary>Finds apps by what is typed. Accents and capitals don't matter.</summary>
public sealed class AppSearch
{
    /// <param name="Words">Those of the name, and the parts of words such as "PowerPoint".</param>
    /// <param name="Whole">The words without those parts, in order.</param>
    /// <param name="Program">The file name of its program, such as "regedit", or "".</param>
    sealed record Entry(InstalledApp App, string Name, string[] Words, string[] Whole, string Program);

    // How well an app fits, best first. Among equals, the one used most comes first.
    enum Fit { Start, Loose, Inside, Typo, None }

    readonly List<Entry> entries;

    public AppSearch(IEnumerable<InstalledApp> apps) => entries = apps.Select(Read).ToList();

    static Entry Read(InstalledApp app)
    {
        var parts = new StringBuilder(app.Name);
        for (int i = parts.Length - 1; i > 0; i--)
            if (char.IsUpper(parts[i]) && char.IsLower(parts[i - 1])) parts.Insert(i, ' ');
        string name = Plain(app.Name);
        string[] whole = Split(name);
        string file = app.Target[(app.Target.LastIndexOf('\\') + 1)..];
        string program = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".msc", StringComparison.OrdinalIgnoreCase) ? Plain(file[..^4]) : "";
        return new(app, name, whole.Union(Split(Plain(parts.ToString()))).ToArray(), whole, program);
    }

    /// <summary>The apps that fit, best first. Guesses at typing mistakes are only made when nothing else fits.</summary>
    /// <param name="used">How much an app is used: 0 for never.</param>
    public IReadOnlyList<InstalledApp> Find(string text, Func<string, double> used)
    {
        string query = Plain(text).Trim();
        string[] words = Split(query);
        if (query == "") return entries.Select(e => e.App).ToList();
        var found = entries.Select(e => (Entry: e, Fit: FitOf(e, query, words), Mistakes: 0)).Where(f => f.Fit != Fit.None).ToList();
        if (query.Length == 1 && found.Any(f => f.Fit == Fit.Start)) found.RemoveAll(f => f.Fit != Fit.Start); // most names have any one letter somewhere
        if (found.Count == 0 && words.Length > 0)
            found = entries.Select(e => (Entry: e, Fit: Fit.Typo, Mistakes: Mistakes(e, words))).Where(f => f.Mistakes < int.MaxValue).ToList();
        return found.OrderBy(f => f.Fit).ThenBy(f => f.Mistakes).ThenByDescending(f => used(f.Entry.App.Target))
            .ThenByDescending(f => f.Entry.Name.StartsWith(query, StringComparison.Ordinal)) // the rest keep the order of the list
            .Select(f => f.Entry.App).ToList();
    }

    static Fit FitOf(Entry e, string query, string[] words)
    {
        if (e.Name.StartsWith(query, StringComparison.Ordinal)) return Fit.Start;
        if (words.Length > 0 && words.All(w => e.Words.Any(n => n.StartsWith(w, StringComparison.Ordinal)))) return Fit.Start; // in any order
        string joined = string.Concat(words);
        if (joined.Length >= 2 && (e.Program.StartsWith(joined, StringComparison.Ordinal) || Enumerable.Range(0, e.Whole.Length).Any(i => Shortened(e.Whole, i, joined)))) return Fit.Loose;
        return e.Name.Contains(query, StringComparison.Ordinal) || words.Length > 0 && words.All(w => e.Name.Contains(w, StringComparison.Ordinal)) ? Fit.Inside : Fit.None;
    }

    /// <summary>Whether the text is made of the starts of words that follow each other: "vscode" or "vsc" for Visual Studio Code.</summary>
    static bool Shortened(string[] words, int at, string text)
    {
        if (text == "") return true;
        if (at == words.Length) return false;
        int same = 0;
        while (same < text.Length && same < words[at].Length && text[same] == words[at][same]) same++;
        for (; same > 0; same--) if (Shortened(words, at + 1, text[same..])) return true;
        return false;
    }

    /// <summary>How many typing mistakes explain the text, or int.MaxValue if that would be too many.</summary>
    static int Mistakes(Entry e, string[] words)
    {
        int sum = 0;
        foreach (string word in words)
        {
            int allowed = word.Length < 4 ? 0 : word.Length < 8 ? 1 : 2;
            int fewest = e.Words.Append(string.Concat(e.Whole)).Min(n => Distance(word, n));
            if (fewest > allowed) return int.MaxValue;
            sum += fewest;
        }
        return sum;
    }

    /// <summary>Letters to add, remove, replace or swap to turn the text into the start of a word.</summary>
    static int Distance(string text, string word)
    {
        int[] before = [], last = Enumerable.Range(0, word.Length + 1).ToArray();
        for (int i = 1; i <= text.Length; i++)
        {
            var row = new int[word.Length + 1];
            row[0] = i;
            for (int j = 1; j <= word.Length; j++)
            {
                row[j] = Math.Min(Math.Min(last[j], row[j - 1]) + 1, last[j - 1] + (text[i - 1] == word[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && text[i - 1] == word[j - 2] && text[i - 2] == word[j - 1]) row[j] = Math.Min(row[j], before[j - 2] + 1);
            }
            (before, last) = (last, row);
        }
        return last.Min(); // the word may go on
    }

    static string[] Split(string text) => new string(text.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>In small letters without accents.</summary>
    static string Plain(string text)
    {
        text = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)); // broken characters would stop Normalize
        var plain = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(char.ToLowerInvariant(c));
        return plain.ToString().Normalize(NormalizationForm.FormC);
    }
}
