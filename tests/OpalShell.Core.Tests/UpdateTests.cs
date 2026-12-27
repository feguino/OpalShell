using System.Security.Cryptography;
using System.Text;
using OpalShell.Core;

public sealed class UpdateTests
{
    static readonly Version two = new(0, 2, 0);

    [Theory]
    [InlineData("""{ "tag_name": "v0.2.0", "draft": false, "prerelease": false, "body": "x" }""", "0.2.0")]
    [InlineData("""{ "tag_name": "v0.2.0", "prerelease": true }""", null)]
    [InlineData("""{ "tag_name": "v0.2.0", "draft": true }""", null)]
    [InlineData("""{ "tag_name": "0.2.0" }""", null)]
    [InlineData("""{ "tag_name": "v0.2" }""", null)]
    [InlineData("""{ "tag_name": "v0.2.0/../../other" }""", null)]
    [InlineData("""{ "tag_name": "v0.2.0\n" }""", null)]
    [InlineData("""{ "tag_name": "v0.02.0" }""", null)]
    [InlineData("""{ "tag_name": "v99999999999.0.0" }""", null)]
    [InlineData("""{ "tag_name": null }""", null)]
    [InlineData("{}", null)]
    [InlineData("null", null)]
    public void Reads_the_newest_version(string answer, string? version) => Assert.Equal(version, Updates.FromAnswer(answer)?.ToString());

    [Fact]
    public void Addresses_stay_in_the_project()
    {
        Assert.Equal("https://github.com/feguino/OpalShell/releases/download/v0.2.0/OpalShell-0.2.0-setup.exe", Updates.Setup(two).AbsoluteUri);
        Assert.Equal(Updates.Setup(two).AbsoluteUri + ".sig", Updates.Signature(two).AbsoluteUri);
        Assert.True(new Version(0, 10, 0) > two && Updates.Current > new Version(0, 0, 0));
    }

    [Fact]
    public void Trusts_only_what_is_signed()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string trusted = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        byte[] setup = Encoding.UTF8.GetBytes("a setup file"), hash = SHA256.HashData(setup);
        var made = new UpdateSignature(two, Convert.ToHexStringLower(hash), setup.Length);
        string text = made.Sign(key);

        UpdateSignature read = UpdateSignature.Read(text, two, trusted)!;
        Assert.Equal(made, read);
        Assert.True(read.Fits(hash, setup.Length));
        Assert.False(read.Fits(hash, setup.Length + 1));
        Assert.False(read.Fits(SHA256.HashData([1]), setup.Length));

        Assert.Null(UpdateSignature.Read(text, new(0, 3, 0), trusted)); // an old one, passed off as new
        Assert.Null(UpdateSignature.Read(text.Replace("0.2.0", "0.3.0"), new(0, 3, 0), trusted));
        Assert.Null(UpdateSignature.Read(made.Sign(other), two, trusted));
        Assert.Null(UpdateSignature.Read(text, two, "")); // OpalShell was built without a key
        Assert.Null(UpdateSignature.Read(text, two, "nonsense"));
        Assert.Null(UpdateSignature.Read("", two, trusted));
        Assert.Null(UpdateSignature.Read(text + "more\n", two, trusted));
        Assert.Null(UpdateSignature.Read(text.Replace("\n", "\r\n"), two, trusted));
        for (int i = 0; i < text.Length - 1; i++) // any other character anywhere
        {
            string damaged = text[..i] + (text[i] == 'A' ? 'B' : 'A') + text[(i + 1)..];
            if (UpdateSignature.Read(damaged, two, trusted) is { } found) Assert.Equal(made, found); // spare bits at the end of base64
        }
    }

    [Fact]
    public void The_key_in_the_program_is_none_or_a_real_one()
    {
        string text = UpdateKey.Public;
        if (text == "") return;
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(text), out _);
        Assert.Equal(256, key.KeySize);
    }
}
