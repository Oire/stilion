using System.Runtime.InteropServices;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Records the MSAA WinEvents this process raises for one window, or for all of them, through an out-of-context
/// <c>SetWinEventHook</c>, the way a screen reader hears an edit control. Create it and dispose of
/// it on the GUI thread: the hook calls back through that thread's message loop, so events arrive
/// only while the loop runs, such as while awaiting <see cref="Gui.WaitUntil"/>.
/// </summary>
/// <remarks>
/// Every event for the window is kept, so a failing test can say what came;
/// <see cref="Announced"/> holds those a screen reader acts on.
/// </remarks>
internal sealed class WinEventRecorder: IDisposable {
    /// <summary><c>EVENT_MIN</c> (<c>WinUser.h</c>).</summary>
    private const uint EventMin = 0x00000001;

    /// <summary><c>EVENT_MAX</c> (<c>WinUser.h</c>).</summary>
    private const uint EventMax = 0x7FFFFFFF;

    private readonly nint window;
    private readonly List<RecordedWinEvent> events = [];

    // Kept in a field so the delegate outlives the hook that calls it.
    private readonly WinEventProc callback;
    private nint hook;

    /// <summary>Starts recording the events for <paramref name="window"/>.</summary>
    /// <param name="window">
    /// The window handle, such as a text control's <see cref="Window.NativeHandle"/>; 0 for every window of the process.
    /// </param>
    /// <exception cref="InvalidOperationException">Not on the GUI thread, or the hook couldn't be set.</exception>
    public WinEventRecorder(nint window) {
        if (!Application.IsGuiThread) {
            throw new InvalidOperationException(
                "A WinEvent recorder must be created on the GUI thread, whose message loop delivers its events."
            );
        }

        this.window = window;
        callback = OnEvent;
        hook = NativeMethods.SetWinEventHook(
            EventMin,
            EventMax,
            0,
            Marshal.GetFunctionPointerForDelegate(callback),
            (uint)Environment.ProcessId,
            0,
            WinEvent.OutOfContext
        );
        if (hook == 0) {
            throw new InvalidOperationException($"SetWinEventHook failed (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    /// <summary>Every event recorded for the window so far, in the order they came.</summary>
    public IReadOnlyList<RecordedWinEvent> Events => [.. events];

    /// <summary>The recorded events a screen reader acts on for an edit control.</summary>
    public IReadOnlyList<RecordedWinEvent> Announced => [.. events.Where(recorded => recorded.IsAnnounced)];

    /// <summary>Forgets the events recorded so far.</summary>
    public void Clear() => events.Clear();

    /// <summary>Stops recording.</summary>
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
        // Out of context, the callback runs on the GUI thread's message loop, so no lock is needed.
        if (eventHook == hook && (window == 0 || eventWindow == window)) {
            events.Add(new RecordedWinEvent(eventType, objectId, childId));
        }
    }
}
