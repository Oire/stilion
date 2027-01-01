using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Runs programs that open windows on a Windows desktop of their own, so nothing shows on the desktop someone is
/// working on: beside the user's (Run), or in a window station apart, with a clipboard of its own (RunApart). The
/// scripts compile this file with Add-Type.
/// </summary>
public static class DesktopRunner {
    private const uint GenericAll = 0x10000000;
    private const uint CreateNoWindow = 0x08000000;

    /// <summary>UOI_NAME: an object's name.</summary>
    private const int ObjectName = 2;

    /// <summary>
    /// The memory for a desktop's windows, in kilobytes: what the user's desktops have. Outside the user's window
    /// station a desktop would get 768, which a test run could fill.
    /// </summary>
    private const uint HeapKilobytes = 20480;

    /// <summary>Held while another window station is the process's, since it's the whole process's.</summary>
    private static readonly object StationLock = new object();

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
    private static extern IntPtr CreateDesktopExW(
        string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security, uint heapKilobytes,
        IntPtr reserved);

    [DllImport("user32")]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowStationW(string name, int flags, uint access, IntPtr security);

    [DllImport("user32")]
    private static extern bool CloseWindowStation(IntPtr station);

    [DllImport("user32")]
    private static extern IntPtr GetProcessWindowStation();

    [DllImport("user32", SetLastError = true)]
    private static extern bool SetProcessWindowStation(IntPtr station);

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserObjectInformationW(
        IntPtr handle, int index, StringBuilder value, int bytes, out int bytesNeeded);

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

    /// <summary>
    /// The name of the process's window station, whose desktops share the clipboard: WinSta0, the only one with a screen,
    /// for a program the user started.
    /// </summary>
    public static string Station {
        get {
            lock (StationLock) {
                return NameOf(GetProcessWindowStation());
            }
        }
    }

    /// <summary>Runs a command on a new desktop, or on the current one when desktopName is empty. Either way it has
    /// the user's clipboard. Returns its exit code, or null when it had to be stopped.</summary>
    public static int? Run(string desktopName, string command, string folder, uint milliseconds) {
        if (string.IsNullOrEmpty(desktopName)) {
            return Start(null, command, folder, milliseconds);
        }

        string station;
        IntPtr desktop;
        // Together: a command that runs apart beside this one makes another station the process's for a moment.
        lock (StationLock) {
            station = NameOf(GetProcessWindowStation());
            desktop = CreateDesktop(desktopName);
        }

        try {
            return Start(station + "\\" + desktopName, command, folder, milliseconds);
        } finally {
            CloseDesktop(desktop);
        }
    }

    /// <summary>
    /// Runs a command on a new desktop outside the user's window station, so it has another clipboard, and can neither
    /// read nor change the user's. Returns its exit code, or null when it had to be stopped.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only an administrator may name a window station. Without a name, Windows gives the one of the logon session:
    /// commands run this way at the same time share its clipboard. It goes when the last of them ends.
    /// </para>
    /// <para>
    /// Windows takes such a station to have no screen: no window there counts as visible (IsWindowVisible) or is
    /// drawn, and controls have no visual styles.
    /// </para>
    /// </remarks>
    public static int? RunApart(string desktopName, string command, string folder, uint milliseconds) {
        var station = CreateWindowStationW(null, 0, GenericAll, IntPtr.Zero);
        if (station == IntPtr.Zero) {
            throw new Win32Exception();
        }

        try {
            var desktop = CreateDesktopIn(station, desktopName);
            try {
                return Start(NameOf(station) + "\\" + desktopName, command, folder, milliseconds);
            } finally {
                CloseDesktop(desktop);
            }
        } finally {
            CloseWindowStation(station);
        }
    }

    /// <summary>Creates a desktop in the window station that is the process's, with <see cref="StationLock"/> held.</summary>
    private static IntPtr CreateDesktop(string name) {
        var desktop = CreateDesktopExW(
            name, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero, HeapKilobytes, IntPtr.Zero);
        if (desktop == IntPtr.Zero) {
            throw new Win32Exception();
        }

        return desktop;
    }

    /// <summary>Creates a desktop in another window station, which is the process's meanwhile.</summary>
    private static IntPtr CreateDesktopIn(IntPtr station, string name) {
        lock (StationLock) {
            var own = GetProcessWindowStation();
            if (!SetProcessWindowStation(station)) {
                throw new Win32Exception();
            }

            try {
                return CreateDesktop(name);
            } finally {
                SetProcessWindowStation(own);
            }
        }
    }

    private static string NameOf(IntPtr station) {
        var name = new StringBuilder(256);
        int bytesNeeded;
        if (!GetUserObjectInformationW(station, ObjectName, name, name.Capacity * sizeof(char), out bytesNeeded)) {
            throw new Win32Exception();
        }

        return name.ToString();
    }

    /// <summary>Starts a command on a desktop, given with its window station, or on the current one when it's null,
    /// and waits for it. Returns its exit code, or null when it had to be stopped.</summary>
    private static int? Start(string desktop, string command, string folder, uint milliseconds) {
        var startup = new StartupInfo { Desktop = desktop };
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
    }
}
