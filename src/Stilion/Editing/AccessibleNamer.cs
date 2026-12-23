using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Stilion.Editing.Oleacc;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Editing;

/// <summary>
/// Names a native window for screen readers through MSAA's Dynamic Annotation
/// (<c>IAccPropServices::SetHwndPropStr</c> with <c>PROPID_ACC_NAME</c>, on the window's
/// <c>OBJID_CLIENT</c>, <c>CHILDID_SELF</c>), which gives its MSAA object a name and leaves the
/// object itself, with its role and its text, the window's own.
/// </summary>
/// <remarks>
/// <para>
/// WxKit's <see cref="WxKit.Window.AccessibleName"/> names a control with an MSAA object of its own the
/// same way, and tells screen readers of it (<c>EVENT_OBJECT_NAMECHANGE</c>), which they read when the
/// control has the focus. This says nothing, so it's for the editor, whose name changes with its
/// document while it has the focus; and for a window no WxKit window wraps yet, the field the
/// explorer's tree edits a label in, while the tree creates it (wxWidgets/wxWidgets#27580).
/// </para>
/// <para>
/// The annotation lives with the window until it is cleared, so the namer subclasses the window and
/// clears it on <c>WM_NCDESTROY</c>, while the window is still there. Every member must be called on
/// the GUI thread, where wxWidgets has initialized COM.
/// </para>
/// </remarks>
internal static unsafe class AccessibleNamer {
    /// <summary>The subclass's ID, which with the procedure names it to comctl32.</summary>
    private const nuint SubclassId = 1;

    /// <summary>Wraps the annotation object's pointer into an <see cref="IAccPropServices"/>.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    /// <summary><c>PROPID_ACC_NAME</c>.</summary>
    private static readonly Guid NameProperty = new(ActiveAccessibility.PropIdAccName);

    /// <summary>
    /// Gives the MSAA object of the native window <paramref name="handle"/> <paramref name="name"/>, in
    /// place of the name it had, until the window is destroyed.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The handle is 0, the annotation object couldn't be created, MSAA refused the name, or the window
    /// couldn't be subclassed.
    /// </exception>
    public static void SetName(nint handle, string name) {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (handle == 0) {
            throw new InvalidOperationException("Naming the window: it has no handle.");
        }

        // First, so a name given always goes with the window; naming it again changes nothing here.
        if (!InteropMethods.SetWindowSubclass(handle, &SubclassProc, SubclassId, 0)) {
            throw new InvalidOperationException("Naming the window: SetWindowSubclass failed.");
        }

        ThrowIfFailed(
            WithServices(services => services.SetHwndPropStr(
                handle,
                ObjectId.Client,
                ActiveAccessibility.ChildIdSelf,
                NameProperty,
                RightToLeftText.Remove(name)
            ))
        );
    }

    /// <summary>
    /// Runs <paramref name="use"/> with MSAA's annotation object (<c>CLSID_AccPropServices</c>), released
    /// at once after, and returns its <c>HRESULT</c>, or that of creating the object when it failed.
    /// </summary>
    private static int WithServices(Func<IAccPropServices, int> use) {
        Guid classId = new(ActiveAccessibility.ClsidAccPropServices);
        Guid interfaceId = new(ActiveAccessibility.IidAccPropServices);
        var result = InteropMethods.CoCreateInstance(
            in classId,
            0,
            ClassContext.InProcessServer,
            in interfaceId,
            out var pointer
        );
        if (result < 0) {
            return result;
        }

        IAccPropServices services;
        try {
            // A wrapper of its own, so the final release touches no one else's.
            services = (IAccPropServices)ComWrappers.GetOrCreateObjectForComInstance(
                pointer,
                CreateObjectFlags.UniqueInstance
            );
        } finally {
            Marshal.Release(pointer);
        }

        try {
            return use(services);
        } finally {
            ((ComObject)(object)services).FinalRelease();
        }
    }

    private static void ThrowIfFailed(int result) {
        if (result < 0) {
            throw new InvalidOperationException(
                $"Naming the window: MSAA's annotation failed (0x{result:X8}).",
                Marshal.GetExceptionForHR(result)
            );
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
        // The window is still there on WM_NCDESTROY, the last message it gets: the name is cleared
        // and the subclass removed then, as comctl32 asks. A failure leaves nothing to do.
        if (message == WindowMessage.WmNcDestroy) {
            WithServices(services => services.ClearHwndProps(
                window,
                ObjectId.Client,
                ActiveAccessibility.ChildIdSelf,
                in NameProperty,
                1
            ));
            InteropMethods.RemoveWindowSubclass(window, &SubclassProc, subclassId);
        }

        return InteropMethods.DefSubclassProc(window, message, wParam, lParam);
    }
}
