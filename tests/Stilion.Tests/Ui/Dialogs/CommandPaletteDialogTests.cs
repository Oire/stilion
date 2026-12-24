using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Ui.Panes;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// The command palette in a main window: its names for screen readers, which commands it lists, how and in which order, and
/// that the one chosen runs as from its menu, from where the focus was, once the palette is gone.
/// </summary>
public sealed class CommandPaletteDialogTests: IDisposable {
    private readonly string top = Directory.CreateTempSubdirectory("stilion-palette-").FullName;

    public CommandPaletteDialogTests() {
        File.WriteAllText(Path.Combine(top, "a.txt"), "a\n");
        File.WriteAllText(Path.Combine(top, "b.txt"), "b\n");
    }

    public void Dispose() => Directory.Delete(top, recursive: true);

    /// <summary>Runs <paramref name="body"/> with a window shown in the background, the focus in its editor.</summary>
    private static Task WithWindow(Func<MainWindow, CapturingAnnouncer, Task> body, string? language = null) => Gui.Run(async () => {
        using var scope = language is null ? null : new InterfaceLanguageScope(language);
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, settings: new SettingsService(TestFolders.ForRun()));
        window.RecycleBin = new RecordingRecycleBin();
        window.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
        try {
            MainWindowBuilder.ShowInBackground(window);
            await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
            announcer.Clear();
            await body(window, announcer);
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }

            // Its watch goes with it, before the folder does.
            await Gui.WaitUntil(() => window.IsDisposed);
        }
    });

    /// <summary>
    /// Has the palette, whenever it opens, run <paramref name="use"/> while it waits for the user, and canceled unless that
    /// closed it.
    /// </summary>
    private static void OnPalette(MainWindow window, Action<CommandPaletteDialog> use) => window.ShowPaletteDialog = dialog => {
        dialog.Initializing += (_, _) => Application.Post(() => {
            var isChosen = false;
            dialog.ItemChosen += (_, _) => isChosen = true;
            try {
                use(dialog);
            } finally {
                if (!isChosen) {
                    dialog.EndModal(StandardId.Cancel);
                }
            }
        });
        return dialog.ShowModal();
    };

    /// <summary>Opens the palette from where the focus is, and runs <paramref name="use"/> in it.</summary>
    private static void Open(MainWindow window, Action<CommandPaletteDialog> use) {
        var shown = 0;
        OnPalette(window, dialog => {
            shown++;
            use(dialog);
        });
        window.Commands.Run(CommandId.CommandPalette).Should().BeTrue();
        shown.Should().Be(1);
    }

    /// <summary>The commands the palette lists from where the focus is.</summary>
    private static List<CommandId> Listed(MainWindow window) {
        List<CommandId> ids = [];
        Open(window, dialog => ids.AddRange(dialog.Rows.Select(static row => (CommandId)row.Tag!)));
        return ids;
    }

    /// <summary>Chooses the command <paramref name="id"/> in the list, and presses OK.</summary>
    private static void Choose(MainWindow window, CommandId id) => Open(window, dialog => {
        var index = dialog.Rows.Select(static row => (CommandId)row.Tag!).ToList().IndexOf(id);
        index.Should().BeGreaterThanOrEqualTo(0, $"{id} is listed");
        dialog.List.SelectedIndex = index;
        ButtonClicker.Click(dialog, dialog.OkButton);
    });

    private async Task<ExplorerNode> OpenFolderAndSelect(MainWindow window, string name) {
        await window.OpenFolderAsync(top);
        var node = window.Explorer.RootNode!.Children.Single(child => child.Name == name);
        window.Explorer.Tree.SelectItem(node.Item!.Value);
        window.Explorer.Tree.SetFocus();
        await Gui.WaitUntil(() => window.Explorer.Tree.HasFocus);
        return node;
    }

    [Fact]
    public Task NamesItsControlsAfterTheirLabels() => WithWindow((window, announcer) => {
        Open(window, dialog => {
            AccessibilityInfo.Of(dialog).Name.Should().Be("Command Palette");
            MsaaReader.Read(dialog.Filter.NativeHandle, ObjectId.Client).Name.Should().Be("Command:");
            var list = MsaaReader.Read(dialog.List.NativeHandle, ObjectId.Client);
            list.Name.Should().Be("Commands");
            list.Role.Should().Be(MsaaReader.RoleList);
            dialog.Filter.HasFocus.Should().BeTrue();
        });

        announcer.Messages.Should().BeEmpty();
        return Task.CompletedTask;
    });

    /// <summary>
    /// Notes in <paramref name="menus"/> where each item of <paramref name="menu"/> is, by its id: the menu's name, as
    /// <paramref name="name"/> gives it, then each submenu's down to it.
    /// </summary>
    private static void NoteMenus(Menu menu, string name, Dictionary<int, string> menus) {
        foreach (var item in menu.Items.Where(static item => !item.IsSeparator)) {
            if (item.SubMenu is { } submenu) {
                NoteMenus(submenu, $"{name}: {item.Label}", menus);
            } else {
                menus[item.Id] = name;
            }
        }
    }

    [Fact]
    public Task ListsEveryCommandEnabledWithItsMenusAndItsShortcut() => WithWindow((window, _) => {
        window.ShowText("some text", ".txt");
        window.Editor.WriteText("x");
        var bar = window.MenuBar!;
        Dictionary<int, string> menus = [];
        for (var i = 0; i < bar.Menus.Count; i++) {
            NoteMenus(bar.Menus[i], bar.GetMenuLabel(i), menus);
        }

        List<string> expected = [];
        List<string> disabled = [];
        foreach (var command in window.Commands.Commands.Where(command => command.Menu != CommandMenu.Explorer)) {
            var text = $"{menus[(int)command.Id]}: {command.Label}"
                .Replace("&", "", StringComparison.Ordinal)
                .Replace("...", "", StringComparison.Ordinal);
            (command.CanRun ? expected : disabled).Add(command.Shortcut is null ? text : $"{text}, {command.Shortcut}");
        }

        expected.Remove("View: Command Palette, Ctrl+Shift+P").Should().BeTrue();
        expected.Should().Contain(["File: Save As, Ctrl+Shift+S", "File: Save All, Ctrl+K S", "File: Exit", "Edit: Select All, Ctrl+A"]);
        expected.Should().Contain(["File: Line Endings: LF (Linux and macOS)", "View: Theme: Follow Windows", "View: Theme: Import Theme"]);
        disabled.Should().Contain(["Edit: Cut, Ctrl+X", "Edit: Redo, Ctrl+Y", "Window: Next Tab, Ctrl+Tab", "Go: Next Search Result, F4"]);

        Open(window, dialog => {
            dialog.List.Items.Should().BeEquivalentTo(expected);
            dialog.List.Items.Should().NotContain(disabled);
            dialog.List.Items[0].Should().Be("File: New, Ctrl+N", "they come as the menus have them");
        });

        window.Editor.Select(0..4);
        Listed(window).Should().Contain([CommandId.Cut, CommandId.Copy]);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("fr", "Fichier\u00A0: Enregistrer sous, Ctrl+Maj+S", "Fichier\u00A0: Quitter", "Fichier\u00A0: Fins de ligne\u00A0: LF (Linux et macOS)")]
    [InlineData("de", "Datei: Speichern unter, Strg+Umschalt+S", "Datei: Beenden", "Ansicht: Design: Design importieren")]
    [InlineData("he", "קובץ: סוף שורה: LF (Linux ו-macOS)", "קובץ: סוף שורה: CRLF (של Windows)")]
    public Task ReadsInTheInterfaceLanguage(string language, params string[] expected) => WithWindow((window, _) => {
        window.ShowText("text", ".txt");
        Open(window, dialog => dialog.List.Items.Should().Contain(expected));
        return Task.CompletedTask;
    }, language);

    [Fact]
    public Task InHebrewTheShortcutKeepsItsPunctuationAndTheFilterHasNoMark() => WithWindow((window, _) => {
        Open(window, dialog => {
            dialog.List.Items.Single(static text => text.Contains("Ctrl+,", StringComparison.Ordinal))
                .Should().EndWith(", Ctrl+,\u200E");
            dialog.Rows.Should().OnlyContain(static row => !row.SearchedText.Contains('\u200E'));
        });
        return Task.CompletedTask;
    }, "he");

    [Fact]
    public Task TheNameOfASubmenuFindsItsCommands() => WithWindow((window, _) => {
        window.ShowText("text", ".txt");
        Open(window, static dialog => {
            dialog.Filter.Value = "line endings";
            dialog.List.Items.Should().BeEquivalentTo([
                "File: Line Endings: LF (Linux and macOS)",
                "File: Line Endings: CRLF (Windows)",
                "File: Line Endings: CR (classic Mac OS)",
            ]);
        });
        return Task.CompletedTask;
    });

    [Fact]
    public Task AFewLettersFindTheCommandWhichRunsAsFromItsMenu() => WithWindow((window, announcer) => {
        window.Page.IsWordWrapped.Should().BeFalse();
        Open(window, static dialog => {
            dialog.Filter.Value = "wrap";
            dialog.List.Items.Should().Equal("View: Word Wrap, Alt+Z");
            ButtonClicker.Click(dialog, dialog.OkButton);
        });

        window.Page.IsWordWrapped.Should().BeTrue();
        announcer.Messages.Should().Equal("Word wrap on.");
        window.Editor.HasFocus.Should().BeTrue();

        window.ProcessCommand((int)CommandId.WordWrap).Should().BeTrue();
        window.Page.IsWordWrapped.Should().BeFalse("its menu item does the same");
        announcer.Messages.Should().Equal("Word wrap on.", "Word wrap off.");
        return Task.CompletedTask;
    });

    [Fact]
    public Task CanceledItRunsNothingAndTheFocusGoesBack() => WithWindow(async (window, announcer) => {
        window.Commands.Run(CommandId.Search);
        var field = window.SearchPane.QueryField!;
        field.ChangeValue("some words");
        field.Select(2..4);
        await Gui.WaitUntil(() => field.HasFocus);

        // The shortcut itself, wherever the focus is.
        var closing = DialogCloser.PressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5), "Command Palette", null);
        var shown = 0;
        window.ShowPaletteDialog = dialog => {
            KeyPresser.ReleaseAll();
            shown++;
            return dialog.ShowModal();
        };
        await KeyPresser.PostWithControlAndShift(field.NativeHandle, 'P', () => shown == 1);

        (await closing).Should().BeTrue();
        await Gui.WaitUntil(() => field.HasFocus);
        shown.Should().Be(1);
        (field.Value, field.SelectionStart, field.SelectionLength).Should().Be(("some words", 2, 2));
        announcer.Messages.Should().BeEmpty();
        Listed(window)[0].Should().Be(CommandId.New, "nothing was used");
    });

    // Edit's commands work on the field with the focus: the palette's own has it while it's open.
    [Fact]
    public Task EditsCommandsWorkOnWhatHadTheFocus() => WithWindow(async (window, _) => {
        window.ShowText("editor", ".txt");
        window.Commands.Run(CommandId.Search);
        var field = window.SearchPane.QueryField!;
        field.ChangeValue("some words");
        field.Select(0..5);
        await Gui.WaitUntil(() => field.HasFocus);

        Choose(window, CommandId.Delete);
        field.Value.Should().Be("words");
        field.HasFocus.Should().BeTrue();
        window.Editor.Value.Should().Be("editor");
        Listed(window).Should().NotContain(CommandId.Delete, "nothing is selected any more");

        window.Editor.Select(0..4);
        window.Editor.SetFocus();
        Choose(window, CommandId.Delete);
        window.Editor.Value.Should().Be("or");
        field.Value.Should().Be("words");
    });

    [Fact]
    public Task TheExplorersCommandsAreListedFromTheExplorerAlone() => WithWindow(async (window, _) => {
        var node = await OpenFolderAndSelect(window, "a.txt");
        Open(window, static dialog => dialog.List.Items.Should().Contain(
            ["Explorer: Rename, F2", "Explorer: Delete, Delete", "Explorer: New File", "View: Explorer, Ctrl+Shift+E"]
        ));

        window.Tabs.FocusCurrent();
        window.Explorer.SelectedNode.Should().Be(node);
        Listed(window).Should().NotContain([CommandId.RenameItem, CommandId.DeleteItem, CommandId.NewFile]);

        window.Explorer.Tree.SetFocus();
        Choose(window, CommandId.RenameItem);
        await Gui.WaitUntil(() => window.Explorer.Tree.EditControl is not null);
    });

    [Fact]
    public Task ACommandStartsFromThePaneTheFocusWasIn() => WithWindow(async (window, announcer) => {
        await OpenFolderAndSelect(window, "a.txt");
        announcer.Clear();

        Choose(window, CommandId.Explorer);

        window.Splitter.IsPaneShown.Should().BeFalse("from the explorer itself, it hides it");
        announcer.Messages.Should().Equal("The explorer is hidden.");
        await Gui.WaitUntil(() => window.Tabs.Current is null || window.Editor.HasFocus);
    });

    // The rename field goes as the palette opens, so what is listed is what can be done from the tree.
    [Fact]
    public Task FromTheRenameFieldTheTreeIsWhereItWas() => WithWindow(async (window, _) => {
        var node = await OpenFolderAndSelect(window, "a.txt");
        window.Explorer.BeginRename(node);
        await Gui.WaitUntil(() => window.Explorer.Tree.EditControl is { HasFocus: true });

        var listed = Listed(window);

        listed.Should().Contain(CommandId.RenameItem);
        listed.Should().NotContain([CommandId.Copy, CommandId.Cut], "the name selected in the field isn't there any more");
        await Gui.WaitUntil(() => window.Explorer.Tree.HasFocus);
        File.Exists(node.Path).Should().BeTrue();
    });

    [Fact]
    public Task ADialogOpensOnceThePaletteIsGoneAndTheFocusIsBack() => WithWindow((window, _) => {
        CommandPaletteDialog? palette = null;
        var isShown = false;
        window.ChooseFolder = () => {
            isShown = true;
            palette!.IsShown.Should().BeFalse();
            window.CanShowDialog.Should().BeTrue("the palette no longer disables the window");
            window.Editor.HasFocus.Should().BeTrue();
            return null;
        };

        Open(window, dialog => {
            palette = dialog;
            dialog.Filter.Value = "open folder";
            dialog.Chosen.Should().Be(CommandId.OpenFolder);
            ButtonClicker.Click(dialog, dialog.OkButton);
        });

        isShown.Should().BeTrue();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(nameof(CommandId.CloseWindow))]
    [InlineData(nameof(CommandId.Exit))]
    public Task ACommandThatClosesTheWindowRunsSafely(string id) => WithWindow(async (window, _) => {
        Choose(window, Enum.Parse<CommandId>(id));

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    [Fact]
    public Task ACommandThatCantBeDoneAnyMoreSaysWhy() => WithWindow((window, announcer) => {
        window.PanelSplitter.ShowPane();
        window.ShowPaletteDialog = dialog => {
            dialog.Filter.Value = "taller";
            dialog.Chosen.Should().Be(CommandId.TallerPanel);
            window.PanelSplitter.HidePane();
            return StandardId.Ok;
        };

        window.Commands.Run(CommandId.CommandPalette);

        announcer.Messages.Should().Equal("The panel is hidden.");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCommandsUsedLastComeFirstUntilAFilterIsTyped() => WithWindow((window, _) => {
        var before = Listed(window);
        Choose(window, CommandId.WordWrap);
        Choose(window, CommandId.Panel);
        Choose(window, CommandId.WordWrap);
        window.Commands.Run(CommandId.SelectAll);

        CommandId[] used = [CommandId.WordWrap, CommandId.Panel];
        var after = Listed(window);
        after.Take(2).Should().Equal(used, "what a menu or a shortcut runs doesn't count");
        after.Skip(2).Where(before.Contains).Should().Equal(before.Except(used).Where(after.Contains));

        Open(window, static dialog => {
            dialog.Filter.Value = "file new";
            dialog.Chosen.Should().Be(CommandId.New);
        });
        return Task.CompletedTask;
    });
}
