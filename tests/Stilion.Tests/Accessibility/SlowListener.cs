using System.Diagnostics;
using System.Runtime.InteropServices;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Takes as long over each item of a tree that is made or removed as JAWS does, so a test finds work that is quick by itself
/// and slow with a screen reader running. It hears the process's WinEvents in context, as JAWS does: whoever raised one waits
/// until it's done with it.
/// </summary>
/// <remarks>
/// The times were measured with JAWS listening: a batch of 200 items took 86 ms to add and 20,000 items 3.9 seconds to
/// remove, where 17 ms and 0.06 seconds were enough without it. Create it and dispose of it on the GUI thread.
/// </remarks>
internal sealed class SlowListener: IDisposable {
    /// <summary>What an item made takes.</summary>
    private static readonly TimeSpan CreateTime = TimeSpan.FromMilliseconds(0.34);

    /// <summary>What an item removed takes.</summary>
    private static readonly TimeSpan DestroyTime = TimeSpan.FromMilliseconds(0.19);

    // Kept in a field so the delegate outlives the hook that calls it.
    private readonly WinEventProc callback;
    private nint hook;

    /// <summary>Starts listening to this process.</summary>
    /// <exception cref="InvalidOperationException">Not on the GUI thread, or the hook couldn't be set.</exception>
    public SlowListener() {
        Application.VerifyAccess();
        callback = OnEvent;
        // In context, the callback must be a module's, though in the process that set the hook any function can be called.
        hook = NativeMethods.SetWinEventHook(
            WinEvent.ObjectCreate,
            WinEvent.ObjectDestroy,
            NativeLibrary.GetMainProgramHandle(),
            Marshal.GetFunctionPointerForDelegate(callback),
            (uint)Environment.ProcessId,
            0,
            WinEvent.InContext
        );
        if (hook == 0) {
            throw new InvalidOperationException($"SetWinEventHook failed (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    /// <summary>How many items, or windows, were made.</summary>
    public int Created { get; private set; }

    /// <summary>How many items, or windows, were removed.</summary>
    public int Destroyed { get; private set; }

    /// <summary>
    /// How long the events so far took: by what each is meant to take, so a busy computer makes no difference.
    /// </summary>
    public TimeSpan TimeTaken => Created * CreateTime + Destroyed * DestroyTime;

    /// <summary>Stops listening.</summary>
    public void Dispose() {
        if (hook != 0) {
            NativeMethods.UnhookWinEvent(hook);
            hook = 0;
        }

        GC.KeepAlive(callback);
    }

    private void OnEvent(
        nint eventHook,
        uint eventType,
        nint eventWindow,
        int objectId,
        int childId,
        uint threadId,
        uint time
    ) {
        var started = Stopwatch.GetTimestamp();
        var isCreated = eventType == WinEvent.ObjectCreate;
        if (isCreated) {
            Created++;
        } else {
            Destroyed++;
        }

        while (Stopwatch.GetElapsedTime(started) < (isCreated ? CreateTime : DestroyTime)) {
            Thread.SpinWait(20);
        }
    }
}
