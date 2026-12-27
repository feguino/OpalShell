namespace OpalShell.Core;

public static class UpdateKey
{
    /// <summary>
    /// The public half of the key that signs updates. ".\dev.ps1 sign-key" makes both and writes this one here. While it is
    /// empty, OpalShell only says that there is a new version, and installs nothing.
    /// </summary>
    public const string Public = "";
}
