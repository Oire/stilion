using HandleFlag = Oire.Stilion.Utils.Constants.HandleFlag;
using StandardStream = Oire.Stilion.Utils.Constants.StandardStream;

namespace Oire.Stilion.Utils;

/// <summary>
/// The output of the command line that started Stilion, which is a GUI program and so has no console of its
/// own.
/// </summary>
internal static class StandardStreams {
    /// <summary>Where the search for the caller's handles ends: far above what a process starts with.</summary>
    private const int HighestHandle = 0x10000;

    /// <summary>
    /// Prints <paramref name="text"/> and a line break where the caller sees it: in its file or pipe, or else in
    /// its terminal. False when there's neither, as when File Explorer started Stilion.
    /// </summary>
    public static bool TryWriteLine(string text) {
        // Never the terminal when there is an output already, or a caller that redirects it would get nothing.
        if (NativeMethods.GetFileType(NativeMethods.GetStdHandle(StandardStream.Output)) != StandardStream.Nowhere) {
            Console.Out.WriteLine(text);
            return true;
        }

        if (!NativeMethods.AttachConsole(StandardStream.ParentConsole)) {
            return false;
        }

        // Opened by name: Console.Out finds the terminal from cmd.exe and PowerShell, but not from Git Bash.
        using FileStream screen = new(
            StandardStream.ConsoleScreen,
            FileMode.Open,
            FileAccess.Write,
            FileShare.ReadWrite
        );
        using StreamWriter writer = new(screen);
        writer.WriteLine(text);
        return true;
    }

    /// <summary>
    /// Closes every file, pipe and console the caller passed on to Stilion for writing. A caller that reads the
    /// command's output to its end, as <c>$x = stilion .</c> does in PowerShell, would otherwise wait until Stilion
    /// exits. Call it as the process starts; nothing can be printed after it.
    /// </summary>
    /// <remarks>
    /// The standard streams aren't enough: <c>start</c> in <c>stilion.cmd</c> gives Stilion none, yet passes on
    /// every handle cmd.exe has, the caller's output among them. What Stilion opened itself isn't marked as
    /// inherited. The kind of a handle comes from <c>NtQueryObject</c>, which never waits;
    /// <c>GetFileType</c> can, while another program uses the same pipe.
    /// </remarks>
    public static void Release() {
        foreach (var stream in new[] { StandardStream.Output, StandardStream.Error }) {
            NativeMethods.SetStdHandle(stream, 0);
        }

        if (!NativeMethods.GetProcessHandleCount(NativeMethods.GetCurrentProcess(), out var left)) {
            return;
        }

        // Handles are multiples of 4, and Windows gives the lowest free one.
        for (nint handle = 4; left > 0 && handle <= HighestHandle; handle += 4) {
            if (!NativeMethods.GetHandleInformation(handle, out var flags)) {
                continue;
            }

            left--;
            if ((flags & HandleFlag.Inherit) != 0 && NativeMethods.WritesToFile(handle)) {
                NativeMethods.CloseHandle(handle);
            }
        }
    }
}
