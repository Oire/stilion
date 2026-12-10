using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomConstants = Oire.Punctum.Utils.Constants.Tom;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// Colors a RichEdit text control through its Text Object Model (TOM), without touching what the
/// user sees as editing: the text, the selection and the insertion point stay as they are, undo
/// collection is suspended so no color goes into the undo history, and the modified flag is put
/// back. Colors never go through the selection and <c>EM_SETCHARFORMAT</c>, which would move the
/// selection and make screen readers announce it.
/// </summary>
/// <remarks>
/// Every member must be called on the GUI thread, as every WxKit member is. Every range and font
/// object TOM hands out is released as soon as it's used, with <see cref="ComObject.FinalRelease"/>,
/// so thousands of them don't wait for the finalizer.
/// </remarks>
internal sealed class TomColorizer: IDisposable {
    /// <summary>Wraps the document pointer TOM gives into an <see cref="ITextDocument"/>.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    private readonly nint handle;
    private ITextDocument? document;

    private TomColorizer(nint handle, ITextDocument document) {
        this.handle = handle;
        this.document = document;
    }

    /// <summary>
    /// True while <see cref="Apply"/> or <see cref="SetDefaultColor"/> runs. RichEdit would send
    /// <c>EN_CHANGE</c> for every color it sets, even with undo suspended, and the control would
    /// raise <see cref="TextCtrl.TextChanged"/> once per run; coloring turns <c>ENM_CHANGE</c> off
    /// while it runs, so it doesn't. This stays for whoever needs to know coloring is under way.
    /// </summary>
    public bool IsColoring { get; private set; }

    /// <summary>
    /// Whether the document is frozen, so the control doesn't redraw: true while
    /// <see cref="Apply"/> or <see cref="SetDefaultColor"/> runs, and false otherwise, even after
    /// one of them threw.
    /// </summary>
    internal bool IsFrozen {
        get {
            var document = Document;
            // TOM has no getter for the freeze count; freezing once more returns it, plus one.
            var count = document.Freeze();
            document.Unfreeze();
            return count > 1;
        }
    }

    private ITextDocument Document => document ?? throw new ObjectDisposedException(nameof(TomColorizer));

    /// <summary>
    /// Gets the TOM document of <paramref name="control"/>, which must be a <c>MultiLine</c>
    /// <c>Rich2</c> text control. <see cref="Dispose"/> must be called before the control is
    /// destroyed.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A step failed: the control has no window, isn't a RichEdit control, or its document isn't
    /// a TOM document. The message names the step.
    /// </exception>
    public static TomColorizer Attach(TextCtrl control) {
        ArgumentNullException.ThrowIfNull(control);

        var handle = control.NativeHandle;
        if (handle == 0) {
            throw new InvalidOperationException("Attaching TOM: the text control has no window handle.");
        }

        // A plain edit control doesn't know the message and leaves the pointer at 0.
        var result = NativeMethods.SendMessage(handle, RichEdit.EmGetOleInterface, 0, out var richEditOle);
        if (result == 0 || richEditOle == 0) {
            throw new InvalidOperationException(
                "Attaching TOM: EM_GETOLEINTERFACE gave no IRichEditOle; the text control isn't a RichEdit (Rich2) control."
            );
        }

        nint documentPointer = 0;
        try {
            Guid iid = new(TomConstants.IidTextDocument);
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
            return new TomColorizer(handle, document);
        } finally {
            // The wrapper holds its own reference; the two raw ones are released here.
            if (documentPointer != 0) {
                Marshal.Release(documentPointer);
            }

            Marshal.Release(richEditOle);
        }
    }

    /// <summary>
    /// Sets each run's color, leaving the text, the selection, the undo history and the modified
    /// flag as they were. The control doesn't redraw until all runs are colored.
    /// </summary>
    /// <param name="runs">The runs; their starts are positions in the document. Empty runs are skipped.</param>
    /// <param name="mode">How each run's text is reached.</param>
    public void Apply(IEnumerable<ColorRun> runs, RangeMode mode) {
        ArgumentNullException.ThrowIfNull(runs);
        if (!Enum.IsDefined(mode)) {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        var document = Document;
        Quietly(document, () => {
            if (mode == RangeMode.RangePerRun) {
                ColorEachInANewRange(document, runs);
            } else {
                ColorInOneMovedRange(document, runs);
            }
        });
    }

    /// <summary>
    /// Colors the whole text, as <see cref="Apply"/> colors a run: for a theme's default
    /// foreground, so text no run has colored yet isn't left in the control's own color.
    /// </summary>
    /// <param name="color">The color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>).</param>
    public void SetDefaultColor(int color) {
        var document = Document;
        Quietly(document, () => SetColor(document, 0, TomConstants.Forward, color));
    }

    /// <summary>Reads back the color of the character at <paramref name="position"/>.</summary>
    /// <param name="position">A position in the document.</param>
    /// <returns>The color as a <c>COLORREF</c> (<c>0x00BBGGRR</c>), or a <c>tom…</c> value.</returns>
    public int GetColor(int position) {
        ArgumentOutOfRangeException.ThrowIfNegative(position);

        var range = Document.Range(position, position + 1);
        try {
            var font = range.GetFont();
            try {
                return font.GetForeColor();
            } finally {
                Release(font);
            }
        } finally {
            Release(range);
        }
    }

    /// <summary>Releases the TOM document. Call it before the control is destroyed.</summary>
    public void Dispose() {
        if (document is not null) {
            Release(document);
            document = null;
        }
    }

    /// <summary>
    /// Runs <paramref name="color"/> with <see cref="IsColoring"/> set, the document frozen, undo
    /// collection suspended, the modified flag saved and <c>ENM_CHANGE</c> off, and puts all five
    /// back however <paramref name="color"/> ends.
    /// </summary>
    /// <remarks>
    /// With <c>ENM_CHANGE</c> off, RichEdit sends no <c>EN_CHANGE</c>, so the control raises no
    /// <see cref="TextCtrl.TextChanged"/> for the colors. It doesn't stop the UI Automation events
    /// RichEdit raises for each color (<c>docs/spikes/coloring.md</c>).
    /// </remarks>
    private void Quietly(ITextDocument document, Action color) {
        IsColoring = true;
        try {
            document.Freeze();
            try {
                document.Undo(TomConstants.Suspend);
                try {
                    var modified = NativeMethods.SendMessage(handle, RichEdit.EmGetModify, 0, 0) != 0;
                    var eventMask = NativeMethods.SendMessage(handle, RichEdit.EmGetEventMask, 0, 0);
                    NativeMethods.SendMessage(handle, RichEdit.EmSetEventMask, 0, eventMask & ~RichEdit.EnmChange);
                    try {
                        color();
                    } finally {
                        NativeMethods.SendMessage(handle, RichEdit.EmSetEventMask, 0, eventMask);
                        NativeMethods.SendMessage(handle, RichEdit.EmSetModify, modified ? 1 : 0, 0);
                    }
                } finally {
                    document.Undo(TomConstants.Resume);
                }
            } finally {
                document.Unfreeze();
            }
        } finally {
            IsColoring = false;
        }
    }

    private static void ColorEachInANewRange(ITextDocument document, IEnumerable<ColorRun> runs) {
        foreach (var run in runs) {
            if (run.Length > 0) {
                SetColor(document, run.Start, run.Start + run.Length, run.Color);
            }
        }
    }

    private static void ColorInOneMovedRange(ITextDocument document, IEnumerable<ColorRun> runs) {
        ITextRange? range = null;
        ITextFont? font = null;
        try {
            foreach (var run in runs) {
                if (run.Length <= 0) {
                    continue;
                }

                if (range is null) {
                    range = document.Range(run.Start, run.Start + run.Length);
                    // The font is live and follows its range when SetRange moves it.
                    font = range.GetFont();
                } else {
                    range.SetRange(run.Start, run.Start + run.Length);
                }

                font!.SetForeColor(run.Color);
            }
        } finally {
            if (font is not null) {
                Release(font);
            }

            if (range is not null) {
                Release(range);
            }
        }
    }

    private static void SetColor(ITextDocument document, int start, int end, int color) {
        var range = document.Range(start, end);
        try {
            var font = range.GetFont();
            try {
                font.SetForeColor(color);
            } finally {
                Release(font);
            }
        } finally {
            Release(range);
        }
    }

    /// <summary>Releases a TOM object now rather than when the finalizer gets to it.</summary>
    private static void Release(object tomObject) {
        if (tomObject is ComObject comObject) {
            comObject.FinalRelease();
        }
    }
}
