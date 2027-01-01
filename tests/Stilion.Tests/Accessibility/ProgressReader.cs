using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Reads progress bars as a screen reader in another process does: a bar tells that its value changed, and the reader then
/// asks it for its name and its value, which the GUI thread answers only when it's free. It runs on a thread of its own, so
/// it's made and disposed of anywhere.
/// </summary>
internal sealed class ProgressReader: IDisposable {
    private readonly ConcurrentQueue<(string? Name, string? Value, TimeSpan Wait)> readings = [];
    private readonly Thread thread;
    private readonly WinEventProc callback;
    private Dispatcher? dispatcher;

    /// <summary>Starts listening to this process.</summary>
    /// <exception cref="InvalidOperationException">The hook couldn't be set.</exception>
    public ProgressReader() {
        callback = OnEvent;
        using ManualResetEventSlim isReady = new();
        nint hook = 0;
        thread = new Thread(() => {
            hook = NativeMethods.SetWinEventHook(
                WinEvent.ObjectValueChange,
                WinEvent.ObjectValueChange,
                0,
                Marshal.GetFunctionPointerForDelegate(callback),
                (uint)Environment.ProcessId,
                0,
                WinEvent.OutOfContext
            );
            dispatcher = Dispatcher.CurrentDispatcher;
            isReady.Set();
            if (hook != 0) {
                Dispatcher.Run();
                NativeMethods.UnhookWinEvent(hook);
            }
        }) {
            IsBackground = true,
            Name = nameof(ProgressReader),
            // What it misses must be the GUI thread's doing, not that of whatever else the computer is busy with.
            Priority = ThreadPriority.Highest,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        isReady.Wait();
        if (hook == 0) {
            throw new InvalidOperationException("SetWinEventHook failed.");
        }
    }

    /// <summary>What was read for each change, in order, and how long the answer took.</summary>
    public IReadOnlyList<(string? Name, string? Value, TimeSpan Wait)> Readings => [.. readings];

    /// <summary>Stops listening. An answer under way is waited for, so not on the GUI thread, which gives it.</summary>
    public void Dispose() {
        dispatcher!.InvokeShutdown();
        thread.Join();
        GC.KeepAlive(callback);
    }

    private void OnEvent(nint eventHook, uint eventType, nint window, int objectId, int childId, uint threadId, uint time) {
        if (objectId != ObjectId.Client) {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        try {
            var read = MsaaReader.Read(window, objectId);
            if (read.Role == MsaaReader.RoleProgressBar) {
                readings.Enqueue((read.Name, read.Value, Stopwatch.GetElapsedTime(started)));
            }
        } catch (Exception error) when (error is InvalidOperationException or COMException or ArgumentException) {
            // The bar went with its dialog, before it was asked or between two questions, which are then invalid arguments.
        }
    }
}
