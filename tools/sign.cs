#:project ../src/OpalShell.Core/OpalShell.Core.csproj
// Signs a setup file, so that OpalShell installs it as an update. Use it through ".\dev.ps1 sign-key" and ".\dev.ps1 sign".
using System.Security.Cryptography;
using System.Text;
using OpalShell.Core;

try
{
    switch (args)
    {
        case ["key", var file, var source]:
            if (File.Exists(file)) throw new IOException($"{file} is there already. Installed copies of OpalShell only trust updates signed with that key, so it is never replaced.");
            string chosen = Password("Choose a password for the key (at least 12 characters): ");
            if (chosen.Length < 12) throw new IOException("That is too short.");
            if (Password("The same password again: ") != chosen) throw new IOException("The passwords differ.");
            using (var made = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                string code = File.ReadAllText(source), empty = "Public = \"\";";
                if (!code.Contains(empty)) throw new IOException($"{source} has a key already.");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, made.ExportEncryptedPkcs8PrivateKeyPem(chosen, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000)));
                File.WriteAllText(source, code.Replace(empty, $"Public = \"{Convert.ToBase64String(made.ExportSubjectPublicKeyInfo())}\";"));
            }
            Console.WriteLine($"The private key is in {file}. Keep a copy of it somewhere else, and never share it or put it on GitHub.\nThe public one is in {source}. Commit that.");
            return 0;
        case ["sign", var file, var setup]:
            string name = Path.GetFileName(setup);
            if (!name.StartsWith("OpalShell-") || !name.EndsWith("-setup.exe") || Updates.Read(name["OpalShell-".Length..^"-setup.exe".Length]) is not { } version) throw new IOException($"{name} isn't named like a setup, such as {Updates.SetupName(new(1, 2, 3))}.");
            using (var key = ECDsa.Create())
            using (FileStream content = File.OpenRead(setup))
            {
                key.ImportFromEncryptedPem(File.ReadAllText(file), Password("The password of the key: "));
                if (Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) != UpdateKey.Public) throw new IOException("OpalShell doesn't trust this key: it isn't the one in UpdateKey.cs.");
                string hash = Convert.ToHexStringLower(SHA256.HashData(content)), text = new UpdateSignature(version, hash, content.Length).Sign(key);
                if (UpdateSignature.Read(text, version, UpdateKey.Public) == null) throw new IOException("The signature came out wrong.");
                File.WriteAllText(setup + ".sig", text);
                Console.WriteLine($"SHA-256 {hash}\nSigned version {version}: {setup}.sig");
            }
            return 0;
        default:
            Console.Error.WriteLine("Use .\\dev.ps1 sign-key or .\\dev.ps1 sign.");
            return 2;
    }
}
catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static string Password(string ask)
{
    Console.Error.Write(ask);
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var typed = new StringBuilder();
    while (Console.ReadKey(true) is { Key: not ConsoleKey.Enter } key)
        if (key.Key == ConsoleKey.Backspace) typed.Length = Math.Max(0, typed.Length - 1); else if (key.KeyChar != 0) typed.Append(key.KeyChar);
    Console.Error.WriteLine();
    return typed.ToString();
}
