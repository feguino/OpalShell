using System.ComponentModel;
using System.Net.Http;
using System.Net.Sockets;

namespace OpalShell.Core;

/// <summary>Why a service on the internet couldn't be asked, for the log.</summary>
public static class WebFailure
{
    /// <summary>Only fixed words and numbers: the messages of the exceptions could name the service or the place.</summary>
    public static string Describe(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: { } status }) return $"the service answers {(int)status}";
        var parts = new List<string>();
        if (ex is HttpRequestException { HttpRequestError: not HttpRequestError.Unknown and var kind }) parts.Add($"{kind}");
        for (Exception? inner = ex; inner != null; inner = inner.InnerException)
            if (inner is SocketException socket) parts.Add($"{socket.SocketErrorCode} {socket.NativeErrorCode}");
            else if (inner is Win32Exception windows) parts.Add($"Windows error 0x{windows.NativeErrorCode:X8}");
            else if (inner != ex) parts.Add(inner.GetType().Name);
        return parts.Count == 0 ? ex.GetType().Name : $"{ex.GetType().Name} ({string.Join(", ", parts)})";
    }
}
