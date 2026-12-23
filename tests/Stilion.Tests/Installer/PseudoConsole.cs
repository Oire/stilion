using System.Collections;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Oire.Stilion.Tests.Installer;

/// <summary>
/// Runs a command line in a terminal without a window (a Windows pseudoconsole), and gives what its screen
/// showed: what a program prints to its terminal reaches no pipe.
/// </summary>
internal static partial class PseudoConsole {
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const int UseStandardHandles = 0x00000100;
    private const nint PseudoConsoleAttribute = 0x00020016;
    private const uint Succeeded = 0;

    /// <summary>
    /// The text the terminal showed until <paramref name="commandLine"/> ended, among the escape sequences that
    /// draw it.
    /// </summary>
    /// <param name="commandLine">The program and its arguments.</param>
    /// <param name="folder">The folder it runs in.</param>
    /// <param name="path">Its <c>PATH</c>.</param>
    /// <param name="timeout">How long it may take before it is stopped.</param>
    public static Task<string> RunAsync(string commandLine, string folder, string path, TimeSpan timeout) =>
        Task.Run(() => Run(commandLine, folder, path, timeout));

    private static unsafe string Run(string commandLine, string folder, string path, TimeSpan timeout) {
        Check(CreatePipe(out var inputEnd, out var input, 0, 0));
        Check(CreatePipe(out var output, out var outputEnd, 0, 0));
        using (input)
        using (output) {
            nint console;
            // 120 columns by 30 rows.
            using (inputEnd)
            using (outputEnd) {
                Marshal.ThrowExceptionForHR(CreatePseudoConsole((30 << 16) | 120, inputEnd, outputEnd, 0, out console));
            }

            // Read all along: the console waits once its pipe is full, and as it closes.
            var screen = Task.Run(() => {
                using FileStream stream = new(output, FileAccess.Read);
                using StreamReader reader = new(stream, Encoding.UTF8);
                return reader.ReadToEnd();
            });
            try {
                nuint size = 0;
                InitializeProcThreadAttributeList(0, 1, 0, ref size);
                var attributes = Marshal.AllocHGlobal((nint)size);
                try {
                    Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref size));
                    Check(UpdateProcThreadAttribute(attributes, 0, PseudoConsoleAttribute, console, IntPtr.Size, 0, 0));
                    // Empty handles given on purpose: the program would otherwise get the test run's own output.
                    StartupInfo startup = new() {
                        Size = sizeof(StartupInfo),
                        Flags = UseStandardHandles,
                        Attributes = attributes,
                    };
                    Check(CreateProcess(
                        null,
                        [.. commandLine, '\0'],
                        0,
                        0,
                        false,
                        ExtendedStartupInfoPresent | CreateUnicodeEnvironment,
                        EnvironmentWith(path),
                        folder,
                        startup,
                        out var process
                    ));
                    CloseHandle(process.Thread);
                    using SafeProcessHandle handle = new(process.Process, ownsHandle: true);
                    if (WaitForSingleObject(handle, (uint)timeout.TotalMilliseconds) != Succeeded) {
                        TerminateProcess(handle, 1);
                        throw new TimeoutException($"{commandLine} didn't end.");
                    }
                } finally {
                    Marshal.FreeHGlobal(attributes);
                }
            } finally {
                ClosePseudoConsole(console);
            }

            return screen.GetAwaiter().GetResult();
        }
    }

    /// <summary>The test run's own environment with another <c>PATH</c>, as <c>CreateProcessW</c> takes it.</summary>
    private static string EnvironmentWith(string path) {
        SortedDictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables()) {
            variables[(string)variable.Key] = (string)variable.Value!;
        }

        variables["PATH"] = path;
        return String.Concat(variables.Select(variable => $"{variable.Key}={variable.Value}\0")) + '\0';
    }

    private static void Check(bool succeeded) {
        if (!succeeded) {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint security, uint size);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CreatePseudoConsole(
        int size,
        SafeFileHandle input,
        SafeFileHandle output,
        uint flags,
        out nint console
    );

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial void ClosePseudoConsole(nint console);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InitializeProcThreadAttributeList(nint list, int count, uint flags, ref nuint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateProcThreadAttribute(
        nint list,
        uint flags,
        nint attribute,
        nint value,
        nint size,
        nint previous,
        nint returned
    );

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcess(
        string? application,
        [In, Out] char[] commandLine,
        nint processSecurity,
        nint threadSecurity,
        [MarshalAs(UnmanagedType.Bool)] bool inherit,
        uint flags,
        string environment,
        string folder,
        in StartupInfo startup,
        out ProcessInformation process
    );

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(SafeProcessHandle process, uint exitCode);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    /// <summary><c>STARTUPINFOEXW</c> (<c>WinBase.h</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short ShowWindow, ReservedSize;
        public nint ReservedData, Input, Output, Error, Attributes;
    }

    /// <summary><c>PROCESS_INFORMATION</c> (<c>processthreadsapi.h</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }
}
