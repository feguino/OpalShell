using System.Diagnostics;
using System.Text;
using OpalShell.Core;
using OpalShell.Platform;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// Loads many icons in a second OpalShell.exe that ends when it is done. For icons larger than 48 pixels, Windows keeps a copy
/// of 256 x 256 pixels of each for as long as the process lives: about 36 MB for the launcher.
/// </summary>
static class IconProcess
{
    public const string Argument = "--load-icons";
    const int MostPixels = 1024;

    /// <summary>Gives a picture for every app, if need be a plain stand-in. Takes seconds: call it from a ShellWorker.</summary>
    /// <param name="apps">What to load, and the user's own picture for it or null.</param>
    /// <param name="loaded">Called for each as soon as it is there.</param>
    /// <param name="cancelled">Asked before each one.</param>
    public static void Load(string dataFolder, IReadOnlyList<(string Target, string? Chosen)> apps, IconStyle style, Action<string, IconImage> loaded, Func<bool> cancelled)
    {
        int done = 0;
        for (int tries = 0; tries < 3 && done < apps.Count && !cancelled(); tries++)
        {
            try { Ask(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.ComponentModel.Win32Exception)
            {
                if (cancelled()) return;
                // Code from other programs draws some icons, and can crash. The next try goes on after that app.
                Log.Write($"icon process, at {apps[done].Target}: {ex.Message}");
                Skip();
            }
        }
        while (done < apps.Count && !cancelled()) Skip();

        void Skip() => loaded(apps[done++].Target, GlyphIcon.Missing(style.Pixels));

        void Ask()
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true };
            foreach (string a in new[] { Argument, Environment.ProcessId.ToString(), "--data", dataFolder }) start.ArgumentList.Add(a);
            using Process process = Process.Start(start)!;
            try
            {
                using (var questions = new BinaryWriter(process.StandardInput.BaseStream, Encoding.UTF8))
                {
                    questions.Write(style.Pixels);
                    questions.Write(style.Pack);
                    questions.Write(style.Dark);
                    questions.Write(apps.Count - done);
                    foreach (var (target, chosen) in apps.Skip(done))
                    {
                        questions.Write(target);
                        questions.Write(chosen ?? "");
                    }
                }
                using var answers = new BinaryReader(process.StandardOutput.BaseStream);
                while (done < apps.Count && !cancelled())
                {
                    int width = answers.ReadInt32(), height = answers.ReadInt32();
                    if (width is < 1 or > MostPixels || height is < 1 or > MostPixels) throw new InvalidDataException($"{width} x {height} pixels");
                    var pixels = new byte[width * height * 4];
                    answers.BaseStream.ReadExactly(pixels);
                    loaded(apps[done].Target, new IconImage(width, height, pixels));
                    done++;
                }
            }
            finally { if (done < apps.Count) process.Kill(); } // it would not notice that nobody listens; does nothing if it has ended
        }
    }

    // ---------- the other process ----------

    /// <summary>Answers in the order of the questions.</summary>
    public static void Run(int dockId, AppIcons icons)
    {
        // Even if an icon never finishes loading, this doesn't outlive the Dock.
        new Thread(() =>
        {
            try { using Process dock = Process.GetProcessById(dockId); dock.WaitForExit(); }
            catch (ArgumentException) { } // it has gone already
            Environment.Exit(0);
        }) { IsBackground = true }.Start();
        // Windows shows a busy pointer for a new program until it asks for its first message.
        PostQuitMessage(0);
        GetMessageW(out _, 0, 0, 0);

        using var questions = new BinaryReader(Console.OpenStandardInput(), Encoding.UTF8);
        var style = new IconStyle(questions.ReadInt32(), questions.ReadString(), questions.ReadBoolean(), 0);
        var apps = new (string Target, string Chosen)[questions.ReadInt32()];
        for (int i = 0; i < apps.Length; i++) apps[i] = (questions.ReadString(), questions.ReadString());

        using var answers = new BinaryWriter(Console.OpenStandardOutput());
        foreach (var (target, chosen) in apps)
        {
            IconImage image = icons.Load(target, style, chosen == "" ? null : chosen);
            answers.Write(image.Width);
            answers.Write(image.Height);
            answers.Write(image.Pixels);
            answers.Flush();
        }
    }
}
