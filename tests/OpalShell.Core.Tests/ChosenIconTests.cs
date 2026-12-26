using OpalShell.Core;

public sealed class ChosenIconTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    const string Code = @"C:\Apps\Code.exe", CodePin = @"shell:AppsFolder\Code";

    Preferences Open() => new(dir, Path.Combine(dir, "bundled"), () => false, _ => { });

    string Picture(string name, string content)
    {
        string file = Path.Combine(dir, name);
        File.WriteAllText(file, content);
        return file;
    }

    string[] Copies() => Directory.GetFiles(Path.Combine(dir, "chosen-icons"));

    [Fact]
    public void Choice_is_kept_without_the_original_file()
    {
        string file = Picture("Cat.PNG", "cat");
        Preferences p = Open();
        p.ChooseIcon([Code, CodePin], p.CopyIcon(file));
        File.Delete(file);
        p = Open();
        Assert.Equal("cat", File.ReadAllText(p.ChosenIcon(Code.ToUpperInvariant())!));
        Assert.Equal(p.ChosenIcon(Code), p.ChosenIcon(CodePin));
        Assert.EndsWith(".png", p.ChosenIcon(Code));
        Assert.Null(p.ChosenIcon(@"C:\other.exe"));
    }

    [Fact]
    public void Copies_are_deleted_when_no_app_uses_them()
    {
        Preferences p = Open();
        string cat = p.CopyIcon(Picture("a.png", "cat")), same = p.CopyIcon(Picture("b.png", "cat")), dog = p.CopyIcon(Picture("c.png", "dog"));
        Assert.Equal(cat, same);
        p.ChooseIcon(["a"], cat);
        p.ChooseIcon(["b"], cat);
        p.ChooseIcon(["a"], cat); // again
        p.ChooseIcon(["a"], dog);
        Assert.Equal(2, Copies().Length);
        p.ChooseIcon(["b"], null);
        Assert.Equal([p.ChosenIcon("a")!], Copies());
        p.ChooseIcon(["a"], null);
        Assert.Empty(Copies());
        Assert.Null(Open().ChosenIcon("a"));
    }

    [Fact]
    public void Edited_settings_stay_inside_the_folder_and_may_use_variables()
    {
        Picture("settings.json", """{ "icons": { "%WINDIR%\\a.exe": "..\\..\\x.png", "b": null, "c": "" } }""");
        Preferences p = Open();
        string app = Environment.ExpandEnvironmentVariables(@"%WINDIR%\a.exe");
        Assert.Equal(Path.Combine(dir, "chosen-icons", "x.png"), p.ChosenIcon(app));
        Assert.Null(p.ChosenIcon("b"));
        Assert.Null(p.ChosenIcon("c"));
        p.ChooseIcon([app], null);
        Assert.Null(Open().ChosenIcon(app));

        Picture("settings.json", """{ "icons": null }""");
        Assert.Null(Open().ChosenIcon(app));
    }

    [Fact]
    public void An_app_is_known_by_its_program_and_its_start_menu_pin()
    {
        var m = new DockModel([CodePin]);
        Assert.Equal([CodePin], m.SameApp(CodePin));
        m.SetProgram(CodePin, Code);
        Assert.Equal([CodePin, Code], m.SameApp(CodePin));
        Assert.Equal([CodePin, Code], m.SameApp(Code));
        Assert.Equal(["other"], m.SameApp("other"));
    }
}
