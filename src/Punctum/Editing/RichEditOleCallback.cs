using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Editing.RichEditOle;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Editing;

/// <summary>
/// The editor's own <see cref="IRichEditOleCallback"/>, given to RichEdit in place of wxWidgets'
/// (<see cref="Attach"/>): text pasted or dragged in and dropped comes in as plain text, in the
/// format of the text around it, and RichEdit shows no context menu of its own.
/// </summary>
/// <remarks>
/// <para>
/// Left to itself, RichEdit takes the richest format a drop offers, rich text with its colors,
/// background, font and bold, which coloring doesn't set back, and a file or a picture dropped
/// becomes an OLE object. wxWidgets' callback accepts every format (its <c>QueryAcceptData</c>
/// isn't implemented), and has no way to accept only plain text: it exists to build wxWidgets' own
/// context menu, in <c>GetContextMenu</c>, which <c>EditorContextMenu</c> replaces. Replacing
/// RichEdit's drop handling with a drop target of wxWidgets' would lose dragging a selection to
/// move it within the editor, and the drop caret; this keeps both.
/// </para>
/// <para>
/// <see cref="QueryAcceptData"/> answers for pastes too, so <c>EM_CANPASTE</c> and any paste that
/// reaches RichEdit take plain text alone; the page pastes the clipboard's text itself all the same.
/// Every other method answers as wxWidgets' did, <c>E_NOTIMPL</c>, which lets RichEdit do as it
/// would with no callback: it inserts no OLE object, since it gets no storage for one. Text dropped
/// keeps its soft line breaks (VT), which the page's paste turns into line breaks; every line the
/// user sees counts them as ordinary characters all the same.
/// </para>
/// <para>
/// RichEdit keeps a reference to the callback until the control is destroyed or given another, and
/// calls it on the GUI thread.
/// </para>
/// </remarks>
[GeneratedComClass]
internal sealed partial class RichEditOleCallback: IRichEditOleCallback {
    /// <summary>Makes the callback's COM interface, and wraps the data objects it's given.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    private RichEditOleCallback() { }

    /// <summary>
    /// How many times RichEdit asked to take data, pasted, dropped or only dragged over the editor,
    /// for tests: wxWidgets' callback, or none, would leave it at 0.
    /// </summary>
    internal int DataQueries { get; private set; }

    /// <summary>
    /// Gives <paramref name="editor"/>, a RichEdit control, a callback of this kind, in place of the
    /// one wxWidgets gave it, which RichEdit releases. Call it on the GUI thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The control has no window, or RichEdit refused the callback (<c>EM_SETOLECALLBACK</c>).
    /// </exception>
    public static RichEditOleCallback Attach(TextCtrl editor) {
        ArgumentNullException.ThrowIfNull(editor);

        var handle = editor.NativeHandle;
        if (handle == 0) {
            throw new InvalidOperationException("Setting the editor's OLE callback: it has no window handle.");
        }

        RichEditOleCallback callback = new();
        var unknown = ComWrappers.GetOrCreateComInterfaceForObject(callback, CreateComInterfaceFlags.None);
        try {
            Guid interfaceId = new(RichEdit.IidRichEditOleCallback);
            var result = Marshal.QueryInterface(unknown, in interfaceId, out var pointer);
            if (result < 0 || pointer == 0) {
                throw new InvalidOperationException(
                    $"Setting the editor's OLE callback: it has no IRichEditOleCallback (0x{result:X8})."
                );
            }

            try {
                // RichEdit takes a reference of its own, which keeps the callback alive.
                if (TomNativeMethods.SendMessage(handle, RichEdit.EmSetOleCallback, 0, pointer) == 0) {
                    throw new InvalidOperationException("Setting the editor's OLE callback: EM_SETOLECALLBACK failed.");
                }
            } finally {
                Marshal.Release(pointer);
            }
        } finally {
            Marshal.Release(unknown);
        }

        return callback;
    }

    public int GetNewStorage(nint storage) => HResult.NotImplemented;

    public int GetInPlaceContext(nint frame, nint document, nint frameInfo) => HResult.NotImplemented;

    public int ShowContainerUI(int show) => HResult.NotImplemented;

    public int QueryInsertObject(nint classId, nint storage, int position) => HResult.NotImplemented;

    public int DeleteObject(nint oleObject) => HResult.NotImplemented;

    /// <summary>
    /// Takes the data as Unicode text when it has it, as ANSI text when it has only that, and refuses
    /// it otherwise: rich text alone, a file, a picture or an object.
    /// </summary>
    public int QueryAcceptData(nint dataObject, ref ushort format, int operation, int isReally, nint metafilePicture) {
        DataQueries++;
        if (dataObject == 0) {
            return HResult.Fail;
        }

        var data = (IDataObject)ComWrappers.GetOrCreateObjectForComInstance(dataObject, CreateObjectFlags.UniqueInstance);
        try {
            foreach (var plain in (ReadOnlySpan<ushort>)[ClipboardFormat.UnicodeText, ClipboardFormat.Text]) {
                FormatEtc text = new(plain, 0, DataTransfer.DvAspectContent, -1, DataTransfer.TymedHGlobal);
                if (data.QueryGetData(in text) == HResult.Ok) {
                    format = plain;
                    return HResult.Ok;
                }
            }

            return HResult.Fail;
        } finally {
            // A wrapper of its own, so the release touches no one else's.
            ((ComObject)(object)data).FinalRelease();
        }
    }

    public int ContextSensitiveHelp(int enterMode) => HResult.NotImplemented;

    public int GetClipboardData(nint range, int operation, nint dataObject) => HResult.NotImplemented;

    public int GetDragDropEffect(int isDrag, int keyState, nint effect) => HResult.NotImplemented;

    /// <summary>
    /// No menu: <c>EditorContextMenu</c> shows the editor's own, from wxWidgets' context menu event,
    /// which comes before RichEdit gets the click or the key.
    /// </summary>
    public unsafe int GetContextMenu(ushort selectionType, nint oleObject, nint range, nint menu) {
        if (menu != 0) {
            *(nint*)menu = 0;
        }

        return HResult.NotImplemented;
    }
}
