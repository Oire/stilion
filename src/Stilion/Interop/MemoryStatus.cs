using System.Runtime.InteropServices;

namespace Oire.Stilion.Interop;

/// <summary><c>MEMORYSTATUSEX</c> (<c>sysinfoapi.h</c>): the computer's memory, in bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MemoryStatus {
    /// <summary><c>dwLength</c>: the size of the structure, which the caller sets.</summary>
    public uint Size;

    /// <summary><c>dwMemoryLoad</c>: how much of the physical memory is in use, in percent.</summary>
    public uint Load;

    /// <summary><c>ullTotalPhys</c>.</summary>
    public ulong TotalPhysical;

    /// <summary><c>ullAvailPhys</c>: the physical memory that can be taken at once.</summary>
    public ulong AvailablePhysical;

    /// <summary><c>ullTotalPageFile</c>.</summary>
    public ulong TotalPageFile;

    /// <summary><c>ullAvailPageFile</c>: the most this process can still commit.</summary>
    public ulong AvailablePageFile;

    /// <summary><c>ullTotalVirtual</c>.</summary>
    public ulong TotalVirtual;

    /// <summary><c>ullAvailVirtual</c>.</summary>
    public ulong AvailableVirtual;

    /// <summary><c>ullAvailExtendedVirtual</c>, always 0.</summary>
    public ulong AvailableExtendedVirtual;

    /// <summary>
    /// The memory free now, in bytes: what's left of the physical memory or, when that is less, of what may be committed.
    /// </summary>
    /// <returns>The free memory; null when Windows doesn't say.</returns>
    public static long? ReadFree() {
        MemoryStatus status = new() { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        return NativeMethods.GlobalMemoryStatus(ref status)
            ? (long)Math.Min(status.AvailablePhysical, status.AvailablePageFile)
            : null;
    }
}
