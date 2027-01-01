using AwesomeAssertions;
using Oire.Stilion.Tests.Search;
using Oire.Stilion.Ui.Commands;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Edit's Cut, Copy and Paste with the focus in a field of a pane, such as the search page's: they work on that field, and
/// never on the editor behind it, whose text would change unseen.
/// </summary>
public sealed class FieldClipboardTests {
    [Fact]
    public Task CutCopyAndPasteWorkOnTheFieldWithTheFocus() => SearchWindow.Run(async search => {
        var commands = search.Window.Commands;
        var editor = search.Window.Editor;
        editor.WriteText("typed");
        editor.Select(1..3);
        search.Open("one two");
        var field = search.Pane.QueryField!;
        await TestClipboard.With(new ClipboardContent { Text = "held" }, field, async () => {
            field.Select(0..3);
            commands.Run(CommandId.Copy).Should().BeTrue();
            field.Value.Should().Be("one two");
            await WaitForClipboard(field, "one");

            field.Select(3..7);
            commands.Run(CommandId.Cut).Should().BeTrue();
            field.Value.Should().Be("one");
            await WaitForClipboard(field, " two");

            field.SetInsertionPointEnd();
            commands.Run(CommandId.Paste).Should().BeTrue();
            field.Value.Should().Be("one two");
        });

        search.Window.Page.Text.Should().Be("typed");
        (editor.SelectionStart, editor.SelectionLength).Should().Be((1, 2));
    });

    private static Task WaitForClipboard(TextCtrl field, string text) =>
        Gui.WaitUntil(() => TestClipboard.ReadText(field.NativeHandle) == text, TestClipboard.Timeout);
}
