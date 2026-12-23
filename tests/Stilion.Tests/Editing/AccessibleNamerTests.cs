using AwesomeAssertions;
using Oire.Stilion.Editing;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Editing;

/// <summary>
/// The namer gives a native window's MSAA object a name through Dynamic Annotation, and leaves the
/// object, its role and its text, the window's own, as JAWS and NVDA read it. The windows here are
/// RichEdit controls, whose MSAA object is their own, as the explorer's rename field's is.
/// </summary>
public sealed class AccessibleNamerTests {
    private const string Text = "class Sample {}";

    /// <summary>
    /// Shows a frame with a bare <c>MultiLine</c> <c>Rich2</c> text control holding
    /// <see cref="Text"/>, runs <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithEditor(Action<TextCtrl> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(AccessibleNamerTests));
        try {
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
            editor.ChangeValue(Text);
            frame.ShowWithoutActivating();
            body(editor);
        } finally {
            frame.Destroy();
        }
    });

    private static MsaaObject ReadClient(TextCtrl editor) => MsaaReader.Read(editor.NativeHandle, ObjectId.Client);

    [Fact]
    public Task NamesTheWindowAndKeepsItsRoleAndText() => WithEditor(editor => {
        ReadClient(editor).Name.Should().BeNullOrEmpty("the control has no name of its own");

        AccessibleNamer.SetName(editor.NativeHandle, "Rename a.txt");

        var client = ReadClient(editor);
        client.Name.Should().Be("Rename a.txt");
        client.Role.Should().Be(MsaaReader.RoleText, "the object is still RichEdit's own");
        client.Value!.TrimEnd('\r').Should().Be(Text);
    });

    [Fact]
    public Task NamesTheWindowAgain() => WithEditor(editor => {
        AccessibleNamer.SetName(editor.NativeHandle, "Rename a.txt");

        AccessibleNamer.SetName(editor.NativeHandle, "Rename b.txt");

        ReadClient(editor).Name.Should().Be("Rename b.txt");
    });

    // The name is cleared on WM_NCDESTROY, while the window is still there; once it's gone there's
    // no handle left to ask about it, so this checks that destroying the window with the name in
    // place raises nothing.
    [Fact]
    public Task TheWindowCanBeDestroyedWithTheNameInPlace() => Gui.Run(async () => {
        Frame frame = new(null, nameof(TheWindowCanBeDestroyedWithTheNameInPlace));
        TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
        AccessibleNamer.SetName(editor.NativeHandle, "Rename a.txt");

        frame.Destroy();
        await Gui.WaitUntil(() => editor.IsDisposed);

        Gui.TakeUnhandled().Should().BeEmpty();
    });

    [Fact]
    public Task RejectsMissingArguments() => WithEditor(editor => {
        ((Action)(() => AccessibleNamer.SetName(0, "Rename a.txt"))).Should().Throw<InvalidOperationException>();
        ((Action)(() => AccessibleNamer.SetName(editor.NativeHandle, ""))).Should().Throw<ArgumentException>();
        ((Action)(() => AccessibleNamer.SetName(editor.NativeHandle, null!))).Should().Throw<ArgumentException>();
        ReadClient(editor).Name.Should().BeNullOrEmpty();
    });
}
