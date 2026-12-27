using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using OpalShell.Core;
using OpalShell.Platform;

namespace OpalShell.SettingsUI;

/// <summary>The part of the About page about new versions.</summary>
public sealed partial class SettingsWindow
{
    enum UpdateStep { Idle, Looking, None, Found, Downloading, Opened, Unreachable, Unsigned, Failed }

    UpdateStep step;
    Version? newVersion;
    int downloaded; // in hundredths
    CancellationTokenSource? download;

    void ShowUpdate()
    {
        UpdateText.Text = step switch
        {
            UpdateStep.Looking => Words.Of("update.looking"),
            UpdateStep.None => Words.Of("update.none"),
            UpdateStep.Found => Words.Of("update.found", newVersion!),
            UpdateStep.Downloading => Words.Of("update.downloading", downloaded),
            UpdateStep.Opened => Words.Of("update.opened"),
            UpdateStep.Unreachable => Words.Of("update.unreachable"),
            UpdateStep.Unsigned => Words.Of("update.unsigned"),
            UpdateStep.Failed => Words.Of("update.failed"),
            _ => Words.Of("update.idle"),
        };
        bool busy = step is UpdateStep.Looking or UpdateStep.Downloading;
        UpdateButton.IsEnabled = step != UpdateStep.Looking;
        UpdateButton.Content = step switch
        {
            UpdateStep.Downloading => Words.Of("update.cancel"),
            UpdateStep.Found when Updater.CanInstall => Words.Of("update.install"),
            _ => Words.Of("update.check"),
        };
        UpdatePageButton.Visibility = newVersion != null && !busy && step != UpdateStep.Unsigned ? Visibility.Visible : Visibility.Collapsed;
    }

    void Step(UpdateStep now)
    {
        step = now;
        ShowUpdate();
    }

    void UpdateBoxChanged(object sender, RoutedEventArgs e) => Set(UpdateBox, preferences.SetLookForUpdates);

    void UpdatePageClicked(object sender, RoutedEventArgs e) => Try(() => { if (newVersion != null) Launcher.Open(Updates.Page(newVersion)); }, tell: false);

    async void UpdateClicked(object sender, RoutedEventArgs e)
    {
        if (step == UpdateStep.Downloading) download?.Cancel();
        else if (step == UpdateStep.Found && Updater.CanInstall) await InstallUpdate();
        else await LookForUpdate();
    }

    async Task LookForUpdate()
    {
        if (step is UpdateStep.Looking or UpdateStep.Downloading) return;
        Step(UpdateStep.Looking);
        try
        {
            newVersion = await Task.Run(Updater.Look);
            Step(newVersion == null ? UpdateStep.None : UpdateStep.Found);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException) { Failed(UpdateStep.Unreachable, ex); }
    }

    async Task InstallUpdate()
    {
        downloaded = 0;
        using var cancel = download = new CancellationTokenSource();
        Step(UpdateStep.Downloading);
        var progress = new Progress<int>(part =>
        {
            if (step != UpdateStep.Downloading || part == downloaded) return;
            downloaded = part;
            UpdateText.Text = Words.Of("update.downloading", part);
        });
        try
        {
            using ReadySetup setup = await Task.Run(() => Updater.Download(newVersion!, progress, cancel.Token));
            setup.Open();
            Step(UpdateStep.Opened);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { Step(UpdateStep.Found); }
        catch (InvalidDataException ex) { Failed(UpdateStep.Unsigned, ex); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { Failed(UpdateStep.Unreachable, ex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { Failed(UpdateStep.Failed, ex); }
        finally { download = null; }
    }

    void Failed(UpdateStep how, Exception ex)
    {
        log($"update: {ex.GetType().Name}: {ex.Message}");
        Step(how);
    }
}
