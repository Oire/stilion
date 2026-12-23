using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Runs programs that open windows on a Windows desktop of their own, so nothing shows on the desktop someone is
/// working on. The scripts compile this file with Add-Type.
/// </summary>
public static class DesktopRunner {
    private const uint GenericAll = 0x10000000;
    private const uint CreateNoWindow = 0x08000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo {
        public int Size;
        public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short ShowWindow, ReservedSize;
        public IntPtr ReservedData, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(
        string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);

    [DllImport("user32")]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(
        string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit,
        uint flags, IntPtr environment, string folder, ref StartupInfo startup, out ProcessInformation process);

    [DllImport("kernel32")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32")]
    private static extern bool GetExitCodeProcess(IntPtr process, out int exitCode);

    [DllImport("kernel32")]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Runs a command on a new desktop, or on the current one when desktopName is empty.
    /// Returns its exit code, or null when it had to be stopped.</summary>
    public static int? Run(string desktopName, string command, string folder, uint milliseconds) {
        var isHidden = !string.IsNullOrEmpty(desktopName);
        var desktop = IntPtr.Zero;
        if (isHidden) {
            desktop = CreateDesktopW(desktopName, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
            if (desktop == IntPtr.Zero) {
                throw new Win32Exception();
            }
        }

        try {
            var startup = new StartupInfo { Desktop = isHidden ? "WinSta0\\" + desktopName : null };
            startup.Size = Marshal.SizeOf(startup);
            ProcessInformation process;
            if (!CreateProcessW(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, CreateNoWindow,
                    IntPtr.Zero, folder, ref startup, out process)) {
                throw new Win32Exception();
            }

            try {
                if (WaitForSingleObject(process.Process, milliseconds) != 0) {
                    using (var running = Process.GetProcessById(process.ProcessId)) {
                        running.Kill(true);
                    }

                    return null;
                }

                int exitCode;
                GetExitCodeProcess(process.Process, out exitCode);
                return exitCode;
            } finally {
                CloseHandle(process.Thread);
                CloseHandle(process.Process);
            }
        } finally {
            if (isHidden) {
                CloseDesktop(desktop);
            }
        }
    }
}
