using AwesomeAssertions;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The editor's context menu in the main window, shown at a fixed size: it opens once from the
/// keyboard and the mouse, its items as MSAA reads them, enabled as their commands can be done, and
/// each running the Edit menu's command.
/// </summary>
/// <remarks>
/// The menu is modal: the GUI thread waits in its loop while <see cref="PopupMenuCloser"/>, on a
/// thread of its own, reads it and presses a key in it.
/// </remarks>
public sealed class EditorContextMenuTests {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>How long to wait for the menu to open: well under <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan MenuTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long to let the window handle what follows a menu, before checking no second one opened:
    /// well under <see cref="Gui.Timeout"/>.
    /// </summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    /// <summary><c>WM_RBUTTONDOWN</c> (<c>WinUser.h</c>).</summary>
    private const int RightButtonDown = 0x0204;

    /// <summary><c>WM_RBUTTONUP</c> (<c>WinUser.h</c>).</summary>
    private const int RightButtonUp = 0x0205;

    /// <summary><c>MK_RBUTTON</c> (<c>WinUser.h</c>): the right button is down.</summary>
    private const int RightButton = 0x2;

    /// <summary>The virtual key of the letter D, Delete's mnemonic (<c>WinUser.h</c>).</summary>
    private const int D = 'D';

    /// <summary>The virtual key of the letter P, Paste's mnemonic (<c>WinUser.h</c>).</summary>
    private const int P = 'P';

    /// <summary>The virtual key of the letter U, Undo's mnemonic (<c>WinUser.h</c>).</summary>
    private const int U = 'U';

    /// <summary>The virtual key of the letter R, Redo's mnemonic (<c>WinUser.h</c>).</summary>
    private const int R = 'R';

    /// <summary>The virtual key of the letter T, Cut's mnemonic (<c>WinUser.h</c>).</summary>
    private const int T = 'T';

    /// <summary>The virtual key of the letter C, Copy's mnemonic (<c>WinUser.h</c>).</summary>
    private const int C = 'C';

    /// <summary>The virtual key of the letter A, Select All's mnemonic (<c>WinUser.h</c>).</summary>
    private const int A = 'A';

    /// <summary><c>VK_DOWN</c> (<c>WinUser.h</c>): the down arrow, which moves in a menu and leaves it open.</summary>
    private const int Down = 0x28;

    /// <summary>A keyword, an operator, a comment and a string, on lines that all fit in view.</summary>
    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n    string text = \"hello\";\n}";

    /// <summary>The menu's items as MSAA names them, a separator's name null.</summary>
    private static readonly string?[] ItemNames = [
        "Undo\tCtrl+Z",
        "Redo\tCtrl+Y",
        null,
        "Cut\tCtrl+X",
        "Copy\tCtrl+C",
        "Paste\tCtrl+V",
        "Delete",
        null,
        "Select All\tCtrl+A",
    ];

    /// <summary>
    /// Shows a main window at a fixed size with <see cref="Sample"/> in its editor, runs
    /// <paramref name="body"/>, and destroys the window.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, Task> body) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            window.ShowText(Sample, ".cs");
            await body(window);
        } finally {
            window.Destroy();
        }
    });

    /// <summary>The window's editor's context menu.</summary>
    private static EditorContextMenu MenuOf(MainWindow window) => window.Page.EditorContextMenu!;

    /// <summary>
    /// Opens the context menu with <paramref name="open"/>, which waits in the menu's loop, reads it,
    /// and presses <paramref name="key"/> in it.
    /// </summary>
    private static async Task<(int Role, IReadOnlyList<MsaaMenuItem> Items)> OpenAndPress(Action open, int key) {
        var read = PopupMenuCloser.ReadAndPressWhenShown(key, MenuTimeout);
        open();
        var menu = await read;
        menu.Should().NotBeNull("the context menu opened");
        return menu!.Value;
    }

    /// <summary>Opens the context menu as the Applications key does, reads it, and presses <paramref name="key"/> in it.</summary>
    private static Task<(int Role, IReadOnlyList<MsaaMenuItem> Items)> OpenFromTheKeyboard(MainWindow window, int key) =>
        OpenAndPress(() => KeyPresser.OpenContextMenuFromTheKeyboard(window.Editor.NativeHandle), key);

    /// <summary>Whether each of the menu's items, by its name without its shortcut, is enabled.</summary>
    private static Dictionary<string, bool> EnabledItems(IReadOnlyList<MsaaMenuItem> items) =>
        items.Where(item => item.Role == MsaaReader.RoleMenuItem)
            .ToDictionary(item => item.Name!.Split('\t')[0], item => item.IsEnabled);

    // The closer's bound: a key that leaves the menu open fails the read, and the closer ends the
    // menu, so the GUI thread comes back from its loop instead of keeping every test after waiting.
    [Fact]
    public Task AMenuTheKeyLeavesOpenIsEndedAndTheReadFails() => WithWindow(async window => {
        // The whole of it passes here.
        var read = PopupMenuCloser.ReadAndPressWhenShown(Down, TimeSpan.FromSeconds(3));

        KeyPresser.OpenContextMenuFromTheKeyboard(window.Editor.NativeHandle);

        var reading = async () => await read;
        await reading.Should().ThrowAsync<TimeoutException>().WithMessage("*ended with WM_CANCELMODE*");
        window.Editor.Value.Should().Be(Sample);
    });

    [Fact]
    public Task OpensOnceFromTheApplicationsKeyBelowTheInsertionPoint() => WithWindow(async window => {
        var editor = window.Editor;
        var position = Sample.IndexOf("sum", StringComparison.Ordinal);
        editor.InsertionPoint = position;

        var (role, items) = await OpenFromTheKeyboard(window, KeyPresser.Escape);

        role.Should().Be(MsaaReader.RoleMenuPopup);
        items.Select(item => item.Role == MsaaReader.RoleSeparator ? null : item.Name).Should().Equal(ItemNames);
        var caret = editor.PositionToCoords(position)!.Value;
        MenuOf(window).LastPosition.Should().Be(new Point(caret.X, caret.Y + editor.CharHeight));
        await Task.Delay(SettleTime);
        MenuOf(window).TimesShown.Should().Be(1);
        editor.Value.Should().Be(Sample, "Escape closes the menu and does nothing else");
    });

    // Scrolled away from the insertion point, the menu opens in view, at the editor's corner.
    [Fact]
    public Task OpensAtTheTopLeftCornerWhenTheInsertionPointIsOutOfView() => WithWindow(async window => {
        var editor = window.Editor;
        window.ShowText(String.Concat(Enumerable.Repeat(Sample + "\n", 100)), ".cs");
        editor.InsertionPoint = 0;
        InteropMethods.SendMessage(editor.NativeHandle, RichEdit.EmLineScroll, 0, 200);

        await OpenFromTheKeyboard(window, KeyPresser.Escape);

        MenuOf(window).LastPosition.Should().Be(new Point(0, 0));
    });

    [Fact]
    public Task OpensOnceFromShiftF10() => WithWindow(async window => {
        await OpenAndPress(() => KeyPresser.PressF10WithShift(window.Editor.NativeHandle), KeyPresser.Escape);

        await Task.Delay(SettleTime);
        MenuOf(window).TimesShown.Should().Be(1);
    });

    // wxWidgets raises the context menu event on the button's release, which then never reaches
    // RichEdit, so no second menu follows.
    [Fact]
    public Task OpensOnceFromARightClickWhereTheClickWas() => WithWindow(async window => {
        var handle = window.Editor.NativeHandle;
        var where = (20 << 16) | 30;

        await OpenAndPress(
            () => {
                InteropMethods.SendMessage(handle, RightButtonDown, RightButton, where);
                InteropMethods.SendMessage(handle, RightButtonUp, 0, where);
            },
            KeyPresser.Escape
        );

        MenuOf(window).LastPosition.Should().Be(new Point(30, 20));
        await Task.Delay(SettleTime);
        MenuOf(window).TimesShown.Should().Be(1);
    });

    [Fact]
    public Task EveryItemHasAMnemonicAndIsTheEditMenusCommand() => WithWindow(async window => {
        var (_, items) = await OpenFromTheKeyboard(window, KeyPresser.Escape);

        var menuItems = items.Where(item => item.Role == MsaaReader.RoleMenuItem).ToList();
        menuItems.Should().OnlyContain(item => !String.IsNullOrEmpty(item.KeyboardShortcut));
        menuItems.Select(item => item.KeyboardShortcut).Should().OnlyHaveUniqueItems();

        using var menu = MenuOf(window).Build();
        foreach (var item in menu.Items.Where(item => !item.IsSeparator)) {
            var command = window.Commands.Find(item.Id);
            command.Should().NotBeNull();
            command!.Menu.Should().Be(CommandMenu.Edit);
            item.Label.Should().Be(command.MenuLabel);
        }
    });

    [Fact]
    public Task EnablesItemsAsTheirCommandsCanBeDone() => WithWindow(async window => {
        var editor = window.Editor;
        editor.Select(0..0);

        var opened = EnabledItems((await OpenFromTheKeyboard(window, KeyPresser.Escape)).Items);
        opened["Undo"].Should().BeFalse("nothing was edited");
        opened["Redo"].Should().BeFalse("nothing was undone");
        opened["Cut"].Should().BeFalse("nothing is selected");
        opened["Copy"].Should().BeFalse("nothing is selected");
        opened["Delete"].Should().BeFalse("nothing is selected");
        opened["Select All"].Should().BeTrue("there is text to select");

        editor.WriteText("x");
        editor.Select(0..5);
        opened = EnabledItems((await OpenFromTheKeyboard(window, KeyPresser.Escape)).Items);
        opened["Undo"].Should().BeTrue("text was typed");
        opened["Redo"].Should().BeFalse();
        opened["Cut"].Should().BeTrue("text is selected");
        opened["Copy"].Should().BeTrue("text is selected");
        opened["Delete"].Should().BeTrue("text is selected");

        editor.Undo();
        opened = EnabledItems((await OpenFromTheKeyboard(window, KeyPresser.Escape)).Items);
        opened["Redo"].Should().BeTrue("the typing was undone");

        window.Page.Document.IsReadOnly = true;
        editor.Select(0..5);
        opened = EnabledItems((await OpenFromTheKeyboard(window, KeyPresser.Escape)).Items);
        opened["Cut"].Should().BeFalse("the editor is read-only");
        opened["Paste"].Should().BeFalse("the editor is read-only");
        opened["Delete"].Should().BeFalse("the editor is read-only");
        opened["Copy"].Should().BeTrue("read-only text can be copied");
    });

    [Fact]
    public Task DeleteDeletesTheSelectionUndoably() => WithWindow(async window => {
        var editor = window.Editor;
        var position = Sample.IndexOf("sum ", StringComparison.Ordinal);
        editor.Select(position..(position + 4));
        var foundNearSelection = window.Page.EditsFoundNearSelection;

        await OpenFromTheKeyboard(window, D);

        await Gui.WaitUntil(() => editor.Value != Sample, MenuTimeout);
        editor.Value.Should().Be(Sample.Remove(position, 4));
        window.Page.EditsFoundNearSelection.Should().Be(foundNearSelection + 1, "the edit is found around the selection");
        editor.Undo();
        editor.Value.Should().Be(Sample);
    });

    // Paste runs the Edit menu's command, which pastes the clipboard's text alone.
    [Fact]
    public Task PasteFromTheMenuPastesPlainText() => WithWindow(window => {
        var editor = window.Editor;
        return TestClipboard.With(TestClipboard.RichTextContent(), editor, async () => {
            var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
            var before = editor.GetStyle(position - 1);
            editor.Select(position..position);

            // Another application may have the clipboard open for a moment, and the paste do nothing.
            var deadline = DateTime.UtcNow + TestClipboard.Timeout;
            while (editor.Value == Sample && DateTime.UtcNow < deadline) {
                await OpenFromTheKeyboard(window, P);
                await Task.Delay(50);
            }

            editor.Value.Should().Be(Sample.Insert(position, TestClipboard.PastedText), PasteState.Read(editor).ToString());
            for (var i = position; i < position + TestClipboard.PastedText.Length; i++) {
                editor.GetStyle(i).Should().Be(before, "the pasted text takes the format of the text before it");
            }
        });
    });

    [Fact]
    public Task UndoAndRedoFromTheMenuUndoAndRedoTheEdit() => WithWindow(async window => {
        var editor = window.Editor;
        editor.Select(0..0);
        editor.WriteText("x");
        var typed = "x" + Sample;

        await OpenFromTheKeyboard(window, U);
        await Gui.WaitUntil(() => editor.Value == Sample, MenuTimeout);

        await OpenFromTheKeyboard(window, R);
        await Gui.WaitUntil(() => editor.Value == typed, MenuTimeout);
        editor.Value.Should().Be(typed);
    });

    [Fact]
    public Task SelectAllFromTheMenuSelectsTheWholeText() => WithWindow(async window => {
        var editor = window.Editor;
        editor.Select(3..3);

        await OpenFromTheKeyboard(window, A);

        await Gui.WaitUntil(() => editor.SelectionLength == Sample.Length, MenuTimeout);
        editor.SelectionStart.Should().Be(0);
        editor.Value.Should().Be(Sample);
    });

    // Cut and Copy put the selected text on the user's clipboard, which TestClipboard puts back.
    [Fact]
    public Task CutAndCopyFromTheMenuPutTheSelectionOnTheClipboard() => WithWindow(window => {
        var editor = window.Editor;
        return TestClipboard.With(new ClipboardContent { Text = "before" }, editor, async () => {
            var position = Sample.IndexOf("sum ", StringComparison.Ordinal);
            editor.Select(position..(position + 3));

            // Another application may have the clipboard open for a moment, and the copy or the cut do nothing.
            var deadline = DateTime.UtcNow + TestClipboard.Timeout;
            while (TestClipboard.ReadText(editor.NativeHandle) != "sum" && DateTime.UtcNow < deadline) {
                await OpenFromTheKeyboard(window, C);
                await Task.Delay(50);
            }

            TestClipboard.ReadText(editor.NativeHandle).Should().Be("sum");
            editor.Value.Should().Be(Sample, "copying changes nothing");

            await Gui.WaitUntil(() => Clipboard.SetText("before") && Clipboard.Flush(), TestClipboard.Timeout);
            editor.Select(position..(position + 3));
            deadline = DateTime.UtcNow + TestClipboard.Timeout;
            while (editor.Value == Sample && DateTime.UtcNow < deadline) {
                await OpenFromTheKeyboard(window, T);
                await Task.Delay(50);
            }

            editor.Value.Should().Be(Sample.Remove(position, 3));
            await Gui.WaitUntil(() => TestClipboard.ReadText(editor.NativeHandle) == "sum", TestClipboard.Timeout);
        });
    });
}
