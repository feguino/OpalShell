using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace OpalShell.Platform;

/// <summary>Texts that work like a password, kept so that only this Windows user on this PC can read them.</summary>
public static unsafe class Secrets
{
    public static string Protect(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        try { return Convert.ToBase64String(Turn(bytes, true) ?? throw new Win32Exception()); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    /// <returns>Null if it was made by another user or on another PC, or is damaged.</returns>
    public static string? Read(string secret)
    {
        var bytes = new byte[secret.Length];
        return Convert.TryFromBase64String(secret, bytes, out int length) && length > 0 && Turn(bytes[..length], false) is { } text ? Encoding.UTF8.GetString(text) : null;
    }

    static byte[]? Turn(byte[] bytes, bool protect)
    {
        fixed (byte* data = bytes)
        {
            var from = new Blob { Size = bytes.Length, Data = data };
            const uint quiet = 1; // CRYPTPROTECT_UI_FORBIDDEN
            if (!(protect ? CryptProtectData(from, null, 0, 0, 0, quiet, out Blob to) : CryptUnprotectData(from, 0, 0, 0, 0, quiet, out to))) return null;
            var all = new Span<byte>(to.Data, to.Size);
            byte[] result = all.ToArray();
            all.Clear();
            Marshal.FreeHGlobal((nint)to.Data); // LocalFree
            return result;
        }
    }

    struct Blob { public int Size; public byte* Data; }

    [DllImport("crypt32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptProtectData(in Blob from, string? name, nint more, nint reserved, nint prompt, uint flags, out Blob to);
    [DllImport("crypt32", SetLastError = true)] static extern bool CryptUnprotectData(in Blob from, nint name, nint more, nint reserved, nint prompt, uint flags, out Blob to);
}
