using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>
/// Encrypts a password so that only this computer can read it. Every account of the computer could decrypt it, so the
/// file also has to be in a folder that only administrators and the account of the report can read.
/// </summary>
internal static class MachineSecret {
    private const int EntropyLength = 32;
    private const int LocalMachine = 0x4;
    private const int NoPrompt = 0x1;

    internal static byte[] Protect(string secret) {
        byte[] entropy = new byte[EntropyLength];
        using (RandomNumberGenerator random = RandomNumberGenerator.Create()) { random.GetBytes(entropy); }
        byte[] plain = Encoding.UTF8.GetBytes(secret);
        try {
            return entropy.Concat(Transform(plain, entropy, protect: true)).ToArray();
        } finally {
            Array.Clear(plain, 0, plain.Length);
        }
    }

    internal static string Unprotect(byte[] data) {
        if (data.Length <= EntropyLength) { throw new CryptographicException("The saved password of the mail server is damaged. Register the report again with -MailCredential."); }
        byte[] plain = Transform(data.Skip(EntropyLength).ToArray(), data.Take(EntropyLength).ToArray(), protect: false);
        try {
            return Encoding.UTF8.GetString(plain);
        } finally {
            Array.Clear(plain, 0, plain.Length);
        }
    }

    private static byte[] Transform(byte[] input, byte[] entropy, bool protect) {
        DataBlob source = Allocate(input), salt = Allocate(entropy), result = default;
        try {
            bool succeeded = protect
                ? CryptProtectData(ref source, null, ref salt, IntPtr.Zero, IntPtr.Zero, LocalMachine | NoPrompt, ref result)
                : CryptUnprotectData(ref source, IntPtr.Zero, ref salt, IntPtr.Zero, IntPtr.Zero, NoPrompt, ref result);
            if (!succeeded) {
                string reason = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                throw new CryptographicException(protect
                    ? $"Windows could not encrypt the password of the mail server: {reason}"
                    : $"The saved password of the mail server can't be read on this computer: {reason} Register the report again with -MailCredential.");
            }
            byte[] output = new byte[result.Length];
            Marshal.Copy(result.Data, output, 0, output.Length);
            return output;
        } finally {
            Free(source, Marshal.FreeHGlobal);
            Free(salt, Marshal.FreeHGlobal);
            Free(result, static data => LocalFree(data));
        }
    }

    private static DataBlob Allocate(byte[] data) {
        var blob = new DataBlob { Length = data.Length, Data = Marshal.AllocHGlobal(Math.Max(1, data.Length)) };
        Marshal.Copy(data, 0, blob.Data, data.Length);
        return blob;
    }

    private static void Free(DataBlob blob, Action<IntPtr> free) {
        if (blob.Data == IntPtr.Zero) { return; }
        for (int index = 0; index < blob.Length; index++) { Marshal.WriteByte(blob.Data, index, 0); }
        free(blob.Data);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob {
        internal int Length;
        internal IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob data, string? description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob result);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob data, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob result);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
