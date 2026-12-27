using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace OpalShell.Platform;

/// <summary>The device that plays the sound. Windows says when it changes, on a thread of its own. Name is slow: call it from a ShellWorker.</summary>
public sealed class SoundOutput : IDisposable
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(5);

    public event Action? Changed;

    public SoundOutput() => MediaDevice.DefaultAudioRenderDeviceChanged += Told;

    void Told(object sender, DefaultAudioRenderDeviceChangedEventArgs args)
    {
        if (args.Role == AudioDeviceRole.Default) Changed?.Invoke();
    }

    /// <returns>Null if there is no such device.</returns>
    public static string? Name() => MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default) is { Length: > 0 } id
        ? Task.Run(() => DeviceInformation.CreateFromIdAsync(id).AsTask()).WaitAsync(patience).GetAwaiter().GetResult().Name : null;

    public void Dispose() => MediaDevice.DefaultAudioRenderDeviceChanged -= Told;
}
