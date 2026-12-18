using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Editing.Oleacc;
using Oire.Punctum.Utils.Constants;
using WxKit;
using SubclassMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Editing;

/// <summary>
/// Names a control for screen readers through MSAA's Dynamic Annotation
/// (<c>IAccPropServices::SetHwndPropStr</c> with <c>PROPID_ACC_NAME</c>, on the control's
/// <c>OBJID_CLIENT</c>, <c>CHILDID_SELF</c>), which gives its MSAA object a name and leaves the
/// object itself, with its role and its text, the control's own.
/// </summary>
/// <remarks>
/// <para>
/// For the RichEdit editor, which has no label before it: wxWidgets' <c>SetAccessibleName</c>
/// replaces RichEdit's MSAA object with one of its own, whose role reads as a client area rather
/// than editable text (wxWidgets/wxWidgets#27501). This stays until a WxKit release names a native
/// control this way itself.
/// </para>
/// <para>
/// The annotation lives with the window until it is cleared, so the namer subclasses the window and
/// clears it on <c>WM_NCDESTROY</c>, while the window is still there: the control may be destroyed
/// without <see cref="Dispose"/>. Every member must be called on the GUI thread, where wxWidgets has
/// initialized COM.
/// </para>
/// </remarks>
internal sealed unsafe class AccessibleNamer: IDisposable {
    /// <summary>The subclass's ID, which with the procedure names it to comctl32.</summary>
    private const nuint SubclassId = 1;

    /// <summary>Wraps the annotation object's pointer into an <see cref="IAccPropServices"/>.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    /// <summary><c>PROPID_ACC_NAME</c>.</summary>
    private static readonly Guid NameProperty = new(ActiveAccessibility.PropIdAccName);

    private readonly Window? control;
    private readonly nint handle;
    private IAccPropServices? services;
    private GCHandle self;

    private AccessibleNamer(Window? control, nint handle, IAccPropServices services) {
        this.control = control;
        this.handle = handle;
        this.services = services;
    }

    /// <summary>The name given, or null before <see cref="SetName"/> and once the namer is detached.</summary>
    public string? Name { get; private set; }

    /// <summary>
    /// Whether the namer can still name the control: neither <see cref="Dispose"/> nor the control's
    /// destruction has come.
    /// </summary>
    public bool IsAttached => services is not null && control?.IsDisposed != true;

    /// <summary>Gets ready to name <paramref name="control"/>; it keeps the name it has until <see cref="SetName"/>.</summary>
    /// <exception cref="InvalidOperationException">
    /// The control has no window, the annotation object couldn't be created, or the window couldn't
    /// be subclassed.
    /// </exception>
    public static AccessibleNamer Attach(Window control) {
        ArgumentNullException.ThrowIfNull(control);

        return Attach(control, control.NativeHandle);
    }

    /// <summary>
    /// Gets ready to name the native window <paramref name="handle"/>, which no WxKit window wraps
    /// yet, such as the field a tree's label is edited in while the tree creates it; it keeps the name
    /// it has until <see cref="SetName"/>, and loses it with the window.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The handle is 0, the annotation object couldn't be created, or the window couldn't be subclassed.
    /// </exception>
    public static AccessibleNamer Attach(nint handle) => Attach(null, handle);

    private static AccessibleNamer Attach(Window? control, nint handle) {
        if (handle == 0) {
            throw new InvalidOperationException("Naming the control: it has no window handle.");
        }

        AccessibleNamer namer = new(control, handle, CreateServices());
        namer.self = GCHandle.Alloc(namer);
        if (!SubclassMethods.SetWindowSubclass(handle, &SubclassProc, SubclassId, (nuint)GCHandle.ToIntPtr(namer.self))) {
            namer.Detach(isSubclassed: false);
            throw new InvalidOperationException("Naming the control: SetWindowSubclass failed.");
        }

        return namer;
    }

    /// <summary>Gives the control's MSAA object <paramref name="name"/>, in place of the name it had.</summary>
    /// <exception cref="ObjectDisposedException">The namer was disposed, or the control destroyed.</exception>
    /// <exception cref="InvalidOperationException">MSAA refused the name.</exception>
    public void SetName(string name) {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ObjectDisposedException.ThrowIf(!IsAttached, this);

        var result = services!.SetHwndPropStr(
            handle,
            ObjectId.Client,
            ActiveAccessibility.ChildIdSelf,
            NameProperty,
            name
        );
        if (result < 0) {
            throw new InvalidOperationException(
                $"Naming the control: SetHwndPropStr failed (0x{result:X8}).",
                Marshal.GetExceptionForHR(result)
            );
        }

        Name = name;
    }

    /// <summary>
    /// Takes the name away, so the control's MSAA object reports its own again, and stops. Nothing
    /// happens once the control is destroyed: the name went with it.
    /// </summary>
    public void Dispose() {
        if (services is not null) {
            // A window of its own handle is still there: its WM_NCDESTROY would have detached the namer.
            Detach(isSubclassed: control?.IsDisposed != true);
        }
    }

    /// <summary>
    /// Clears the name while the window is there, takes the subclass away when
    /// <paramref name="isSubclassed"/>, and releases what the namer holds.
    /// </summary>
    private void Detach(bool isSubclassed) {
        var held = services;
        services = null;
        Name = null;
        if (held is null) {
            return;
        }

        if (isSubclassed) {
            held.ClearHwndProps(handle, ObjectId.Client, ActiveAccessibility.ChildIdSelf, in NameProperty, 1);
            SubclassMethods.RemoveWindowSubclass(handle, &SubclassProc, SubclassId);
        }

        ((ComObject)(object)held).FinalRelease();
        if (self.IsAllocated) {
            self.Free();
        }
    }

    /// <summary>Creates MSAA's annotation object (<c>CLSID_AccPropServices</c>), with a wrapper of its own.</summary>
    private static IAccPropServices CreateServices() {
        Guid classId = new(ActiveAccessibility.ClsidAccPropServices);
        Guid interfaceId = new(ActiveAccessibility.IidAccPropServices);
        var result = NativeMethods.CoCreateInstance(
            in classId,
            0,
            NativeMethods.ClassContextInProcessServer,
            in interfaceId,
            out var pointer
        );
        if (result < 0 || pointer == 0) {
            throw new InvalidOperationException(
                $"Naming the control: creating MSAA's annotation object failed (0x{result:X8}).",
                Marshal.GetExceptionForHR(result)
            );
        }

        try {
            // A wrapper of its own, so the final release touches no one else's.
            return (IAccPropServices)ComWrappers.GetOrCreateObjectForComInstance(
                pointer,
                CreateObjectFlags.UniqueInstance
            );
        } finally {
            Marshal.Release(pointer);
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
        // and the subclass removed then, as comctl32 asks.
        if (message == WindowMessage.WmNcDestroy) {
            if (GCHandle.FromIntPtr((nint)referenceData).Target is AccessibleNamer namer) {
                namer.Detach(isSubclassed: true);
            } else {
                SubclassMethods.RemoveWindowSubclass(window, &SubclassProc, subclassId);
            }
        }

        return SubclassMethods.DefSubclassProc(window, message, wParam, lParam);
    }
}
