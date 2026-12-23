using System.Globalization;
using System.Runtime.InteropServices;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Accessibility;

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

    /// <summary><c>ROLE_SYSTEM_MENUPOPUP</c> (<c>oleacc.h</c>): a menu that pops up, such as a context menu.</summary>
    public const int RoleMenuPopup = 0x0B;

    /// <summary><c>ROLE_SYSTEM_MENUITEM</c> (<c>oleacc.h</c>).</summary>
    public const int RoleMenuItem = 0x0C;

    /// <summary><c>ROLE_SYSTEM_SEPARATOR</c> (<c>oleacc.h</c>): a menu's separator.</summary>
    public const int RoleSeparator = 0x15;

    /// <summary><c>ROLE_SYSTEM_STATUSBAR</c> (<c>oleacc.h</c>).</summary>
    public const int RoleStatusBar = 0x17;

    /// <summary><c>ROLE_SYSTEM_LIST</c> (<c>oleacc.h</c>): a list box.</summary>
    public const int RoleList = 0x21;

    /// <summary><c>ROLE_SYSTEM_LISTITEM</c> (<c>oleacc.h</c>): an item of a list.</summary>
    public const int RoleListItem = 0x22;

    /// <summary><c>ROLE_SYSTEM_OUTLINEITEM</c> (<c>oleacc.h</c>): an item of a tree view.</summary>
    public const int RoleOutlineItem = 0x24;

    /// <summary><c>ROLE_SYSTEM_PUSHBUTTON</c> (<c>oleacc.h</c>): a push button.</summary>
    public const int RolePushButton = 0x2B;

    /// <summary><c>ROLE_SYSTEM_PROGRESSBAR</c> (<c>oleacc.h</c>).</summary>
    public const int RoleProgressBar = 0x30;

    /// <summary><c>ROLE_SYSTEM_CHECKBUTTON</c> (<c>oleacc.h</c>): a check box.</summary>
    public const int RoleCheckButton = 0x2C;

    /// <summary><c>ROLE_SYSTEM_RADIOBUTTON</c> (<c>oleacc.h</c>): a radio button.</summary>
    public const int RoleRadioButton = 0x2D;

    /// <summary><c>ROLE_SYSTEM_COMBOBOX</c> (<c>oleacc.h</c>): a combo box.</summary>
    public const int RoleComboBox = 0x2E;

    /// <summary><c>STATE_SYSTEM_EXPANDED</c> (<c>oleacc.h</c>): a tree item whose children show.</summary>
    public const int StateExpanded = 0x200;

    /// <summary><c>STATE_SYSTEM_COLLAPSED</c> (<c>oleacc.h</c>): a tree item whose children are hidden.</summary>
    public const int StateCollapsed = 0x400;

    /// <summary><c>ROLE_SYSTEM_TEXT</c> (<c>oleacc.h</c>): editable text.</summary>
    public const int RoleText = 0x2A;

    /// <summary><c>STATE_SYSTEM_READONLY</c> (<c>oleacc.h</c>): an object whose value can't be changed.</summary>
    public const int StateReadOnly = 0x40;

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

    /// <summary>Reads the state bits (<c>STATE_SYSTEM_*</c>) of the object <paramref name="objectId"/> of <paramref name="window"/>.</summary>
    /// <exception cref="InvalidOperationException">MSAA had no such object.</exception>
    public static int ReadState(nint window, int objectId) =>
        WithObject(window, objectId, accessible => Convert.ToInt32(accessible.accState[ChildIdSelf], CultureInfo.InvariantCulture));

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
    /// Reads the items of the menu the menu window <paramref name="window"/> shows (its
    /// <c>OBJID_CLIENT</c>, whose children are its items, by child ID from 1), with the role of the
    /// menu itself. Unlike the other methods, it may be called off the GUI thread, while the GUI
    /// thread waits in the menu's modal loop, as a screen reader reads it from its own process.
    /// </summary>
    /// <exception cref="InvalidOperationException">MSAA had no such object.</exception>
    public static (int Role, IReadOnlyList<MsaaMenuItem> Items) ReadMenuItems(nint window) =>
        WithObject(window, ObjectId.Client, accessible => {
            var count = (int)accessible.accChildCount;
            List<MsaaMenuItem> items = [];
            for (var child = 1; child <= count; child++) {
                items.Add(new MsaaMenuItem(
                    (int)accessible.accRole[child],
                    accessible.accName[child],
                    accessible.accKeyboardShortcut[child],
                    (int)accessible.accState[child]
                ));
            }

            return ((int)accessible.accRole[ChildIdSelf], (IReadOnlyList<MsaaMenuItem>)items);
        });

    /// <summary>
    /// Reads the selected child of the object <paramref name="objectId"/> of <paramref name="window"/>,
    /// such as a tree view's selected item, by the child ID its <c>accSelection</c> gives, as a screen
    /// reader reads the item a tree's selection is on; null when nothing is selected.
    /// </summary>
    /// <exception cref="InvalidOperationException">MSAA had no such object.</exception>
    public static MsaaTreeItem? ReadSelectedChild(nint window, int objectId) =>
        WithObject(window, objectId, accessible => {
            object? selection = accessible.accSelection;
            if (selection is not int child) {
                return null;
            }

            return new MsaaTreeItem(
                (int)accessible.accRole[child],
                accessible.accName[child],
                accessible.accValue[child],
                (int)accessible.accState[child]
            );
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
