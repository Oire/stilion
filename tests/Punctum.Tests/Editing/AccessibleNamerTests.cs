using AwesomeAssertions;
using Oire.Punctum.Editing;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Tests.Editing;

/// <summary>
/// The namer gives a RichEdit control's MSAA object a name through Dynamic Annotation, and leaves
/// the object, its role and its text, the control's own, as JAWS and NVDA read it.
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
    public Task NamesTheControlAndKeepsItsRoleAndText() => WithEditor(editor => {
        ReadClient(editor).Name.Should().BeNullOrEmpty("the control has no name of its own");
        using var namer = AccessibleNamer.Attach(editor);

        namer.SetName("Untitled");

        var client = ReadClient(editor);
        client.Name.Should().Be("Untitled");
        client.Role.Should().Be(MsaaReader.RoleText, "the object is still RichEdit's own");
        client.Value!.TrimEnd('\r').Should().Be(Text);
        namer.Name.Should().Be("Untitled");
        namer.IsAttached.Should().BeTrue();
    });

    [Fact]
    public Task NamesTheControlAgain() => WithEditor(editor => {
        using var namer = AccessibleNamer.Attach(editor);
        namer.SetName("Untitled");

        namer.SetName("sample.cs");

        ReadClient(editor).Name.Should().Be("sample.cs");
        namer.Name.Should().Be("sample.cs");
    });

    [Fact]
    public Task DisposeTakesTheNameAway() => WithEditor(editor => {
        var namer = AccessibleNamer.Attach(editor);
        namer.SetName("Untitled");

        namer.Dispose();
        namer.Dispose();

        var client = ReadClient(editor);
        client.Name.Should().BeNullOrEmpty();
        client.Role.Should().Be(MsaaReader.RoleText);
        namer.Name.Should().BeNull();
        namer.IsAttached.Should().BeFalse();
        ((Action)(() => namer.SetName("again"))).Should().Throw<ObjectDisposedException>();
    });

    // The name is cleared on WM_NCDESTROY, while the window is still there; once it's gone there's
    // no handle left to ask about it, so this checks that destroying the control with the name in
    // place raises nothing, and that the namer knows it's done.
    [Fact]
    public Task TheControlCanBeDestroyedWithTheNameInPlace() => Gui.Run(async () => {
        Frame frame = new(null, nameof(TheControlCanBeDestroyedWithTheNameInPlace));
        TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
        var namer = AccessibleNamer.Attach(editor);
        namer.SetName("Untitled");

        frame.Destroy();
        await Gui.WaitUntil(() => editor.IsDisposed);

        namer.IsAttached.Should().BeFalse();
        namer.Name.Should().BeNull("the name went with the window");
        namer.Dispose();
        ((Action)(() => namer.SetName("again"))).Should().Throw<ObjectDisposedException>();
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    // Why the namer exists (wxWidgets/wxWidgets#27501): wxWidgets' SetAccessibleName puts an MSAA
    // object of its own in place of RichEdit's, whose role reads as a client area rather than
    // editable text. When a WxKit release keeps the role, this fails: the page can call
    // SetAccessibleName, and the namer goes.
    [Fact]
    public Task WxWidgetsSetAccessibleNameStillReplacesRichEditsObject() => WithEditor(editor => {
        editor.SetAccessibleName("Untitled");

        var client = ReadClient(editor);
        client.Name.Should().Be("Untitled");
        client.Role.Should().NotBe(MsaaReader.RoleText, "wxWidgets' object replaces RichEdit's");
    });

    [Fact]
    public Task RejectsMissingArguments() => WithEditor(editor => {
        ((Action)(() => AccessibleNamer.Attach(null!))).Should().Throw<ArgumentNullException>();
        using var namer = AccessibleNamer.Attach(editor);
        ((Action)(() => namer.SetName(""))).Should().Throw<ArgumentException>();
        ((Action)(() => namer.SetName(null!))).Should().Throw<ArgumentException>();
        namer.Name.Should().BeNull();
    });
}
