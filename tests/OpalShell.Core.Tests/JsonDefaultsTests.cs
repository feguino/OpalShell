using System.Reflection;
using System.Text.Json;
using OpalShell.Core;

namespace OpalShell.Core.Tests;

/// <summary>Files from an older version, or shortened by hand, leave things out. Those must get their defaults, not 0 or false.</summary>
public class JsonDefaultsTests
{
    [Fact]
    public void What_a_settings_file_leaves_out_has_its_default()
    {
        string folder = Directory.CreateTempSubdirectory("opal").FullName;
        try
        {
            string file = Path.Combine(folder, "settings.json");
            File.WriteAllText(file, """{ "theme": "pearl" }""");
            Same(new Settings { Theme = "pearl" }, Settings.Load(file, _ => { }));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void What_a_theme_leaves_out_has_its_default() => Same(new Theme { Name = "Mine", Spacing = 7 }, Theme.Parse("""{ "name": "Mine", "spacing": 7 }"""));

    static void Same<T>(T expected, T actual)
    {
        foreach (PropertyInfo p in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            Assert.True(JsonSerializer.Serialize(p.GetValue(expected)) == JsonSerializer.Serialize(p.GetValue(actual)), $"{p.Name}: {JsonSerializer.Serialize(p.GetValue(actual))}");
    }
}
