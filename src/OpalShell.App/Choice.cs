namespace OpalShell.App;

/// <summary>Something to choose in a menu.</summary>
/// <param name="Text">Empty for a line between the others.</param>
readonly record struct Choice(string Text, string Symbol = "", Action? Do = null, bool Ticked = false, bool Off = false);
