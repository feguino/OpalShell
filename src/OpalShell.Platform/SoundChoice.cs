using System.Runtime.InteropServices;
using static OpalShell.Platform.CoreAudio;

namespace OpalShell.Platform;

/// <summary>
/// Chooses the sound device in use. Windows has no documented way to do that, so this uses the one its own settings use. Many
/// programs do, but it could change with any version of Windows: everything about it is in this file, and it says if it failed.
/// </summary>
static class SoundChoice
{
    /// <param name="role">Multimedia also covers everything else that isn't a call.</param>
    /// <returns>False if the device isn't in use afterwards.</returns>
    public static bool Set(IMMDeviceEnumerator devices, string id, int flow, int role)
    {
        object? made = null;
        try
        {
            made = new PolicyConfig();
            var policy = (IPolicyConfig)made;
            if (role == Multimedia && policy.SetDefaultEndpoint(id, CoreAudio.Console) != 0) return false;
            return policy.SetDefaultEndpoint(id, role) == 0 && DefaultId(devices, flow, role) == id;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { return false; } // Windows no longer has it
        finally { if (made != null) Marshal.ReleaseComObject(made); }
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfig;

    // The unused methods hold their place in the interface.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
