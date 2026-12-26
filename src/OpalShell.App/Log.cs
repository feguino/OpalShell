namespace OpalShell.App;

static class Log
{
    static readonly Lock gate = new();
    static readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpalShell", "opalshell.log");

    public static void Write(string message)
    {
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 1 << 20) File.Move(path, path + ".old", overwrite: true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(ex); }
        }
    }

    public static void Error(Exception ex) => Write(ex.ToString());

    /// <summary>Runs something whose failure must not end the program.</summary>
    public static void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { Error(ex); }
    }
}
