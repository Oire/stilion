using System.Runtime.InteropServices;

namespace Oire.Stilion.Utils;

/// <summary>The Win32 functions <see cref="StandardStreams"/> reaches the caller's output with, and lets go of it.</summary>
internal static partial class NativeMethods {
    /// <summary><c>ObjectBasicInformation</c> (<c>winternl.h</c>).</summary>
    private const int ObjectBasicInformation = 0;

    /// <summary><c>ObjectTypeInformation</c> (<c>winternl.h</c>).</summary>
    private const int ObjectTypeInformation = 2;

    /// <summary>The size of <c>PUBLIC_OBJECT_BASIC_INFORMATION</c> (<c>winternl.h</c>), whose second number is the access.</summary>
    private const int BasicInformationSize = 14 * sizeof(uint);

    /// <summary><c>FILE_WRITE_DATA</c> (<c>winnt.h</c>).</summary>
    private const uint WriteAccess = 0x2;

    /// <summary>
    /// Whether the handle writes to a file, a pipe or a console, which Windows calls files alike.
    /// </summary>
    internal static unsafe bool WritesToFile(nint handle) {
        var basic = stackalloc uint[BasicInformationSize / sizeof(uint)];
        if (NtQueryObject(handle, ObjectBasicInformation, basic, BasicInformationSize, out _) != 0
            || (basic[1] & WriteAccess) == 0) {
            return false;
        }

        // A UNICODE_STRING, the type's name, followed by its text and by numbers that aren't read.
        const int size = 1024;
        var type = stackalloc byte[size];
        if (NtQueryObject(handle, ObjectTypeInformation, type, size, out _) != 0) {
            return false;
        }

        ReadOnlySpan<char> name = new(*(char**)(type + IntPtr.Size), *(ushort*)type / sizeof(char));
        return name.SequenceEqual("File");
    }

    /// <summary><c>GetStdHandle</c> (<c>WinBase.h</c>): one of the process's standard streams, 0 when it has none.</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetStdHandle(int stream);

    /// <summary><c>SetStdHandle</c> (<c>WinBase.h</c>).</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetStdHandle(int stream, nint handle);

    /// <summary><c>GetFileType</c> (<c>WinBase.h</c>): what the handle leads to.</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetFileType(nint handle);

    /// <summary><c>CloseHandle</c> (<c>WinBase.h</c>).</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CloseHandle(nint handle);

    /// <summary><c>AttachConsole</c> (<c>WinCon.h</c>): joins a process's console; false when it has none.</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AttachConsole(uint processId);

    /// <summary><c>GetCurrentProcess</c> (<c>processthreadsapi.h</c>).</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint GetCurrentProcess();

    /// <summary><c>GetProcessHandleCount</c> (<c>processthreadsapi.h</c>).</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetProcessHandleCount(nint process, out uint count);

    /// <summary><c>GetHandleInformation</c> (<c>handleapi.h</c>): the handle's flags; false when there's no such handle.</summary>
    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetHandleInformation(nint handle, out uint flags);

    /// <summary><c>NtQueryObject</c> (<c>winternl.h</c>): what kind of object the handle is, and what it may do with it.</summary>
    [LibraryImport("ntdll.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial int NtQueryObject(
        nint handle,
        int informationClass,
        void* information,
        uint length,
        out uint returnedLength
    );
}
