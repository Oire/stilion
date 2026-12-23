using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using WxKit;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// Another program with the clipboard open: every cut, copy and paste says so once, takes no text away, and changes
/// nothing on the clipboard; one that has it only for a moment isn't noticed.
/// </summary>
public sealed class ClipboardInUseTests: IDisposable {
    private const string Text = "one two three";
    private const string Held = "held";
    private const string Message = "Another program is using the clipboard. Try again.";

    /// <summary>A moment, well under the 200 ms each call waits.</summary>
    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(60);

    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(ClipboardInUseTests),
        Guid.NewGuid().ToString("N")
    );

    public ClipboardInUseTests() {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), "");
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>
    /// Runs <paramref name="body"/> with a main window whose editor holds <see cref="Text"/>, "two" selected, and
    /// <see cref="Held"/> on the clipboard; the errors shown go to the list.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, CapturingAnnouncer, List<string>, Task> body) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        List<string> errors = [];
        window.ShowError = errors.Add;
        try {
            MainWindowBuilder.ShowInBackground(window);
            var page = window.Tabs.Current!;
            page.SetText(Text);
            page.Editor.Select(4..7);
            await TestClipboard.With(
                new ClipboardContent { Text = Held },
                page.Editor,
                () => body(window, announcer, errors)
            );
        } finally {
            window.Destroy();
        }
    });

    private static string? ReadClipboard(TextCtrl editor) => TestClipboard.ReadText(editor.NativeHandle);

    [Theory]
    [InlineData(nameof(CommandId.Cut))]
    [InlineData(nameof(CommandId.Copy))]
    [InlineData(nameof(CommandId.Paste))]
    public Task ACommandSaysSoOnceAndKeepsTheText(string name) => WithWindow(async (window, _, errors) => {
        var command = Enum.Parse<CommandId>(name);
        var editor = window.Tabs.Current!.Editor;
        using (ClipboardHolder holder = new()) {
            window.Commands.Run(command);
        }

        errors.Should().Equal(Message);
        editor.Value.Should().Be(Text);
        editor.SelectedText.Should().Be("two");
        await Gui.WaitUntil(() => ReadClipboard(editor) == Held, TestClipboard.Timeout);
        // It works again as soon as the other program lets go.
        window.Commands.Run(command);
        errors.Should().ContainSingle();
        editor.Value.Should().Be(command switch {
            CommandId.Cut => "one  three",
            CommandId.Copy => Text,
            _ => "one held three",
        });
        await Gui.WaitUntil(() => ReadClipboard(editor) == (command == CommandId.Paste ? Held : "two"), TestClipboard.Timeout);
    });

    // The older keys, which reach the control itself rather than a command, those of the numeric keypad too.
    [Theory]
    [InlineData("Ctrl+Insert", true)]
    [InlineData("Ctrl+Insert", false)]
    [InlineData("Shift+Delete", true)]
    [InlineData("Shift+Delete", false)]
    [InlineData("Shift+Insert", true)]
    [InlineData("Shift+Insert", false)]
    public Task AKeyOfTheControlSaysSoOnceAndKeepsTheText(string keys, bool isExtended) => WithWindow(async (window, _, errors) => {
        // VK_INSERT (WinUser.h).
        const int Insert = 0x2D;
        var editor = window.Tabs.Current!.Editor;
        void Press() {
            if (keys == "Ctrl+Insert") {
                KeyPresser.PressKeyWithControl(editor.NativeHandle, Insert, isExtended);
            } else {
                KeyPresser.PressKeyWithShift(
                    editor.NativeHandle,
                    keys == "Shift+Delete" ? KeyPresser.Delete : Insert,
                    isExtended
                );
            }
        }

        using (ClipboardHolder holder = new()) {
            Press();
        }

        errors.Should().Equal(Message);
        editor.Value.Should().Be(Text);
        Press();
        errors.Should().ContainSingle();
        editor.Value.Should().Be(keys switch {
            "Ctrl+Insert" => Text,
            "Shift+Delete" => "one  three",
            _ => "one held three",
        });
        await Gui.WaitUntil(() => ReadClipboard(editor) == (keys == "Shift+Insert" ? Held : "two"), TestClipboard.Timeout);
    });

    [Theory]
    [InlineData(nameof(CommandId.Cut), "one  three", "two")]
    [InlineData(nameof(CommandId.Copy), Text, "two")]
    [InlineData(nameof(CommandId.Paste), "one held three", Held)]
    public Task AClipboardInUseForAMomentIsWaitedFor(string name, string text, string clipboard) =>
        WithWindow(async (window, _, errors) => {
            var editor = window.Tabs.Current!.Editor;
            using (ClipboardHolder holder = new(Moment)) {
                window.Commands.Run(Enum.Parse<CommandId>(name));
            }

            errors.Should().BeEmpty();
            editor.Value.Should().Be(text);
            await Gui.WaitUntil(() => ReadClipboard(editor) == clipboard, TestClipboard.Timeout);
        });

    [Fact]
    public Task PastingWithNoTextOnTheClipboardSaysNothing() => WithWindow(async (window, _, errors) => {
        await Gui.WaitUntil(TestClipboard.Clear, TestClipboard.Timeout);

        window.Tabs.Current!.Editor.Paste();

        errors.Should().BeEmpty();
        window.Tabs.Current.Editor.Value.Should().Be(Text);
    });

    [Fact]
    public Task CopyPathSaysSoOnce() => WithWindow(async (window, announcer, errors) => {
        await window.OpenFolderAsync(folder);
        var pane = window.Explorer;
        var node = pane.RootNode!.Children.Should().ContainSingle().Subject;
        announcer.Clear();
        using (ClipboardHolder holder = new()) {
            pane.CopyPath(node, isRelative: false).Should().BeFalse();
            pane.CopyPath(node, isRelative: true).Should().BeFalse();
        }

        errors.Should().Equal(Message, Message);
        announcer.Messages.Should().BeEmpty();
        pane.CopyPath(node, isRelative: true).Should().BeTrue();
        await Gui.WaitUntil(() => ReadClipboard(window.Tabs.Current!.Editor) == "a.txt", TestClipboard.Timeout);
    });

    // A message box would take the focus from the field, and so rename the file.
    [Fact]
    public Task PastingIntoTheRenameFieldAnnouncesIt() => WithWindow(async (window, announcer, errors) => {
        await window.OpenFolderAsync(folder);
        var pane = window.Explorer;
        var node = pane.RootNode!.Children.Single();
        pane.BeginRename(node);
        await Gui.WaitUntil(() => pane.Tree.EditControl is not null);
        announcer.Clear();
        using (ClipboardHolder holder = new()) {
            pane.Tree.EditControl!.Paste();
        }

        announcer.Messages.Should().Equal(Message);
        errors.Should().BeEmpty();
        pane.Tree.EditControl!.Value.Should().Be("a.txt");
        pane.Tree.EndEditLabel(node.Item!.Value, discardChanges: true);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AFieldOfADialogSaysSoOnceAndKeepsTheText(bool isMultiLine) => WithWindow(async (window, _, _) => {
        using Dialog dialog = new(window, "Field");
        TextCtrl field = new(dialog, Text, style: isMultiLine ? TextCtrlStyle.MultiLine : default);
        var shown = 0;
        ClipboardHandler.AttachToField(field).ShowInUse = () => shown++;
        Action[] actions = [field.Cut, field.Copy, field.Paste];
        foreach (var action in actions) {
            field.Select(4..7);
            shown = 0;
            using (ClipboardHolder holder = new()) {
                action();
            }

            shown.Should().Be(1);
            field.Value.Should().Be(Text);
        }

        field.Select(4..7);
        field.Cut();
        field.Value.Should().Be("one  three");
        field.Paste();
        field.Value.Should().Be(Text);
        field.Select(0..3);
        field.Copy();
        shown.Should().Be(1, "nothing was in its way");
        await Gui.WaitUntil(() => ReadClipboard(field) == "one", TestClipboard.Timeout);
    });

    [Fact]
    public Task WxWidgetsErrorsAreTakenRatherThanShown() => WithWindow(async (_, _, _) => {
        WxErrorCollector.Take();
        using (ClipboardHolder holder = new()) {
            SystemClipboard.TrySetText("never there").Should().BeFalse();
        }

        // wxWidgets shows its dialog at the next idle time, and it would keep this from ending.
        await Task.Delay(300);
        WxErrorCollector.Take().Should().NotBeEmpty("wxWidgets logged an error, which it would have shown");
        WxErrorCollector.Take().Should().BeEmpty();
    });
}
