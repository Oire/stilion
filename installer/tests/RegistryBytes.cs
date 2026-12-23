using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

/// <summary>
/// Registry values as the bytes they are stored in, so that PATH can be compared and put back exactly:
/// <see cref="RegistryKey"/> gives text, without its closing null characters. Test-Installer.ps1 compiles this
/// file with Add-Type.
/// </summary>
public static class RegistryBytes {
    private const int FileNotFound = 2;
    private const int EnvironmentChanged = 0x001A;
    private const int AbortIfHung = 0x0002;
    private static readonly IntPtr Broadcast = new(0xFFFF);

    /// <summary>The value's bytes, and its type; null when there's no such value.</summary>
    public static byte[] Read(RegistryKey key, string name, out int type) {
        var size = 0;
        var error = RegQueryValueExW(key.Handle, name, IntPtr.Zero, out type, null, ref size);
        if (error == FileNotFound) {
            return null;
        }

        ThrowIfFailed(error);
        var bytes = new byte[size];
        ThrowIfFailed(RegQueryValueExW(key.Handle, name, IntPtr.Zero, out type, bytes, ref size));
        return bytes;
    }

    /// <summary>Writes the value with this type and these bytes.</summary>
    public static void Write(RegistryKey key, string name, int type, byte[] bytes) =>
        ThrowIfFailed(RegSetValueExW(key.Handle, name, 0, type, bytes, bytes.Length));

    /// <summary>Tells running programs, File Explorer above all, to read the environment again.</summary>
    public static void AnnounceEnvironmentChange() =>
        SendMessageTimeoutW(Broadcast, EnvironmentChanged, IntPtr.Zero, "Environment", AbortIfHung, 5000, out _);

    private static void ThrowIfFailed(int error) {
        if (error != 0) {
            throw new Win32Exception(error);
        }
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueExW(
        SafeRegistryHandle key, string name, IntPtr reserved, out int type, byte[] data, ref int size);

    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern int RegSetValueExW(
        SafeRegistryHandle key, string name, int reserved, int type, byte[] data, int size);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutW(
        IntPtr window, int message, IntPtr wParam, string lParam, int flags, int milliseconds, out IntPtr result);
}
