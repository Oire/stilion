using AwesomeAssertions;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// What a paste test takes of the user's clipboard and puts back: every format held in global
/// memory, not only the text. Run inside <see cref="TestClipboard.With"/>, so the user's own
/// clipboard comes back too.
/// </summary>
public sealed class ClipboardSnapshotTests {
    [Fact]
    public Task PutsBackEveryFormatNotOnlyTheText() => Gui.Run(async () => {
        Frame frame = new(null, nameof(ClipboardSnapshotTests));
        try {
            TextCtrl editor = new(frame);
            frame.ShowWithoutActivating();
            await TestClipboard.With(TestClipboard.RichTextContent(), editor, async () => {
                ClipboardSnapshot? taken = null;
                await Gui.WaitUntil(() => (taken = ClipboardSnapshot.TryTake(editor.NativeHandle)) is not null, TestClipboard.Timeout);
                await Gui.WaitUntil(TestClipboard.Clear, TestClipboard.Timeout);
                Clipboard.HasData(DataFormat.Named(PasteState.RichTextFormat)).Should().BeFalse("the clipboard was emptied");

                await Gui.WaitUntil(() => taken!.TryRestore(editor.NativeHandle), TestClipboard.Timeout);

                TestClipboard.ReadText(editor.NativeHandle).Should().Be(TestClipboard.PastedText);
                Clipboard.HasData(DataFormat.Named(PasteState.RichTextFormat)).Should().BeTrue("the rich text came back as well as the text");
                ClipboardSnapshot? again = null;
                await Gui.WaitUntil(() => (again = ClipboardSnapshot.TryTake(editor.NativeHandle)) is not null, TestClipboard.Timeout);
                again!.Formats.Should().BeEquivalentTo(taken!.Formats, "every format came back");
            });
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task AnEmptyClipboardIsPutBackEmpty() => Gui.Run(async () => {
        Frame frame = new(null, nameof(ClipboardSnapshotTests));
        try {
            TextCtrl editor = new(frame);
            frame.ShowWithoutActivating();
            await TestClipboard.With(new ClipboardContent { Text = "anything" }, editor, async () => {
                await Gui.WaitUntil(TestClipboard.Clear, TestClipboard.Timeout);
                ClipboardSnapshot? taken = null;
                await Gui.WaitUntil(() => (taken = ClipboardSnapshot.TryTake(editor.NativeHandle)) is not null, TestClipboard.Timeout);
                taken!.Formats.Should().BeEmpty();
                await Gui.WaitUntil(() => Clipboard.SetText("test") && Clipboard.Flush(), TestClipboard.Timeout);

                await Gui.WaitUntil(() => taken.TryRestore(editor.NativeHandle), TestClipboard.Timeout);

                Clipboard.HasText.Should().BeFalse();
            });
        } finally {
            frame.Destroy();
        }
    });
}
