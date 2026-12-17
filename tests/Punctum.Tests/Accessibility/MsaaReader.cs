using System.Runtime.InteropServices;

namespace Oire.Punctum.Tests.Accessibility;

/// <summary>
/// Reads an object of a window through MSAA's <c>IAccessible</c>, as JAWS and NVDA read RichEdit:
/// the role, the name and the value, which WxKit's <c>AccessibilityInfo</c> leaves out.
/// </summary>
/// <remarks>
/// Call it on the GUI thread, where the object is the control's own and needs no marshaling. It
/// uses the runtime's built-in COM interop, which the tests have, through <c>dynamic</c>:
/// <c>IAccessible</c> is a dispatch interface whose properties take a child ID.
/// </remarks>
internal static class MsaaReader {
    /// <summary><c>ROLE_SYSTEM_CARET</c> (<c>oleacc.h</c>).</summary>
    public const int RoleCaret = 0x07;

    /// <summary><c>ROLE_SYSTEM_STATUSBAR</c> (<c>oleacc.h</c>).</summary>
    public const int RoleStatusBar = 0x17;

    /// <summary><c>ROLE_SYSTEM_TEXT</c> (<c>oleacc.h</c>): editable text.</summary>
    public const int RoleText = 0x2A;

    /// <summary><c>CHILDID_SELF</c> (<c>oleacc.h</c>): the object itself, not one of its children.</summary>
    private const int ChildIdSelf = 0;

    /// <summary><c>IID_IAccessible</c> (<c>oleacc.h</c>).</summary>
    private static readonly Guid IidAccessible = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    /// <summary>Reads the object <paramref name="objectId"/> of <paramref name="window"/>.</summary>
    /// <exception cref="InvalidOperationException">MSAA had no such object.</exception>
    public static MsaaObject Read(nint window, int objectId) =>
        WithObject(window, objectId, accessible => new MsaaObject(
            (int)accessible.accRole[ChildIdSelf],
            accessible.accName[ChildIdSelf],
            accessible.accValue[ChildIdSelf]
        ));

    /// <summary>
    /// Reads the children of the object <paramref name="objectId"/> of <paramref name="window"/>
    /// that are simple elements, as a native status bar's parts are, by child ID from 1.
    /// </summary>
    /// <exception cref="InvalidOperationException">MSAA had no such object.</exception>
    public static IReadOnlyList<MsaaObject> ReadChildren(nint window, int objectId) =>
        WithObject(window, objectId, accessible => {
            var count = (int)accessible.accChildCount;
            List<MsaaObject> children = [];
            for (var child = 1; child <= count; child++) {
                children.Add(new MsaaObject(
                    (int)accessible.accRole[child],
                    accessible.accName[child],
                    accessible.accValue[child]
                ));
            }

            return (IReadOnlyList<MsaaObject>)children;
        });

    /// <summary>
    /// Gets the object <paramref name="objectId"/> of <paramref name="window"/>, and reads it with
    /// <paramref name="read"/>.
    /// </summary>
    private static T WithObject<T>(nint window, int objectId, Func<dynamic, T> read) {
        var result = NativeMethods.AccessibleObjectFromWindow(window, objectId, in IidAccessible, out var pointer);
        if (result < 0 || pointer == 0) {
            throw new InvalidOperationException(
                $"AccessibleObjectFromWindow returned 0x{result:X8} for object {objectId}."
            );
        }

        try {
            return read(Marshal.GetObjectForIUnknown(pointer));
        } finally {
            Marshal.Release(pointer);
        }
    }
}
