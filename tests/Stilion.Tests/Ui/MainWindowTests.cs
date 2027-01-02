using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Documents;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using BackendId = Refractor.BackendId;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The main window, shown at a fixed size: its title, its menus and their commands, its status bar,
/// and opening a file.
/// </summary>
public sealed class MainWindowTests: IDisposable {
    /// <summary>
    /// How long to wait for the system to make the test's window active before skipping: well under
    /// <see cref="Gui.Timeout"/>.
    /// </summary>
    private static readonly TimeSpan ActivationTimeout = TimeSpan.FromSeconds(3);

    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary><c>EM_SCROLLCARET</c> (<c>WinUser.h</c>): scrolls the insertion point into view.</summary>
    private const int EmScrollCaret = 0x00B7;

    /// <summary>
    /// A keyword, an operator in the default color, a comment and a string, on lines that all fit
    /// in view.
    /// </summary>
    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n    string text = \"hello\";\n}";

    /// <summary>A folder of this test class's own, for files to open and folders to show.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "MainWindowTests",
        Guid.NewGuid().ToString("N")
    );

    public MainWindowTests() => Directory.CreateDirectory(folder);

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>Shows a main window at a fixed size, runs <paramref name="body"/>, and destroys the window.</summary>
    private static Task WithWindow(Func<MainWindow, Task> body, AppFolders? folders = null) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build(folders: folders);
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            await body(window);
        } finally {
            window.Destroy();
        }
    });

    private static Task WithWindow(Action<MainWindow> body, AppFolders? folders = null) => WithWindow(window => {
        body(window);
        return Task.CompletedTask;
    }, folders);

    /// <summary>Writes <paramref name="bytes"/> to <paramref name="name"/> in the test's folder; returns its path.</summary>
    private string WriteFile(string name, byte[] bytes) {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Where the line <paramref name="line"/>, from 0, starts in <paramref name="text"/>.</summary>
    private static int LineStart(string text, int line) {
        var start = 0;
        for (var i = 0; i < line; i++) {
            start = text.IndexOf('\n', start) + 1;
        }

        return start;
    }

    /// <summary>Counts the idle events the window's editor gets, handled in the same pass as the window's.</summary>
    private static Func<int> CountIdleEvents(MainWindow window) {
        var count = 0;
        window.Editor.Idle += (_, e) => {
            e.Skip();
            count++;
        };
        return () => count;
    }

    /// <summary>What every field of the status bar shows, in order.</summary>
    private static string[] StatusFields(MainWindow window) =>
        [.. Enum.GetValues<StatusBarField>().Select(window.GetStatusText)];

    private static MenuItem ItemOf(MainWindow window, CommandId id) => window.MenuBar!.FindItem((int)id)!;

    /// <summary>
    /// Presses <paramref name="shortcut"/> in the editor, through the GUI thread's message loop, as the
    /// keyboard does, then waits until <paramref name="condition"/> holds. A chord's keys go to the
    /// window's chord handler as its CharHook gives them, as in <see cref="PaneNavigatorTests"/>.
    /// </summary>
    private static async Task PressShortcut(MainWindow window, string shortcut, Func<bool> condition) {
        var keystrokes = shortcut.Split(' ').Select(keystroke => Accelerator.Parse(keystroke, 1)).ToList();
        if (keystrokes.Count > 1) {
            keystrokes.ForEach(keystroke => window.HandleKey(keystroke.Key, keystroke.Modifiers).Should().BeTrue());
            await Gui.WaitUntil(condition);
            return;
        }

        // A letter's key code is its capital's, as its virtual key is.
        var pressed = keystrokes[0].Key;
        var (editor, key) = (window.Editor.NativeHandle, pressed == KeyCode.F4 ? KeyPresser.F4 : (int)pressed);
        await (keystrokes[0].Modifiers switch {
            KeyModifiers.None => KeyPresser.Post(editor, key, condition),
            KeyModifiers.Shift => KeyPresser.PostWithShift(editor, key, condition),
            KeyModifiers.Control => KeyPresser.PostWithControl(editor, key, condition),
            KeyModifiers.Control | KeyModifiers.Shift => KeyPresser.PostWithControlAndShift(editor, key, condition),
            _ => throw new NotSupportedException($"The test can't press {shortcut} yet."),
        });
    }

    // Through the accelerators and the chord handler: Windows opens and closes a shortcut's menu, and drops
    // the command of an item disabled then, so running the command directly would prove nothing. The
    // explorer's F2 and Delete are the tree's own keys (ExplorerPaneTests). Copy says why only in the search results
    // (SearchResultCopyTests): in a text with nothing selected it's silent, as everywhere in Windows.
    [Fact]
    public Task EveryShortcutOfACommandThatCantBeDoneSaysWhyOnce() => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            MainWindowBuilder.ShowInBackground(window);
            var commands = window.Commands.Commands
                .Where(command => command is { Refused: not null, Shortcut: not null, Id: not CommandId.Copy }
                    && command.Menu != CommandMenu.Explorer)
                .ToList();
            commands.Select(command => command.Id).Should().Contain([CommandId.Undo, CommandId.Redo, CommandId.Explorer]);
            foreach (var command in commands) {
                command.CanRun.Should().BeFalse("{0} has nothing to act on in a new window", command.Id);
                announcer.Clear();
                command.Refused!();
                var why = announcer.Messages.Should().ContainSingle().Which;
                foreach (var shortcut in command.ExtraShortcuts.Prepend(command.Shortcut!)) {
                    announcer.Clear();

                    await PressShortcut(window, shortcut, () => announcer.Messages.Contains(why));
                    await Task.Delay(50);

                    announcer.Messages.Count(message => message == why)
                        .Should().Be(1, "{0} says why it can't be done, once", shortcut);
                    announcer.Messages.Should().HaveCount(command.IsChord ? 2 : 1, "only a chord says more: that it waits");
                }
            }
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task IsNamedAfterItsTitle() => WithWindow(window => {
        window.Title.Should().Be($"Untitled 1 - {App.Name}");
        AccessibilityInfo.Of(window).Name.Should().Be(window.Title);
    });

    [Fact]
    public Task PutsAnAsteriskBeforeAModifiedDocumentsName() => WithWindow(window => {
        window.Editor.IsModified.Should().BeFalse();

        window.Editor.WriteText("x");

        window.Title.Should().Be($"*Untitled 1 - {App.Name}");
        AccessibilityInfo.Of(window).Name.Should().Be(window.Title);
    });

    [Fact]
    public Task NamesTheFolderInTheTitleWhenOneIsOpen() => Gui.Run(() => {
        MainWindow.FormatTitle("notes.cs", false, null).Should().Be($"notes.cs - {App.Name}");
        MainWindow.FormatTitle("notes.cs", true, "project").Should().Be($"*notes.cs - project - {App.Name}");
        ((Action)(() => MainWindow.FormatTitle("", false, null))).Should().Throw<ArgumentException>();
    });

    [Fact]
    public Task GoesAwayWithoutAnUnhandledException() => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        MainWindowBuilder.ShowInBackground(window);

        window.Destroy();
        // wxWidgets destroys a top-level window when it next goes idle.
        await Gui.WaitUntil(() => window.IsDisposed);

        Gui.TakeUnhandled().Should().BeEmpty();
        Gui.TakeAssertions().Should().BeEmpty();
    });

    [Fact]
    public Task HasTheFileEditViewGoWindowAndHelpMenus() => WithWindow(window => {
        var bar = window.MenuBar!;

        Enumerable.Range(0, bar.Menus.Count).Select(bar.GetMenuLabel)
            .Should().Equal("&File", "&Edit", "&View", "&Go", "&Window", "&Help");
    });

    // Word Wrap waited on the Edit menu until Change Language gave View a second command.
    [Fact]
    public Task PutsThePaletteThePanesWordWrapAndTheLanguageCommandsOnTheViewMenu() => WithWindow(window => {
        var view = window.MenuBar!.Menus[2];

        var items = view.Items.Where(item => !item.IsSeparator).ToList();
        items.Take(14).Select(item => item.Id).Should().Equal(
            (int)CommandId.CommandPalette,
            (int)CommandId.NextPane,
            (int)CommandId.PreviousPane,
            (int)CommandId.Explorer,
            (int)CommandId.WiderSideBar,
            (int)CommandId.NarrowerSideBar,
            (int)CommandId.Panel,
            (int)CommandId.TallerPanel,
            (int)CommandId.ShorterPanel,
            (int)CommandId.Search,
            (int)CommandId.Notifications,
            (int)CommandId.WordWrap,
            (int)CommandId.ChangeLanguage,
            (int)CommandId.ImportLanguage
        );
        items.Should().HaveCount(15);
        items[14].SubMenu.Should().BeSameAs(window.ThemeMenu.Submenu, "View, Theme comes last");
        view.Items.Select(item => item.IsSeparator).Take(14).Should().Equal(
            [false, true, false, false, true, false, false, false, false, false, false, false, false, true],
            "the command palette, moving between the panes, then the explorer, the panel, their sizes and the panel's pages, each a group of its own"
        );
        window.MenuBar!.Menus[1].Items.Select(item => item.Id).Should().NotContain((int)CommandId.WordWrap);
    });

    [Fact]
    public Task GivesEveryMenuAndItemAMnemonicOfItsOwnAndShowsEveryShortcut() => WithWindow(window => {
        var bar = window.MenuBar!;
        List<char> menuMnemonics = [];
        for (var position = 0; position < bar.Menus.Count; position++) {
            var title = bar.GetMenuLabel(position);
            CommandCatalog.HasMnemonic(title).Should().BeTrue($"the menu {title} is opened with Alt and its letter");
            menuMnemonics.Add(MnemonicOf(title));

            CheckItems(window, bar.Menus[position], title);
        }

        menuMnemonics.Should().OnlyHaveUniqueItems();
        window.Commands.Commands.Where(command => command.Menu != CommandMenu.Explorer).Select(command => command.Id)
            .Should().OnlyContain(id => bar.FindItem((int)id) != null, "every command has its menu item");
        window.Commands.Commands.Where(command => command.Menu == CommandMenu.Explorer).Select(command => command.Id)
            .Should().OnlyContain(id => bar.FindItem((int)id) == null, "the explorer's commands are on its context menu alone");
    });

    /// <summary>
    /// Checks that <paramref name="menu"/> holds more than one item, each with a mnemonic of its own
    /// and its command's shortcut shown, and each of its submenus likewise.
    /// </summary>
    private static void CheckItems(MainWindow window, Menu menu, string title) {
        var items = menu.Items.Where(item => !item.IsSeparator).ToList();
        items.Should().HaveCountGreaterThan(1, $"no menu holds a single item, and {title} holds {items.Count}");
        List<char> itemMnemonics = [];
        foreach (var item in items) {
            if (item.SubMenu is { } submenu) {
                item.Label.Should().MatchRegex("^[^\t]*&[^&\t]", "a submenu is opened with its letter");
                item.Label.Should().NotContain("\t");
                itemMnemonics.Add(MnemonicOf(item.Label));
                CheckItems(window, submenu, item.Label);
                continue;
            }

            if (item.Id >= ThemeMenu.FirstThemeId) {
                // A theme's item: its name, with no shortcut, and too many for a letter each.
                item.Label.Should().NotContain("\t");
                continue;
            }

            if (item.Id >= WindowMenu.FirstFileId) {
                // An open document's item: its number, and Alt with it.
                item.Label.Should().MatchRegex(@"^&[1-9] [^\t]*\tAlt\+[1-9]$");
                itemMnemonics.Add(MnemonicOf(item.Label));
                continue;
            }

            var command = window.Commands.Find(item.Id);
            command.Should().NotBeNull($"the item {item.Label} runs a command of the catalog");
            item.Label.Should().MatchRegex("^[^\t]*&[^&\t]", "an item is chosen with its letter");
            itemMnemonics.Add(MnemonicOf(item.Label));
            if (command!.Shortcut is { } shortcut) {
                // A chord's ends in a no-break space, so wxWidgets makes no accelerator of it.
                var shown = command.IsChord ? shortcut + AppCommand.ChordEnd : shortcut;
                item.Label.Should().EndWith("\t" + shown, "an item shows its shortcut");
            } else {
                item.Label.Should().NotContain("\t");
            }
        }

        itemMnemonics.Should().OnlyHaveUniqueItems($"each item of {title} has a letter of its own");
    }

    /// <summary>The letter after the ampersand of <paramref name="label"/>, in capitals.</summary>
    private static char MnemonicOf(string label) {
        var at = label.IndexOf('&', StringComparison.Ordinal);
        return Char.ToUpperInvariant(label[at + 1]);
    }

    [Fact]
    public Task GivesTheCommandsTheirShortcuts() => WithWindow(window => {
        Dictionary<CommandId, string> expected = new() {
            [CommandId.New] = "Ctrl+N",
            [CommandId.NewWindow] = "Ctrl+Shift+N",
            [CommandId.Open] = "Ctrl+O",
            [CommandId.OpenFolder] = "Ctrl+K Ctrl+O",
            [CommandId.OpenRecent] = "Ctrl+Shift+R",
            [CommandId.Save] = "Ctrl+S",
            [CommandId.SaveAs] = "Ctrl+Shift+S",
            [CommandId.SaveAll] = "Ctrl+K S",
            [CommandId.CloseTab] = "Ctrl+W",
            [CommandId.CloseWindow] = "Alt+F4",
            [CommandId.Settings] = "Ctrl+,",
            [CommandId.NextTab] = "Ctrl+Tab",
            [CommandId.PreviousTab] = "Ctrl+Shift+Tab",
            [CommandId.Undo] = "Ctrl+Z",
            [CommandId.Redo] = "Ctrl+Y",
            [CommandId.Cut] = "Ctrl+X",
            [CommandId.Copy] = "Ctrl+C",
            [CommandId.Paste] = "Ctrl+V",
            [CommandId.SelectAll] = "Ctrl+A",
            [CommandId.Explorer] = "Ctrl+Shift+E",
            [CommandId.NextPane] = "F6",
            [CommandId.PreviousPane] = "Shift+F6",
            [CommandId.WiderSideBar] = "Ctrl+K Right",
            [CommandId.NarrowerSideBar] = "Ctrl+K Left",
            [CommandId.Panel] = "Ctrl+J",
            [CommandId.TallerPanel] = "Ctrl+K Up",
            [CommandId.ShorterPanel] = "Ctrl+K Down",
            [CommandId.WordWrap] = "Alt+Z",
            [CommandId.ChangeLanguage] = "Ctrl+K M",
            [CommandId.CommandPalette] = "Ctrl+Shift+P",
            [CommandId.GoToFile] = "Ctrl+P",
            [CommandId.GoToLine] = "Ctrl+G",
            [CommandId.NextSearchResult] = "F4",
            [CommandId.PreviousSearchResult] = "Shift+F4",
            [CommandId.Find] = "Ctrl+F",
            [CommandId.FindNext] = "F3",
            [CommandId.FindPrevious] = "Shift+F3",
            [CommandId.Replace] = "Ctrl+H",
        };

        foreach (var (id, shortcut) in expected) {
            window.Commands.Find(id)!.Shortcut.Should().Be(shortcut);
        }

        window.Commands.Find(CommandId.Delete)!.Shortcut.Should().BeNull("the Delete key stays the editor's own");
        window.Commands.Find(CommandId.Exit)!.Shortcut.Should().BeNull("Alt+F4 closes the window, as VS Code's Exit has none on Windows");
        window.Commands.Find(CommandId.RenameItem)!.Shortcut.Should().Be("F2");
        window.Commands.Find(CommandId.DeleteItem)!.Shortcut.Should().Be("Delete");
        window.Accelerators.Select(accelerator => accelerator.Id).Should().NotContain(
            [(int)CommandId.RenameItem, (int)CommandId.DeleteItem],
            "F2 and Delete stay the editor's own outside the explorer"
        );
        window.Commands.Find(CommandId.OpenSettingsFolder)!.Shortcut.Should().BeNull();
        window.Commands.Find(CommandId.OpenLogFolder)!.Shortcut.Should().BeNull();
        window.Commands.Find(CommandId.About)!.Shortcut.Should().BeNull();
    });

    [Fact]
    public Task MakesAnAcceleratorOfEveryShortcutButAChord() => WithWindow(window => {
        // A menu item's chord, such as Open Folder's "Ctrl+K Ctrl+O", which wxWidgets' menus would
        // read as Ctrl+O, Open's, ends in a no-break space (AppCommand.ChordEnd).
        // The explorer's F2 and Delete are the tree's own keys, never accelerators, which would take
        // them from the editor too.
        var onTheBar = window.Commands.Commands.Where(command => command.Menu != CommandMenu.Explorer);
        foreach (var command in onTheBar.Where(command => command.Shortcut is not null)) {
            var item = window.MenuBar!.FindItem((int)command.Id)!;
            var shown = item.Label[(item.Label.IndexOf('\t', StringComparison.Ordinal) + 1)..];
            Accelerator.TryParse(shown, (int)command.Id, out _).Should().Be(
                !command.IsChord,
                $"{command.Id}'s {command.Shortcut} is a chord, which the chord handler waits for, or a keystroke"
            );
        }
    });

    [Fact]
    public Task EnablesAndDisablesItemsAsTheirMenuOpensAndEnablesThemAllAgainWhenItCloses() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.Editor.Select(0..0);
        const int Edit = 1;

        MenuBarOpener.WithMenuOpen(window, Edit, _ => {
            ItemOf(window, CommandId.Cut).IsEnabled.Should().BeFalse("nothing is selected");
            ItemOf(window, CommandId.Copy).IsEnabled.Should().BeFalse("nothing is selected");
            ItemOf(window, CommandId.SelectAll).IsEnabled.Should().BeTrue("there is text to select");
        });

        ItemOf(window, CommandId.Cut).IsEnabled
            .Should().BeTrue("a disabled item's shortcut would do nothing once it could");
        ItemOf(window, CommandId.Copy).IsEnabled.Should().BeTrue();

        window.Editor.Select(0..5);
        MenuBarOpener.WithMenuOpen(window, Edit, _ => {
            ItemOf(window, CommandId.Cut).IsEnabled.Should().BeTrue("text is selected");
            ItemOf(window, CommandId.Copy).IsEnabled.Should().BeTrue("text is selected");
        });

        window.ShowText("", ".cs");
        MenuBarOpener.WithMenuOpen(
            window,
            Edit,
            _ => ItemOf(window, CommandId.SelectAll).IsEnabled.Should().BeFalse("there is no text")
        );
        ItemOf(window, CommandId.SelectAll).IsEnabled.Should().BeTrue();
    });

    // Read as a screen reader reads it, while the menu waits: the item says it's unavailable, though its
    // shortcut still says why.
    [Fact]
    public Task AnItemThatCantBeDoneReadsAsUnavailableInItsOpenMenu() => WithWindow(async window => {
        var reading = PopupMenuCloser.ReadAndPressWhenShown(KeyPresser.F10, TimeSpan.FromSeconds(5));
        MenuBarOpener.Open(window, 1);
        var (_, items) = (await reading)!.Value;

        var undo = items.Single(item => item.Name?.StartsWith("Undo", StringComparison.Ordinal) == true);
        var find = items.Single(item => item.Name?.StartsWith("Find...", StringComparison.Ordinal) == true);
        undo.IsEnabled.Should().BeFalse();
        find.IsEnabled.Should().BeTrue();
        ItemOf(window, CommandId.Undo).IsEnabled.Should().BeTrue("its shortcut must reach the command once the menu closed");
    });

    [Fact]
    public Task PutsSettingsOnTheFileMenuJustBeforeExit() => WithWindow(window => {
        var file = window.MenuBar!.Menus[0];
        var ids = file.Items.Where(item => !item.IsSeparator).Select(item => item.Id).ToList();

        ids.IndexOf((int)CommandId.Settings).Should().Be(ids.IndexOf((int)CommandId.Exit) - 1, "as VS Code has its settings");
        ItemOf(window, CommandId.Settings).Label.Should().Be("Settin&gs...\tCtrl+,");
        var items = file.Items.ToList();
        var settings = items.FindIndex(item => item.Id == (int)CommandId.Settings);
        items[settings - 1].IsSeparator.Should().BeTrue("Settings is a group of its own");
        items[settings + 1].IsSeparator.Should().BeTrue();
    });

    // Where Windows apps put Close, and VS Code its Close Window, beside Close Tab; Exit has no shortcut.
    [Fact]
    public Task PutsCloseWindowOnTheFileMenuAfterCloseTab() => WithWindow(window => {
        var file = window.MenuBar!.Menus[0];
        var items = file.Items.ToList();
        var closeTab = items.FindIndex(item => item.Id == (int)CommandId.CloseTab);

        items[closeTab + 1].Id.Should().Be((int)CommandId.CloseWindow);
        items[closeTab + 2].IsSeparator.Should().BeTrue("closing is a group of its own");
        ItemOf(window, CommandId.CloseWindow).Label.Should().Be("Close W&indow\tAlt+F4");
        ItemOf(window, CommandId.Exit).Label.Should().Be("E&xit");
    });

    [Fact]
    public Task GoesToALineFromTheGoMenu() => WithWindow(async window => {
        window.MenuBar!.Menus[3].Items.Where(item => !item.IsSeparator).Select(item => item.Id)
            .Should().Equal(
                (int)CommandId.GoToFile, (int)CommandId.GoToLine, (int)CommandId.NextSearchResult, (int)CommandId.PreviousSearchResult
            );
        ItemOf(window, CommandId.GoToFile).Label.Should().Be("Go to &File...\tCtrl+P");
        ItemOf(window, CommandId.GoToLine).Label.Should().Be("&Go to Line...\tCtrl+G");

        window.ShowText(Sample, ".cs");
        window.Editor.Select((LineStart(Sample, 2) + 4)..(LineStart(Sample, 2) + 6));
        // The dialog fills in the caret's line, 3; Enter takes it.
        var enter = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5), "Go to Line", null);

        window.ProcessCommand((int)CommandId.GoToLine).Should().BeTrue();

        (await enter).Should().BeTrue("the dialog was shown");
        window.Editor.SelectionStart.Should().Be(LineStart(Sample, 2));
        window.Editor.SelectionLength.Should().Be(0);
        window.Editor.Value.Should().Be(Sample);
        Window.FindFocus().Should().BeSameAs(window.Editor, "the editor has the focus back, and the screen reader reads its line");
    });

    [Fact]
    public Task UndoesRedoesAndDeletesFromTheEditMenu() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.Editor.Select(0..0);
        window.Editor.WriteText("x");

        window.ProcessCommand((int)CommandId.Undo).Should().BeTrue();
        window.Editor.Value.Should().Be(Sample);
        window.ProcessCommand((int)CommandId.Redo).Should().BeTrue();
        window.Editor.Value.Should().Be("x" + Sample);

        window.Editor.Select(0..1);
        window.ProcessCommand((int)CommandId.Delete).Should().BeTrue();
        window.Editor.Value.Should().Be(Sample);
        window.Editor.Select(0..0);
        window.ProcessCommand((int)CommandId.Delete).Should().BeTrue();
        window.Editor.Value.Should().Be(Sample, "with nothing selected, Delete does nothing");
    });

    [Fact]
    public Task RunsACommandFromItsMenuItemOnlyWhenItCanBeDone() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.Editor.Select(0..0);

        window.ProcessCommand((int)CommandId.Cut).Should().BeTrue();
        window.Editor.Value.Should().Be(Sample, "with nothing selected, Cut does nothing");

        window.ProcessCommand((int)CommandId.SelectAll).Should().BeTrue();
        window.Editor.SelectionStart.Should().Be(0);
        window.Editor.SelectionLength.Should().Be(Sample.Length);
    });

    // The one test that shows the window as the app does, with Show, which may make it active.
    [Fact]
    public Task FocusesTheEditorWhenShown() => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            window.Size = window.FromDip(WindowSize);
            window.ShowWithEditorFocused();
            await WaitForFocusOrSkip(window);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task OpensAFileWithItsNameLanguageEncodingAndLineEndings() => WithWindow(async window => {
        var path = WriteFile("sample.php", Encoding.UTF8.GetBytes("<?php\r\n// a comment\r\n$x = 1;\r\n"));

        await window.OpenAsync(path);

        window.Editor.Value.Should().Be("<?php\n// a comment\n$x = 1;\n");
        window.Editor.IsModified.Should().BeFalse();
        window.Editor.CanUndo.Should().BeFalse();
        window.Title.Should().Be($"sample.php - {App.Name}");
        AccessibilityInfo.Of(window).Name.Should().Be(window.Title);
        window.Page.DocumentName.Should().Be("sample.php");
        MsaaReader.Read(window.Editor.NativeHandle, ObjectId.Client)
            .Name.Should().Be("sample.php", "the editor is named after the file");
        StatusFields(window).Should().Equal("", "Line 1, column 1", "UTF-8", "CRLF", "PHP", "", "", "");
        var comment = window.Editor.Value.IndexOf("//", StringComparison.Ordinal);
        new TextColorizer(window.Editor).GetColor(comment).Should().Be(0x008000, "Light+ colors a PHP comment green");
    });

    public static TheoryData<string, byte[], string> Encodings() => new() {
        { "UTF-8 with BOM", [0xEF, 0xBB, 0xBF, .. "x = 1\n"u8], "LF" },
        { "UTF-16 LE", [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("x = 1\r\n")], "CRLF" },
        {
            "UTF-16 BE",
            [.. Encoding.BigEndianUnicode.Preamble, .. Encoding.BigEndianUnicode.GetBytes("x = 1\r")],
            "CR"
        },
    };

    [Theory]
    [MemberData(nameof(Encodings))]
    public Task ShowsTheFilesEncodingAndLineEndings(string encoding, byte[] bytes, string lineEnding) =>
        WithWindow(async window => {
            var path = WriteFile("sample.txt", bytes);

            await window.OpenAsync(path);

            window.Editor.Value.Should().Be("x = 1\n");
            window.GetStatusText(StatusBarField.Encoding).Should().Be(encoding);
            window.GetStatusText(StatusBarField.LineEnding).Should().Be(lineEnding);
            window.GetStatusText(StatusBarField.Language).Should().Be("Plain Text");
        });

    [Fact]
    public Task SaysWhyAFileDoesNotOpen() => WithWindow(async window => {
        List<string> errors = [];
        window.ShowError = errors.Add;
        window.ShowText(Sample, ".cs");

        await window.OpenAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "gone.cs"));

        errors.Should().ContainSingle().Which.Should().Be("Stilion couldn't open gone.cs: the file isn't there.");
        window.Editor.Value.Should().Be(Sample, "the document shown stays");
        window.Title.Should().Be($"Untitled 1 - {App.Name}");
        window.Tabs.Count.Should().Be(1, "no tab opens for a file that doesn't");
    });

    [Fact]
    public Task ShowsTheStatusOfAnUntitledDocument() => WithWindow(window => {
        StatusFields(window).Should().Equal("", "Line 1, column 1", "UTF-8", "LF", "Plain Text", "", "", "");
        window.Format.Should().Be(Document.UntitledFormat);
    });

    [Fact]
    public Task ShowsTheLanguageOfTheTextShown() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.GetStatusText(StatusBarField.Language).Should().Be("C#");

        window.ShowText(Sample, ".unknown");
        window.GetStatusText(StatusBarField.Language).Should().Be("Plain Text");
        var coloring = () => window.Coloring;
        coloring.Should().Throw<InvalidOperationException>("no grammar takes the file");
    });

    [Fact]
    public Task ChangeLanguageColorsTheDocumentAsTheLanguageChosenAndShowsIt() => WithWindow(window => {
        List<CodeLanguage?> asked = [];
        LanguageChoice? answer = null;
        window.ChooseLanguage = current => {
            asked.Add(current);
            return answer;
        };
        window.ShowText("fun main() {}\n", "notes.txt");
        window.Page.IsColored.Should().BeFalse();

        answer = new LanguageChoice(new GrammarCatalog().FindLanguageById("kotlin"));
        window.Commands.Run(CommandId.ChangeLanguage).Should().BeTrue();

        asked.Should().Equal([null], "plain text was selected at first");
        window.Page.Language!.Name.Should().Be("Kotlin");
        window.Page.IsColored.Should().BeTrue();
        window.GetStatusText(StatusBarField.Language).Should().Be("Kotlin");
        window.Editor.Value.Should().Be("fun main() {}\n");
        window.Editor.IsModified.Should().BeFalse("choosing a language changes no text");
        window.Editor.CanUndo.Should().BeFalse();

        // Canceled: the language stays.
        answer = null;
        window.Commands.Run(CommandId.ChangeLanguage).Should().BeTrue();

        asked[^1]!.Name.Should().Be("Kotlin");
        window.GetStatusText(StatusBarField.Language).Should().Be("Kotlin");

        answer = new LanguageChoice(null);
        window.Commands.Run(CommandId.ChangeLanguage).Should().BeTrue();

        window.Page.Language.Should().BeNull();
        window.Page.IsColored.Should().BeFalse();
        window.GetStatusText(StatusBarField.Language).Should().Be("Plain Text");
    });

    // A file still being read comes in the place of the empty page while the dialog is open.
    [Fact]
    public Task ALanguageChosenForAPageThatWentIsNoOthers() => WithWindow(window => {
        var page = window.Page;
        window.ChooseLanguage = _ => {
            window.Tabs.Replace(page, window.Tabs.CreatePage());
            return new LanguageChoice(new GrammarCatalog().FindLanguageById("kotlin"));
        };

        window.Commands.Run(CommandId.ChangeLanguage).Should().BeTrue();

        page.IsDisposed.Should().BeTrue();
        window.Page.Language.Should().BeNull();
        window.Page.Editor.HasFocus.Should().BeTrue();
    });

    // A large file, or a binary one opened anyway, is never colored.
    [Fact]
    public Task ChangeLanguageIsOffForALargeFile() => WithWindow(window => {
        var asked = false;
        window.ChooseLanguage = _ => {
            asked = true;
            return null;
        };
        window.Commands.Find(CommandId.ChangeLanguage)!.CanRun.Should().BeTrue();

        window.Page.Document.IsLargeFile = true;

        window.Commands.Run(CommandId.ChangeLanguage).Should().BeFalse();
        asked.Should().BeFalse();
    });

    [Fact]
    public Task UpdatesTheLineAndColumnWhenTheInsertionPointMoves() => WithWindow(async window => {
        // Far more lines than the view holds, which RichEdit lays out lazily.
        window.ShowText(SampleSources.Build(SampleLanguage.CSharp, 300), ".cs");
        window.GetStatusText(StatusBarField.Position).Should().Be("Line 1, column 1");

        window.Editor.InsertionPoint = LineStart(window.Editor.Value, 10);
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 11, column 1");

        window.Editor.WriteText("ab");
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 11, column 3");

        window.Editor.WriteText("\n");
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 12, column 1");

        window.Editor.InsertionPoint = window.Editor.LastPosition;
        await Gui.WaitUntil(
            () => window.GetStatusText(StatusBarField.Position).StartsWith("Line 301,", StringComparison.Ordinal)
        );
    });

    // RichEdit counts each wrapped piece of a line as a line; the status bar counts the file's lines.
    [Fact]
    public Task CountsAWrappedLineOnceInTheStatusBar() => WithWindow(async window => {
        var longLine = "// " + String.Join(" ", Enumerable.Range(0, 60).Select(word => $"word{word}"));
        window.ShowText(longLine + "\nint x = 1;\n", ".cs");
        window.Page.IsWordWrapped = true;
        InteropMethods.SendMessage(window.Editor.NativeHandle, RichEdit.EmGetLineCount, 0, 0)
            .Should().BeGreaterThan(3, "the first line wraps");

        window.Editor.InsertionPoint = 300;
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 1, column 301");

        window.Editor.InsertionPoint = longLine.Length + 5;
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 2, column 5");

        window.Editor.InsertionPoint = window.Editor.LastPosition;
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 3, column 1");
    });

    // A soft line break (VT) ends a line in RichEdit, not in the file: it's a character of its line.
    [Fact]
    public Task CountsASoftLineBreakAsACharacterOfItsLine() => WithWindow(async window => {
        window.ShowText("one\vtwo\nthree", ".cs");

        window.Editor.InsertionPoint = 5;
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 1, column 6");

        window.Editor.InsertionPoint = 10;
        await Gui.WaitUntil(() => window.GetStatusText(StatusBarField.Position) == "Line 2, column 3");
    });

    [Fact]
    public Task WordWrapWrapsTheCurrentTabSaysSoAndIsTheDefaultForNewTabs() => Gui.Run(() => {
        CapturingAnnouncer announcer = new();
        AppFolders folders = new(folder, folder);
        SettingsService settings = new(folders);
        var window = MainWindowBuilder.Build(announcer, folders, settings);
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            var first = window.Page;
            first.IsWordWrapped.Should().BeFalse("the setting is off by default");
            const int View = 2;

            window.ProcessCommand((int)CommandId.WordWrap).Should().BeTrue();

            first.IsWordWrapped.Should().BeTrue();
            announcer.Messages.Should().Equal("Word wrap on.");
            settings.Current.Editor.WordWrap.Should().BeTrue("the choice is the default for new tabs");
            new SettingsService(folders).Load().Editor.WordWrap.Should().BeTrue("the choice is saved");
            MenuBarOpener.WithMenuOpen(window, View, _ => ItemOf(window, CommandId.WordWrap).IsChecked.Should().BeTrue());

            var second = window.Tabs.AddUntitled();
            second.IsWordWrapped.Should().BeTrue("a new tab takes the setting");

            announcer.Clear();
            window.ProcessCommand((int)CommandId.WordWrap).Should().BeTrue();

            second.IsWordWrapped.Should().BeFalse();
            first.IsWordWrapped.Should().BeTrue("the other tabs stay as they are");
            announcer.Messages.Should().Equal("Word wrap off.");
            settings.Current.Editor.WordWrap.Should().BeFalse();
            MenuBarOpener.WithMenuOpen(window, View, _ => ItemOf(window, CommandId.WordWrap).IsChecked.Should().BeFalse());

            window.Tabs.Select(first);
            MenuBarOpener.WithMenuOpen(window, View, _ => ItemOf(window, CommandId.WordWrap).IsChecked.Should().BeTrue());
        } finally {
            window.Destroy();
        }
    });

    // Coloring the lines that come into view changes nothing the status bar shows, and a screen
    // reader may announce a change of it: it shows the insertion point's line and column, and the
    // file's, whatever was colored.
    [Fact]
    public Task LeavesTheStatusBarAloneWhileScrolling() => WithWindow(async window => {
        var text = SampleSources.Build(SampleLanguage.CSharp, 300);
        window.ShowText(text, ".cs");
        var applied = window.Coloring.AppliedRunCount;
        var lastLineLength = text.Length - (text.LastIndexOf('\n') + 1);

        // The insertion point goes to the end with the view: the window may become active at any
        // moment (it does when nothing else holds the foreground), and RichEdit then scrolls back to
        // the insertion point, as EM_SCROLLCARET does here. Left at the top, it took the view back
        // to lines colored already, and nothing came to color.
        window.Editor.InsertionPoint = window.Editor.LastPosition;
        window.Editor.ShowPosition(window.Editor.LastPosition);
        InteropMethods.SendMessage(window.Editor.NativeHandle, EmScrollCaret, 0, 0);
        await Gui.WaitUntil(() => window.Coloring.AppliedRunCount > applied);
        var idles = CountIdleEvents(window);
        await Gui.WaitUntil(() => idles() >= 2);

        window.Page.Viewport.LastVisibleLine.Should().Be(299);
        window.Editor.InsertionPoint
            .Should().Be(window.Editor.LastPosition, "coloring leaves the insertion point where it is");
        StatusFields(window).Should().Equal("", $"Line 300, column {lastLineLength + 1}", "UTF-8", "LF", "C#", "", "", "");
    });

    [Fact]
    public Task ShowsTheStatusBarToScreenReaders() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        var statusBar = window.StatusBar!;

        var info = AccessibilityInfo.Of(statusBar);
        info.Role.Should().Be(AccessibleRole.StatusBar, info.ToString());
        statusBar.FieldCount.Should().Be(Enum.GetValues<StatusBarField>().Length);
        MsaaReader.Read(statusBar.NativeHandle, ObjectId.Client).Role.Should().Be(MsaaReader.RoleStatusBar);
        MsaaReader.ReadChildren(statusBar.NativeHandle, ObjectId.Client)
            .Select(field => field.Name ?? "")
            .Should().Equal("", "Line 1, column 1", "UTF-8", "LF", "C#", "", "", "");
    });

    [Fact]
    public Task OpensTheSettingsAndLogFoldersInFileExplorer() {
        AppFolders folders = new(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        return WithWindow(window => {
            List<string> opened = [];
            window.OpenFolder = path => {
                opened.Add(path);
                return true;
            };

            window.ProcessCommand((int)CommandId.OpenSettingsFolder).Should().BeTrue();
            window.ProcessCommand((int)CommandId.OpenLogFolder).Should().BeTrue();

            opened.Should().Equal(
                Path.Combine(folder, "Roaming", App.ManufacturerNameShort, App.Name),
                Path.Combine(folder, "Local", App.ManufacturerNameShort, App.Name, "logs")
            );
            opened.Should().OnlyContain(path => Directory.Exists(path), "a folder is created before it's shown");
        }, folders);
    }

    [Fact]
    public Task SaysWhyAFolderToOpenCouldNotBeCreated() {
        AppFolders folders = new(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        // A file where the logs folder goes.
        var logs = folders.Logs;
        Directory.Delete(logs);
        File.WriteAllText(logs, "not a folder");
        return WithWindow(window => {
            List<string> errors = [];
            window.ShowError = errors.Add;
            window.OpenFolder = static path => throw new InvalidOperationException($"Opened {path}.");

            window.ProcessCommand((int)CommandId.OpenLogFolder).Should().BeTrue();

            errors.Should().Equal("Stilion couldn't create the folder. The log has the details.");
        }, folders);
    }

    [Fact]
    public Task SaysWhenWindowsCouldNotOpenAFolder() {
        AppFolders folders = new(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        return WithWindow(window => {
            List<string> errors = [];
            window.ShowError = errors.Add;
            window.OpenFolder = static _ => false;

            window.ProcessCommand((int)CommandId.OpenLogFolder).Should().BeTrue();

            errors.Should().ContainSingle().Which.Should().StartWith("Windows couldn't open the folder ");
        }, folders);
    }

    [Fact]
    public Task ShowsTheNameVersionAndLicenseInTheAboutBox() => WithWindow(window => {
        List<AboutDialogInfo> shown = [];
        window.ShowAboutBox = shown.Add;

        window.ProcessCommand((int)CommandId.About).Should().BeTrue();

        var info = shown.Should().ContainSingle().Subject;
        info.Name.Should().Be(App.Name);
        info.Version.Should().Be(AppVersion.Current).And.NotBeNullOrEmpty();
        info.Version.Should().NotContain("+", "the build metadata is left out");
        info.Description.Should().Contain("Apache License, Version 2.0");
        info.Copyright.Should().Contain("Oire Software");
        info.Icon.Should().BeNull("an icon would turn Windows' message box into wxWidgets' own dialog");
        window.Commands.Find(CommandId.About)!.Label.Should().Be("&About Stilion");
    });

    [Fact]
    public Task ExitClosesTheWindow() => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        window.ShowWithoutActivating();

        window.ProcessCommand((int)CommandId.Exit).Should().BeTrue();

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    // The app's one PrismAnnouncer first, then the window's live region only when prism has no
    // screen reader. Prism asks for a recording screen reader or its silent No Speech backend, never
    // JAWS, and the live region is a capturing stand-in, whose UI Automation notification a screen
    // reader running would speak.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AnnouncesThroughPrismFirstThenItsOwnLiveRegion(bool hasScreenReader) => Gui.Run(() => {
        using RecordingBackends backends = new();
        using PrismAnnouncer prism = new(
            prism => PrismAnnouncer.CreateInitialized(prism, hasScreenReader ? backends.ScreenReader : BackendId.NoSpeech),
            backends.Registry,
            logger: null
        );
        CapturingAnnouncer fallback = new();
        LiveRegion? region = null;
        var folders = TestFolders.ForRun();
        MainWindow window = new(folders, new SettingsService(folders), MainWindow.AnnouncerFor(prism, given => {
            region = given;
            return fallback;
        }), FakeAssociationRegistry.CreateService());
        try {
            window.Announcer.Should().BeOfType<CompositeAnnouncer>();
            region.Should().NotBeNull("the fallback is made of the window's own live region");

            window.Announcer.Announce("Test.", AnnouncementPriority.Low);

            if (hasScreenReader) {
                backends.Spoken.Select(speech => speech.Text).Should().Equal("Test.");
                fallback.Messages.Should().BeEmpty("never both: NVDA would read the live region's notification too");
            } else {
                backends.Spoken.Should().BeEmpty();
                fallback.Messages.Should().Equal("Test.");
            }
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task RejectsMissingArguments() => WithWindow(async window => {
        ((Action)(() => window.ShowText(null!, ".cs"))).Should().Throw<ArgumentNullException>();
        await ((Func<Task>)(() => window.OpenAsync(""))).Should().ThrowAsync<ArgumentException>();
    });

    /// <summary>
    /// Waits until the editor has the focus, or skips the test when showing the window didn't make
    /// it active, which the system decides: it may refuse an application in the background.
    /// </summary>
    private static async Task WaitForFocusOrSkip(MainWindow window) {
        try {
            // Well within the test's own time, so the test skips rather than timing out.
            await Gui.WaitUntil(() => window.IsActive, ActivationTimeout);
        } catch (TimeoutException) {
            Assert.Skip("The system did not make the test's window active.");
        }

        // The window's own focus, which it keeps when another application is in front; MSAA's
        // focused state follows the system's, which a test run can't count on.
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
    }
}
