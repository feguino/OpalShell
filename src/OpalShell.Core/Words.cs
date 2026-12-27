using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>Everything OpalShell says, in the language in use. The texts are in the "languages" folder.</summary>
public static class Words
{
    static volatile Language current = Language.English;

    public static Language Current { get => current; set => current = value; }

    /// <summary>The language is written from right to left, so windows are laid out the other way round too.</summary>
    public static bool RightToLeft => current.RightToLeft;

    /// <summary>A text by its name in languages/en.json. Any thread may ask.</summary>
    /// <param name="with">Take the places of {0}, {1} and so on.</param>
    public static string Of(string name, params ReadOnlySpan<object?> with) => current.Of(name, with);
}

/// <summary>The texts of one language. Those it doesn't have are in English.</summary>
public sealed partial class Language
{
    /// <summary>The name in the file for what the language calls itself.</summary>
    public const string NameKey = "language";
    public const string EnglishId = "en";
    const int LongestFile = 1 << 20;

    static readonly IReadOnlyDictionary<string, string> source = Embedded();
    public static readonly Language English = new(EnglishId, source);

    readonly IReadOnlyDictionary<string, string> texts;

    /// <summary>Its file name without ".json", which is a language code such as "fr" or "pt-BR".</summary>
    public string Id { get; }
    public string Name { get; }
    public bool RightToLeft { get; }

    Language(string id, IReadOnlyDictionary<string, string> texts)
    {
        (Id, this.texts, Name) = (id, texts, Foreign.Name(texts.GetValueOrDefault(NameKey), 60) is { Length: > 0 } name ? name : id);
        try { RightToLeft = CultureInfo.GetCultureInfo(id).TextInfo.IsRightToLeft; }
        catch (CultureNotFoundException) { } // not a language Windows knows, which only means this is left at false
    }

    /// <summary>Every name there is, with its English text.</summary>
    public static IReadOnlyDictionary<string, string> Source => source;

    static Dictionary<string, string> Embedded()
    {
        using Stream file = typeof(Language).Assembly.GetManifestResourceStream("en.json")!;
        return JsonSerializer.Deserialize(file, Json.Default.Texts)!;
    }

    /// <param name="problems">Texts that can't be used, and why. English takes their place.</param>
    /// <exception cref="JsonException">The file is not a list of names and texts.</exception>
    public static Language Parse(string id, string json, out IReadOnlyList<string> problems)
    {
        if (json.Length > LongestFile) throw new JsonException("The file is too large.");
        Dictionary<string, string?> read = JsonSerializer.Deserialize(json, Json.Default.Texts)!;
        if (read == null) throw new JsonException("The file is empty.");
        var (texts, wrong) = (new Dictionary<string, string>(), new List<string>());
        foreach (var (name, text) in read)
        {
            if (!source.TryGetValue(name, out string? english)) wrong.Add($"\"{name}\" is not a name OpalShell knows");
            else if (string.IsNullOrWhiteSpace(text)) wrong.Add($"\"{name}\" has no text");
            else if (text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) wrong.Add($"\"{name}\" has a character that can't be shown");
            else if (!Places(english).SetEquals(Places(text))) wrong.Add($"\"{name}\" needs {(Places(english) is { Count: > 0 } p ? string.Join(" and ", p.Order()) : "no placeholders")}");
            else if (Placeholder().Replace(text, "").AsSpan().ContainsAny('{', '}')) wrong.Add($"\"{name}\" has a brace that isn't part of a placeholder");
            else texts[name] = text;
        }
        problems = wrong;
        return new(id, texts);
    }

    static HashSet<string> Places(string text) => Placeholder().Matches(text).Select(m => m.Value).ToHashSet();

    [GeneratedRegex(@"\{[0-9]\}")] private static partial Regex Placeholder();

    public bool Has(string name) => texts.ContainsKey(name);

    public string Of(string name, params ReadOnlySpan<object?> with)
    {
        string text = texts.GetValueOrDefault(name) ?? source.GetValueOrDefault(name) ?? name;
        return with.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, with);
    }
}

/// <summary>A language to choose. The ID is "" for the one Windows uses.</summary>
public readonly record struct LanguageEntry(string Id, string Name)
{
    public override string ToString() => Name; // what a screen reader says
}

/// <summary>Languages that come with OpalShell, plus the user's own. A user's file replaces a bundled one with the same ID.</summary>
/// <param name="windows">The language Windows is shown in.</param>
public sealed class LanguageStore(string bundled, string user, Func<CultureInfo> windows, Action<string> log)
{
    /// <summary>Every language, by name. English is always there.</summary>
    public IReadOnlyList<LanguageEntry> List() => new[] { bundled, user }.Where(Directory.Exists)
        .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json")).Select(file => Path.GetFileNameWithoutExtension(file)).Append(Language.EnglishId)
        .Distinct(StringComparer.OrdinalIgnoreCase).Select(TryLoad).OfType<Language>().Select(l => new LanguageEntry(l.Id, l.Name))
        .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The chosen language, or the closest one to Windows' own, or else English.</summary>
    /// <param name="choice">An ID, or "" to follow Windows.</param>
    public Language Load(string choice)
    {
        if (choice != "") return TryLoad(choice) ?? Language.English;
        // "es-MX" is followed by "es", and "zh-TW" by "zh-Hant" and "zh".
        for (CultureInfo culture = windows(); culture.Name != ""; culture = culture.Parent)
            if ((IsEnglish(culture.Name) || Find(culture.Name) != null) && TryLoad(culture.Name) is { } found) return found;
        return Language.English;
    }

    static bool IsEnglish(string id) => id.Equals(Language.EnglishId, StringComparison.OrdinalIgnoreCase);

    Language? TryLoad(string id)
    {
        if (IsEnglish(id) && !File.Exists(Own(id))) return Language.English; // no need to read it
        try
        {
            if (Find(id) is not { } file) { log($"language {id}: there is no such file"); return null; }
            Language language = Language.Parse(Path.GetFileNameWithoutExtension(file), Foreign.Read(file), out var problems);
            if (problems.Count > 0) log($"language {id}: {string.Join("; ", problems.Take(5))}{(problems.Count > 5 ? $"; and {problems.Count - 5} more" : "")}");
            return language;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"language {id}: {ex.Message}");
            return null;
        }
    }

    string Own(string id) => Path.Combine(user, Path.GetFileName(id) + ".json"); // never outside the two folders

    string? Find(string id) => new[] { Own(id), Path.Combine(bundled, Path.GetFileName(id) + ".json") }.FirstOrDefault(File.Exists);
}
