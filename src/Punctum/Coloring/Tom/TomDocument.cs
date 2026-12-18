using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Interop;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// A RichEdit text control's Text Object Model document, for what WxKit doesn't offer: the default
/// tab stop (<see cref="TabStopSetter"/>), and replacing a range of text as one undoable edit
/// without moving the selection (<see cref="Replace"/>). Held only while it's used, and released
/// with <see cref="Dispose"/>.
/// </summary>
/// <remarks>
/// Every member must be called on the GUI thread, as every WxKit member is. Every range TOM hands out
/// is released as soon as it's used, with <see cref="ComObject.FinalRelease"/>, rather than left to
/// the finalizer.
/// </remarks>
internal sealed class TomDocument: IDisposable {
    /// <summary>Wraps the document pointer TOM gives into an <see cref="ITextDocument"/>.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    private readonly nint handle;
    private ITextDocument? document;

    private TomDocument(nint handle, ITextDocument document) {
        this.handle = handle;
        this.document = document;
    }

    /// <summary>The document, until <see cref="Dispose"/>.</summary>
    /// <exception cref="ObjectDisposedException">It was disposed.</exception>
    internal ITextDocument Document => document ?? throw new ObjectDisposedException(nameof(TomDocument));

    /// <summary>
    /// Gets the TOM document of <paramref name="control"/>, which must be a <c>MultiLine</c>
    /// <c>Rich2</c> text control. <see cref="Dispose"/> must be called before the control is
    /// destroyed.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A step failed: the control has no window, isn't a RichEdit control, or its document isn't a
    /// TOM document. The message names the step.
    /// </exception>
    public static TomDocument Attach(TextCtrl control) {
        ArgumentNullException.ThrowIfNull(control);

        var handle = control.NativeHandle;
        if (handle == 0) {
            throw new InvalidOperationException("Attaching TOM: the text control has no window handle.");
        }

        // A plain edit control doesn't know the message and leaves the pointer at 0.
        var result = NativeMethods.SendMessage(handle, RichEdit.EmGetOleInterface, 0, out nint richEditOle);
        if (result == 0 || richEditOle == 0) {
            throw new InvalidOperationException(
                "Attaching TOM: EM_GETOLEINTERFACE gave no IRichEditOle; "
                    + "the text control isn't a RichEdit (Rich2) control."
            );
        }

        nint documentPointer = 0;
        try {
            Guid iid = new(TextObjectModel.IidTextDocument);
            var hresult = Marshal.QueryInterface(richEditOle, in iid, out documentPointer);
            if (hresult < 0 || documentPointer == 0) {
                throw new InvalidOperationException(
                    $"Attaching TOM: IRichEditOle gave no ITextDocument (QueryInterface returned 0x{hresult:X8})."
                );
            }

            // A wrapper of its own, so the final release in Dispose touches no one else's.
            var document = (ITextDocument)ComWrappers.GetOrCreateObjectForComInstance(
                documentPointer,
                CreateObjectFlags.UniqueInstance
            );
            return new TomDocument(handle, document);
        } finally {
            // The wrapper holds its own reference; the two raw ones are released here.
            if (documentPointer != 0) {
                Marshal.Release(documentPointer);
            }

            Marshal.Release(richEditOle);
        }
    }

    /// <summary>
    /// Replaces the text from <paramref name="start"/> to <paramref name="end"/> with
    /// <paramref name="text"/>, as one undoable edit, through a TOM range: the selection isn't moved
    /// to it, as wxWidgets' <c>Replace</c> and <c>Remove</c> move it, so a screen reader has no
    /// selection change to read; a selection after the range moves along with the text. The control
    /// raises <see cref="TextCtrl.TextChanged"/> for it, as for any edit.
    /// </summary>
    /// <param name="start">Where the replaced text starts.</param>
    /// <param name="end">Where it ends; the same as <paramref name="start"/> for an insertion.</param>
    /// <param name="text">What goes in its place, its line breaks <c>\n</c>, which RichEdit keeps as <c>\r</c>.</param>
    public void Replace(int start, int end, string text) {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        ArgumentNullException.ThrowIfNull(text);

        var range = Document.Range(start, end);
        try {
            range.SetText(text);
        } finally {
            Release(range);
        }
    }

    /// <summary>
    /// Runs <paramref name="change"/> with the document frozen, undo collection suspended, the
    /// modified flag saved and <c>ENM_CHANGE</c> off, and puts all four back however
    /// <paramref name="change"/> ends: for a change to the document that isn't an edit, which the
    /// undo history, the modified flag and <see cref="TextCtrl.TextChanged"/> must not see.
    /// </summary>
    public void Quietly(Action change) {
        ArgumentNullException.ThrowIfNull(change);

        var document = Document;
        document.Freeze();
        try {
            document.Undo(TextObjectModel.Suspend);
            try {
                var modified = NativeMethods.SendMessage(handle, RichEdit.EmGetModify, 0, 0) != 0;
                var eventMask = NativeMethods.SendMessage(handle, RichEdit.EmGetEventMask, 0, 0);
                NativeMethods.SendMessage(handle, RichEdit.EmSetEventMask, 0, eventMask & ~RichEdit.EnmChange);
                try {
                    change();
                } finally {
                    NativeMethods.SendMessage(handle, RichEdit.EmSetEventMask, 0, eventMask);
                    NativeMethods.SendMessage(handle, RichEdit.EmSetModify, modified ? 1 : 0, 0);
                }
            } finally {
                document.Undo(TextObjectModel.Resume);
            }
        } finally {
            document.Unfreeze();
        }
    }

    /// <summary>Releases the TOM document. Call it before the control is destroyed.</summary>
    public void Dispose() {
        if (document is not null) {
            Release(document);
            document = null;
        }
    }

    /// <summary>Releases a TOM object now rather than when the finalizer gets to it.</summary>
    private static void Release(object tomObject) {
        if (tomObject is ComObject comObject) {
            comObject.FinalRelease();
        }
    }
}
