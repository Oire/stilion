using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Oire.Punctum.Utils.Constants;
using Serilog;
using SubclassMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Services.Session;

/// <summary>
/// Hears Windows end the session (sign out, restart, shut down) on a top-level window, before
/// wxWidgets does: <c>WM_QUERYENDSESSION</c> and <c>WM_ENDSESSION</c>, which the window's subclass
/// passes on once its handler has run.
/// </summary>
/// <remarks>
/// <para>
/// WxKit raises neither as an event: wxWidgets sends <c>wxEVT_QUERY_END_SESSION</c> and
/// <c>wxEVT_END_SESSION</c> to the application object, which WxKit doesn't let handlers bind to, and
/// its default <c>OnQueryEndSession</c> closes every top-level window as if the user had, then
/// <c>OnEndSession</c> ends the process with <c>exit</c>. The app must know first, so that closing a
/// window then backs up rather than asks, and nothing it does then shows anything.
/// </para>
/// <para>
/// The subclass procedure is a static <see cref="UnmanagedCallersOnlyAttribute"/> method, so it works
/// under Native AOT; it reaches the listener through a <see cref="GCHandle"/>. An exception from a
/// handler is logged and goes no further: it can't cross into Windows. It removes itself on
/// <c>WM_NCDESTROY</c>, as comctl32 asks. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed unsafe class EndSessionListener: IDisposable {
    /// <summary>The subclass's ID, which with the procedure names it to comctl32.</summary>
    private const nuint SubclassId = 1;

    private readonly nint handle;
    private readonly Action querying;
    private readonly Action<bool> ended;
    private GCHandle self;

    private EndSessionListener(nint handle, Action querying, Action<bool> ended) {
        this.handle = handle;
        this.querying = querying;
        this.ended = ended;
    }

    /// <summary>Whether it still listens: neither <see cref="Dispose"/> nor the window's end has come.</summary>
    public bool IsAttached => self.IsAllocated;

    /// <summary>
    /// Listens on the top-level window <paramref name="handle"/>: <paramref name="querying"/> runs when
    /// Windows asks whether the session may end (<c>WM_QUERYENDSESSION</c>), and
    /// <paramref name="ended"/> when it says whether it does (<c>WM_ENDSESSION</c>), with true when it
    /// does, false when something refused; each before the window's own handling of the message.
    /// </summary>
    /// <exception cref="InvalidOperationException">The handle is 0, or the window couldn't be subclassed.</exception>
    public static EndSessionListener Attach(nint handle, Action querying, Action<bool> ended) {
        ArgumentNullException.ThrowIfNull(querying);
        ArgumentNullException.ThrowIfNull(ended);
        if (handle == 0) {
            throw new InvalidOperationException("Listening for the end of the session: the window has no handle.");
        }

        EndSessionListener listener = new(handle, querying, ended);
        listener.self = GCHandle.Alloc(listener);
        if (!SubclassMethods.SetWindowSubclass(handle, &SubclassProc, SubclassId, (nuint)GCHandle.ToIntPtr(listener.self))) {
            listener.self.Free();
            throw new InvalidOperationException("Listening for the end of the session: SetWindowSubclass failed.");
        }

        return listener;
    }

    /// <summary>Stops listening. Nothing happens once the window is destroyed: the subclass went with it.</summary>
    public void Dispose() => Detach(isSubclassed: true);

    /// <summary>Takes the subclass away when <paramref name="isSubclassed"/>, and lets the listener go.</summary>
    private void Detach(bool isSubclassed) {
        if (!self.IsAllocated) {
            return;
        }

        if (isSubclassed) {
            SubclassMethods.RemoveWindowSubclass(handle, &SubclassProc, SubclassId);
        }

        self.Free();
    }

    /// <summary>Runs <paramref name="handler"/>, logging what it throws, which mustn't reach Windows.</summary>
    private static void RunSafely(Action handler, string message) {
        try {
            handler();
        } catch (Exception error) when (error is not OutOfMemoryException) {
            Log.ForContext<EndSessionListener>().Error(error, "Unable to handle {Message}", message);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint SubclassProc(
        nint window,
        int message,
        nint wParam,
        nint lParam,
        nuint subclassId,
        nuint referenceData
    ) {
        var listener = referenceData == 0 ? null : GCHandle.FromIntPtr((nint)referenceData).Target as EndSessionListener;
        switch (message) {
            case WindowMessage.WmQueryEndSession when listener is not null:
                RunSafely(listener.querying, "WM_QUERYENDSESSION");
                break;
            case WindowMessage.WmEndSession when listener is not null:
                var isEnding = wParam != 0;
                RunSafely(() => listener.ended(isEnding), "WM_ENDSESSION");
                break;
            case WindowMessage.WmNcDestroy:
                // The window's last message: the subclass goes, as comctl32 asks.
                if (listener is not null) {
                    listener.Detach(isSubclassed: true);
                } else {
                    SubclassMethods.RemoveWindowSubclass(window, &SubclassProc, subclassId);
                }

                break;
        }

        return SubclassMethods.DefSubclassProc(window, message, wParam, lParam);
    }
}
