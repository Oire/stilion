using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Interop;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Refuses a RichEdit text control's own UI Automation provider: the control's window is
/// subclassed, and <c>WM_GETOBJECT</c> for <c>UiaRootObjectId</c> is answered with 0, so UI
/// Automation clients read the control through UI Automation's own RichEdit proxy
/// (UIAutomationCore) instead, which keeps the Text pattern but raises no text or value change for
/// typing. Every other message, <c>WM_GETOBJECT</c> for <c>OBJID_CLIENT</c> among them, goes on to
/// the control.
/// </summary>
/// <remarks>
/// <para>
/// Once a UI Automation client has reached RichEdit's own provider, every color TOM sets raises a
/// UI Automation text change and value change, and costs 0.6 to 5 ms instead of about 5 µs
/// (<c>docs/spikes/coloring.md</c>). Refusing the provider before any client asks for it keeps it
/// from being created at all.
/// </para>
/// <para>
/// The subclass procedure is a static <see cref="UnmanagedCallersOnlyAttribute"/> method, so it
/// works under Native AOT and holds no managed object. It removes itself on <c>WM_NCDESTROY</c>, as
/// comctl32 asks, so the control may be destroyed without <see cref="Dispose"/>. Every member must be
/// called on the GUI thread.
/// </para>
/// </remarks>
internal sealed unsafe class UiaProviderBlocker: IDisposable {
    /// <summary>The subclass's ID, which with the procedure names it to comctl32.</summary>
    private const nuint SubclassId = 1;

    private readonly TextCtrl control;
    private readonly nint handle;
    private bool isAttached;

    private UiaProviderBlocker(TextCtrl control, nint handle) {
        this.control = control;
        this.handle = handle;
        isAttached = true;
    }

    /// <summary>Whether the provider is refused: the subclass is in place on the control's window.</summary>
    public bool IsBlocking => isAttached && !control.IsDisposed && IsSubclassed(handle);

    /// <summary>
    /// Refuses the own UI Automation provider of <paramref name="control"/>, a <c>Rich2</c> text
    /// control. Call it before any UI Automation client can reach the control, right after creating
    /// it: a provider already handed out stays in use by the client that has it.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The control has no window, or the subclass couldn't be set.
    /// </exception>
    public static UiaProviderBlocker Attach(TextCtrl control) {
        ArgumentNullException.ThrowIfNull(control);

        var handle = control.NativeHandle;
        if (handle == 0) {
            throw new InvalidOperationException(
                "Refusing the UI Automation provider: the text control has no window handle."
            );
        }

        if (!NativeMethods.SetWindowSubclass(handle, &SubclassProc, SubclassId, 0)) {
            throw new InvalidOperationException("Refusing the UI Automation provider: SetWindowSubclass failed.");
        }

        return new UiaProviderBlocker(control, handle);
    }

    /// <summary>Whether <paramref name="handle"/>'s window has the subclass in place.</summary>
    internal static bool IsSubclassed(nint handle) =>
        NativeMethods.GetWindowSubclass(handle, &SubclassProc, SubclassId, out _);

    /// <summary>
    /// Hands the control's own provider out again, to clients that ask from now on. Nothing happens
    /// once the control is destroyed: the subclass went with it.
    /// </summary>
    public void Dispose() {
        if (!isAttached) {
            return;
        }

        isAttached = false;
        if (!control.IsDisposed) {
            NativeMethods.RemoveWindowSubclass(handle, &SubclassProc, SubclassId);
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
        // WM_GETOBJECT's object ID is a 32-bit value; on 64-bit Windows lParam may carry it with
        // or without the sign extended, so only the low 32 bits are compared.
        if (message == WindowMessage.WmGetObject && unchecked((int)lParam) == ObjectId.UiaRoot) {
            return 0;
        }

        if (message == WindowMessage.WmNcDestroy) {
            NativeMethods.RemoveWindowSubclass(window, &SubclassProc, subclassId);
        }

        return NativeMethods.DefSubclassProc(window, message, wParam, lParam);
    }
}
