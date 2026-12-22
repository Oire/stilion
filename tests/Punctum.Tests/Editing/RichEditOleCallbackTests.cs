using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Editing;
using Oire.Punctum.Tests.Ui;
using Oire.Punctum.Ui;
using TextMateSharp.Grammars;
using WxKit;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDataObject = System.Windows.DataObject;

namespace Oire.Punctum.Tests.Editing;

/// <summary>
/// The editor's own OLE callback: text dragged in and dropped comes in as plain text, in the format
/// of the text around it, data with no text is refused, and RichEdit shows no context menu of its own.
/// </summary>
/// <remarks>
/// A real drag needs the mouse, held down and moved, which a test run can't count on, so the tests
/// drop as the drag's end does, through the editor's OLE drop target, which RichEdit registered,
/// with a WPF data object, which offers its formats through COM as an application's does.
/// <c>IRichEditOle::ImportDataObject</c>, the other way in a test could drive, asks the callback
/// nothing, so it can't show what a drop does.
/// </remarks>
public sealed class RichEditOleCallbackTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    /// <summary>Wraps the editor's drop target.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// The window property OLE keeps a window's registered drop target in, which Windows doesn't
    /// document: the tests read the editor's there, as nothing else gives it.
    /// </summary>
    private const string DropTargetProperty = "OleDropTargetInterface";

    /// <summary><c>MK_LBUTTON</c> (<c>WinUser.h</c>): the left button is down, as it is through a drag.</summary>
    private const int LeftButton = 0x1;

    /// <summary><c>DROPEFFECT_COPY</c> | <c>DROPEFFECT_MOVE</c> (<c>oleidl.h</c>): what a drag source allows.</summary>
    private const int CopyOrMove = 0x3;

    /// <summary><c>DROPEFFECT_NONE</c> (<c>oleidl.h</c>): the drop target refuses the data.</summary>
    private const int NoEffect = 0;

    /// <summary>A keyword, a comment and a string, on lines that all fit in view.</summary>
    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n    string text = \"hello\";\n}";

    /// <summary>
    /// Shows an editor page filling a frame, coloring <see cref="Sample"/> as C# in Light+, runs
    /// <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithPage(Action<EditorPage> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(RichEditOleCallbackTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            frame.ShowWithoutActivating();
            page.ShowText(Sample, ".cs");
            body(page);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>A WPF data object holding each of <paramref name="formats"/>' data in its format, and no other.</summary>
    private static WpfDataObject DataOf(params (string Format, object Data)[] formats) {
        WpfDataObject data = new();
        foreach (var (format, value) in formats) {
            data.SetData(format, value, autoConvert: false);
        }

        return data;
    }

    /// <summary>
    /// Drags <paramref name="data"/> over <paramref name="editor"/> at the character
    /// <paramref name="position"/> and drops it there, as OLE's drag and drop would; the effect the
    /// drop took, or <see cref="NoEffect"/> when the editor refused it.
    /// </summary>
    private static int Drop(TextCtrl editor, WpfDataObject data, int position) {
        var property = NativeMethods.GetProp(editor.NativeHandle, DropTargetProperty);
        property.Should().NotBe(0, "RichEdit registers a drop target for the editor");
        Guid interfaceId = new(IDropTarget.Iid);
        Marshal.QueryInterface(property, in interfaceId, out var pointer).Should().Be(0);
        var target = (IDropTarget)ComWrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
        Marshal.Release(pointer);
        var dataObject = Marshal.GetComInterfaceForObject<WpfDataObject, ComDataObject>(data);
        try {
            // A little inside the character, in screen coordinates.
            var at = editor.ClientToScreen(editor.PositionToCoords(position)!.Value);
            var point = ((long)(at.Y + 3) << 32) | (uint)(at.X + 1);
            var effect = CopyOrMove;
            target.DragEnter(dataObject, LeftButton, point, ref effect).Should().Be(0);
            if (effect == NoEffect) {
                target.DragLeave();
                return NoEffect;
            }

            effect = CopyOrMove;
            target.DragOver(LeftButton, point, ref effect).Should().Be(0);
            effect = CopyOrMove;
            target.Drop(dataObject, 0, point, ref effect).Should().Be(0);
            return effect;
        } finally {
            Marshal.Release(dataObject);
            ((ComObject)(object)target).FinalRelease();
        }
    }

    /// <summary>Collects every <see cref="EditorPage.Edited"/> the page raises from now on.</summary>
    private static List<EditedEventArgs> CollectEdits(EditorPage page) {
        List<EditedEventArgs> edits = [];
        page.Edited += (_, e) => edits.Add(e);
        return edits;
    }

    // RichEdit takes the richest format a drop offers, rich text before plain text, with its colors,
    // background, font and bold; the callback asks for the plain text, which takes the format of the
    // text before it, here the comment's.
    [Fact]
    public Task ADropOfRichTextComesInAsPlainText() => WithPage(page => {
        var editor = page.Editor;
        var edits = CollectEdits(page);
        var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
        var data = DataOf(
            (WpfDataFormats.Rtf, TestClipboard.PastedRichText),
            (WpfDataFormats.UnicodeText, TestClipboard.PastedText)
        );

        Drop(editor, data, position).Should().NotBe(NoEffect);

        page.OleCallback.DataQueries.Should().BePositive("RichEdit asks the editor's callback, not wxWidgets'");
        var dropped = editor.Value.IndexOf(TestClipboard.PastedText, StringComparison.Ordinal);
        dropped.Should().BeInRange(position - 1, position + 1, "the text goes where it's dropped");
        editor.Value.Should().Be(Sample.Insert(dropped, TestClipboard.PastedText));
        var before = editor.GetStyle(dropped - 1);
        before.Should().NotBeNull();
        for (var i = dropped; i < dropped + TestClipboard.PastedText.Length; i++) {
            editor.GetStyle(i).Should().Be(before, "the dropped text takes the format of the text before it");
        }

        edits.Should().ContainSingle().Which.Change!.InsertedText.Should().Contain(TestClipboard.PastedText);
        editor.CanUndo.Should().BeTrue("the drop is undoable");
    });

    // The control for the test above: with wxWidgets' own callback, the same drop comes in rich,
    // bold, so a drop that kept its formats would fail it.
    [Fact]
    public Task WithWxWidgetsCallbackADropOfRichTextComesInRich() => Gui.Run(() => {
        Frame frame = new(null, nameof(RichEditOleCallbackTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
            BoxSizer sizer = new(Orientation.Vertical);
            sizer.Add(editor, new SizerFlags(1).Expand());
            frame.Sizer = sizer;
            frame.ShowWithoutActivating();
            editor.ChangeValue(Sample);
            var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
            var data = DataOf(
                (WpfDataFormats.Rtf, TestClipboard.PastedRichText),
                (WpfDataFormats.UnicodeText, TestClipboard.PastedText)
            );

            Drop(editor, data, position).Should().NotBe(NoEffect);

            var dropped = editor.Value.IndexOf(TestClipboard.PastedText.TrimEnd(), StringComparison.Ordinal);
            dropped.Should().BeGreaterThan(0);
            editor.GetStyle(dropped)!.FontWeight.Should().Be(FontWeight.Bold);
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task ADropOfAnsiTextAloneComesInAsPlainText() => WithPage(page => {
        var editor = page.Editor;
        var position = Sample.IndexOf("a comment", StringComparison.Ordinal);

        Drop(editor, DataOf((WpfDataFormats.Text, TestClipboard.PastedText)), position).Should().NotBe(NoEffect);

        var dropped = editor.Value.IndexOf(TestClipboard.PastedText, StringComparison.Ordinal);
        editor.Value.Should().Be(Sample.Insert(dropped, TestClipboard.PastedText));
        editor.GetStyle(dropped).Should().Be(editor.GetStyle(dropped - 1));
    });

    // Rich text alone would come in with its formats; a file or a picture would become an OLE object.
    [Fact]
    public Task RefusesADropWithNoText() => WithPage(page => {
        var position = Sample.IndexOf("a comment", StringComparison.Ordinal);

        Drop(page.Editor, DataOf((WpfDataFormats.Rtf, TestClipboard.PastedRichText)), position).Should().Be(NoEffect);

        page.Editor.Value.Should().Be(Sample);
        page.OleCallback.DataQueries.Should().BePositive();
    });

    // RichEdit takes its drop target away while it's read-only, so nothing can be dropped there,
    // and puts it back once it's editable.
    [Fact]
    public Task TakesNoDropWhileReadOnly() => WithPage(page => {
        var handle = page.Editor.NativeHandle;

        page.Document.IsReadOnly = true;

        NativeMethods.GetProp(handle, DropTargetProperty).Should().Be(0);
        page.Document.IsReadOnly = false;
        var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
        Drop(page.Editor, DataOf((WpfDataFormats.UnicodeText, TestClipboard.PastedText)), position).Should().NotBe(NoEffect);
        page.Editor.Value.Should().Contain(TestClipboard.PastedText);
    });

    // With no context menu of the window's (a page in a bare frame), the context menu key reaches
    // RichEdit, which asks the callback for its menu and gets none: wxWidgets' callback built one.
    [Fact]
    public async Task RichEditShowsNoContextMenuOfItsOwn() {
        var read = PopupMenuCloser.ReadAndPressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(1));
        await WithPage(page => KeyPresser.OpenContextMenuFromTheKeyboard(page.Editor.NativeHandle));

        (await read).Should().BeNull();
    }

    // A plain multiline text control is an Edit control, which has no OLE callback to set.
    [Fact]
    public Task AttachRefusesAControlThatIsntRichEdit() => Gui.Run(() => {
        Frame frame = new(null, nameof(RichEditOleCallbackTests));
        try {
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine);

            var attach = () => RichEditOleCallback.Attach(editor);

            attach.Should().Throw<InvalidOperationException>().WithMessage("*EM_SETOLECALLBACK*");
        } finally {
            frame.Destroy();
        }
    });
}
