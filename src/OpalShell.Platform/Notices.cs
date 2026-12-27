using System.ComponentModel;
using System.Runtime.InteropServices;
using OpalShell.Core;
using Windows.Foundation;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace OpalShell.Platform;

/// <summary>
/// The notifications that Windows shows. Its own event for new ones is only for packaged apps, so this listens to the log that
/// Windows keeps of them, which says that there is one but not what is in it. Reading can be slow: call it from a ShellWorker.
/// </summary>
public sealed class Notices : IDisposable
{
    const string Log = "Microsoft-Windows-PushNotification-Platform/Operational";
    const string Delivered = "*[System[(EventID=3052)]]";
    static readonly TimeSpan patience = TimeSpan.FromSeconds(3);

    readonly UserNotificationListener listener = UserNotificationListener.Current;
    readonly Callback told; // kept for as long as Windows may call it
    readonly nint subscription;
    HashSet<uint> seen = [];

    /// <summary>There may be a new one. Called on a thread of Windows.</summary>
    public event Action? Changed;

    /// <exception cref="Win32Exception">Windows doesn't let this program listen.</exception>
    public Notices()
    {
        if (IsAllowed) seen = All().Select(n => n.Id).ToHashSet(); // what is there already isn't news
        told = (action, _, _) =>
        {
            if (action == 1) Changed?.Invoke(); // EvtSubscribeActionDeliver
            return 0;
        };
        subscription = EvtSubscribe(0, 0, Log, Delivered, 0, 0, told, 1); // EvtSubscribeToFutureEvents
        if (subscription == 0) throw new Win32Exception();
    }

    bool IsAllowed => listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed;

    /// <summary>False if the user has turned this off in Windows' privacy settings.</summary>
    public static bool CanRead() => UserNotificationListener.Current.GetAccessStatus() != UserNotificationListenerAccessStatus.Denied;

    /// <summary>Whether Windows still has to ask the user.</summary>
    public bool MustAsk => listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Unspecified;

    /// <summary>Lets Windows ask. Only on a thread with windows.</summary>
    public static void Ask() => _ = UserNotificationListener.Current.RequestAccessAsync();

    /// <summary>The latest one that wasn't there at the last reading, or null. Also null while the user doesn't want to be disturbed.</summary>
    /// <exception cref="COMException">Windows' notifications don't answer.</exception>
    /// <exception cref="TimeoutException">Nor in time.</exception>
    public Notice? Read()
    {
        if (!IsAllowed) return null;
        IReadOnlyList<UserNotification> all = All();
        var latest = Notice.Latest(all.Select(n => (n.Id, n.CreationTime)), seen, DateTimeOffset.Now);
        seen = all.Select(n => n.Id).ToHashSet();
        if (latest is not { } found || DoNotDisturb) return null;
        UserNotification its = all.First(n => n.Id == found.Id);
        var (name, target) = App(its);
        return Notice.From(its.Id, name, its.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text) ?? [], target, its.CreationTime);
    }

    IReadOnlyList<UserNotification> All() => Wait(listener.GetNotificationsAsync(NotificationKinds.Toast));

    /// <summary>Windows 11 can say so since version 22H2.</summary>
    static bool DoNotDisturb => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) && ToastNotificationManager.GetDefault().NotificationMode != ToastNotificationMode.Unrestricted;

    static (string? Name, string? Target) App(UserNotification its)
    {
        try
        {
            string target = AppWindows.AppsFolder + its.AppInfo.AppUserModelId;
            return (its.AppInfo.DisplayInfo.DisplayName, ShellName.Exists(target) ? target : null);
        }
        catch (Exception ex) when (ex is COMException or NullReferenceException or ArgumentException) { return (null, null); } // some senders aren't apps
    }

    /// <summary>Takes one off Windows' own list.</summary>
    public void Remove(uint id)
    {
        try { listener.RemoveNotification(id); }
        catch (Exception ex) when (ex is COMException or ArgumentException) { } // it has gone already
    }

    static T Wait<T>(IAsyncOperation<T> operation) => Task.Run(() => operation.AsTask()).WaitAsync(patience).GetAwaiter().GetResult();

    public void Dispose() => EvtClose(subscription);

    delegate uint Callback(int action, nint context, nint item);
    [DllImport("wevtapi", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint EvtSubscribe(nint session, nint signal, string channel, string query, nint bookmark, nint context, Callback callback, uint flags);
    [DllImport("wevtapi")] static extern bool EvtClose(nint item);
}
