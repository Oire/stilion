using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Search;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// The search page: View, Search (Ctrl+Shift+F), the names and roles a screen reader hears, in Tab's order; the keys of
/// its fields; the tree its results fill, whose texts and order these check, and what the session keeps. That filling
/// the tree is silent is <see cref="SearchResultsSilenceTests"/>'s.
/// </summary>
public sealed class SearchPaneTests {
    /// <summary>The session's state of a page with everything in it.</summary>
    private static readonly SearchState Typed = new() {
        Text = "red",
        MatchCase = true,
        WholeWord = true,
        RegularExpression = true,
        Include = "*.cs",
        Exclude = "docs/",
    };

    private static Task CtrlShiftF(SearchWindow search) => KeyPresser.PostWithControlAndShift(
        Window.FindFocus()!.NativeHandle,
        KeyPresser.F,
        () => search.Pane.QueryField is { HasFocus: true }
    );

    [Fact]
    public Task ItIsMadeOnlyAsItFirstShows() => SearchWindow.Run(async search => {
        search.Pane.IsBuilt.Should().BeFalse();
        search.Window.BottomPane.Current!.Name.Should().Be(NotificationsPane.PageName, "the panel's first page stays the first");

        await CtrlShiftF(search);

        search.Window.PanelSplitter.IsPaneShown.Should().BeTrue();
        search.Window.BottomPane.Current!.Name.Should().Be(SearchPane.PageName);
        search.Announcer.Messages.Should().BeEmpty("the screen reader names the field");
    });

    [Fact]
    public Task NamesEveryControlInTheOrderTabGoesThroughThem() => SearchWindow.Run(async search => {
        await CtrlShiftF(search);
        var pane = search.Pane;
        (Window Control, int Role, string Name)[] controls = [
            (pane.QueryField!, MsaaReader.RoleText, "Search for:"),
            (pane.MatchCaseBox!, MsaaReader.RoleCheckButton, "Match case"),
            (pane.WholeWordBox!, MsaaReader.RoleCheckButton, "Whole word"),
            (pane.RegularExpressionBox!, MsaaReader.RoleCheckButton, "Regular expression"),
            (pane.IncludeField!, MsaaReader.RoleText, "Files to include:"),
            (pane.ExcludeField!, MsaaReader.RoleText, "Files to exclude:"),
            (pane.SearchButton!, MsaaReader.RolePushButton, "Search"),
        ];

        foreach (var (control, role, name) in controls) {
            if (control != controls[0].Control) {
                await KeyPresser.Post(Window.FindFocus()!.NativeHandle, KeyPresser.Tab, () => control.HasFocus);
            }

            MsaaChecker.ShouldBe(control, role, name);
        }

        await KeyPresser.Post(pane.SearchButton!.NativeHandle, KeyPresser.Tab, () => search.Tree.HasFocus);
        var tree = AccessibilityInfo.Of(search.Tree);
        (tree.Role, tree.Name).Should().Be((AccessibleRole.Outline, "Results"));

        // What is shown says the same, each label just before its control.
        pane.Children.OfType<StaticText>().Select(static text => text.Label).Should().Equal(
            "&Search for:", String.Empty, "Files to &include:", "Files to exclu&de:", String.Empty, "Results"
        );
        search.Window.MenuBar!.FindItem((int)CommandId.Search)!.Label.Should().Be("Sear&ch\tCtrl+Shift+F");
    });

    [Fact]
    public Task CtrlShiftFSearchesForTheSelectionOnOneLine() => SearchWindow.Run(async search => {
        var editor = search.Window.Editor;
        search.Window.Page.SetText("var a = b;\nvar c;");
        editor.Select(4..9);

        await CtrlShiftF(search);
        search.Pane.QueryField!.Value.Should().Be("a = b");
        search.Pane.QueryField.SelectedText.Should().Be("a = b", "typing replaces it");

        // Neither none nor lines take the place of what is there.
        foreach (var selection in (Range[])[2..2, 4..14]) {
            search.Window.Tabs.FocusCurrent();
            editor.Select(selection);
            await CtrlShiftF(search);
            search.Pane.QueryField.Value.Should().Be("a = b");
            search.Pane.QueryField.SelectedText.Should().Be("a = b");
        }
    });

    [Fact]
    public Task ASelectionIsEscapedForARegularExpression() => SearchWindow.Run(async search => {
        search.Pane.State = Typed;
        search.Window.Page.SetText("a(b)");
        search.Window.Editor.Select(0..4);

        await CtrlShiftF(search);

        search.Pane.QueryField!.Value.Should().Be(@"a\(b\)");
    });

    // Going back to the field from the results, to change what was searched for.
    [Fact]
    public Task FromThePageItselfTheFieldKeepsItsText() => SearchWindow.Run(async search => {
        search.Open("red|blue");
        search.Window.Page.SetText("red");
        search.Window.Editor.Select(0..3);
        search.Tree.SetFocus();

        await CtrlShiftF(search);

        search.Pane.QueryField!.SelectedText.Should().Be("red|blue");
    });

    [Fact]
    public Task EnterSearchesFromEveryFieldButNotFromTheResults() => SearchWindow.Run(search => {
        search.Open(String.Empty);
        var asked = 0;
        search.Pane.SearchRequested += (_, _) => asked++;
        Window[] fields = [
            search.Pane.QueryField!, search.Pane.MatchCaseBox!, search.Pane.WholeWordBox!, search.Pane.RegularExpressionBox!,
            search.Pane.IncludeField!, search.Pane.ExcludeField!, search.Pane.SearchButton!,
        ];
        foreach (var field in fields) {
            field.SetFocus();
            search.Window.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeTrue();
        }

        asked.Should().Be(fields.Length);
        search.Pane.QueryField!.SetFocus();
        search.Window.HandleKey(KeyCode.NumpadEnter, KeyModifiers.None).Should().BeTrue();
        search.Window.HandleKey(KeyCode.Return, KeyModifiers.Shift).Should().BeFalse();
        ButtonClicker.Click(search.Pane, search.Pane.SearchButton!);
        asked.Should().Be(fields.Length + 2);

        search.Tree.SetFocus();
        search.Window.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeFalse("Enter there is the result's");
        search.Window.Tabs.FocusCurrent();
        search.Window.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeFalse();
        asked.Should().Be(fields.Length + 2);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EscapeInAFieldGoesBackToTheEditor() => SearchWindow.Run(async search => {
        await CtrlShiftF(search);

        await KeyPresser.Post(search.Pane.QueryField!.NativeHandle, KeyPresser.Escape, () => search.Window.Editor.HasFocus);

        search.Window.PanelSplitter.IsPaneShown.Should().BeTrue();
    });

    [Fact]
    public Task F6ComesToTheField() => SearchWindow.Run(async search => {
        search.Open();
        search.Window.Tabs.FocusCurrent();

        await KeyPresser.Post(search.Window.Editor.NativeHandle, KeyPresser.F6, () => search.Pane.QueryField!.HasFocus);
    });

    // The window's accelerators for these are the editor's: wxWidgets leaves most of them to a field that has the focus.
    // Ctrl+V is one it does, not tried here, since it would open the clipboard.
    [Theory]
    [InlineData('A')]
    [InlineData('C')]
    [InlineData('X')]
    [InlineData('Y')]
    [InlineData('Z')]
    public Task TheKeysThatEditAFieldLeaveTheEditorAlone(char key) => SearchWindow.Run(async search => {
        var editor = search.Window.Editor;
        editor.WriteText("typed");
        editor.Select(1..3);
        await CtrlShiftF(search);
        var field = search.Pane.QueryField!;
        // None selected, so the clipboard has nothing to do with it.
        field.ChangeValue(String.Empty);
        var reached = 0;
        editor.Copying += (_, _) => reached++;
        editor.Cutting += (_, _) => reached++;
        editor.Pasting += (_, _) => reached++;
        var isUp = false;
        field.KeyUp += (_, e) => {
            e.Skip();
            isUp = true;
        };

        await KeyPresser.PostWithControl(field.NativeHandle, key, () => isUp);

        reached.Should().Be(0);
        search.Window.Page.Text.Should().Be("typed");
        (editor.SelectionStart, editor.SelectionLength).Should().Be((1, 2));
        search.Announcer.Messages.Should().BeSubsetOf(["Nothing to undo.", "Nothing to redo."]);
    });

    // From the Edit menu, and from a shortcut wxWidgets doesn't leave to the field.
    [Fact]
    public Task EditsCommandsWorkOnTheFieldWithTheFocus() => SearchWindow.Run(async search => {
        var commands = search.Window.Commands;
        search.Window.Editor.WriteText("typed");
        await CtrlShiftF(search);
        var field = search.Pane.QueryField!;
        field.ChangeValue("abc");

        commands.Run(CommandId.SelectAll).Should().BeTrue();
        field.SelectedText.Should().Be("abc");
        commands.Run(CommandId.Delete).Should().BeTrue();
        field.Value.Should().BeEmpty();
        commands.Run(CommandId.Undo).Should().BeTrue();
        field.Value.Should().Be("abc");
        commands.Run(CommandId.Redo).Should().BeFalse("it would undo again");
        search.Window.Page.Text.Should().Be("typed");

        // Back in the editor they are its own again.
        search.Window.Tabs.FocusCurrent();
        commands.Run(CommandId.Undo).Should().BeTrue();
        search.Window.Page.Text.Should().BeEmpty();
        field.Value.Should().Be("abc");
    });

    // A result opened from the tree is the editor's selection: Ctrl+X in the tree would cut it, unseen.
    [Fact]
    public Task EditsCommandsLeaveTheEditorAloneFromWhatIsNoField() => SearchWindow.Run(async search => {
        CommandId[] ids = [
            CommandId.Undo, CommandId.Redo, CommandId.Cut, CommandId.Copy, CommandId.Paste, CommandId.Delete, CommandId.SelectAll,
        ];
        var commands = search.Window.Commands;
        var editor = search.Window.Editor;
        editor.WriteText("typed");
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);
        run.End(1, 1);
        await search.WaitForEnd();
        search.Window.Tabs.FocusCurrent();
        editor.Select(1..3);
        ids.Where(id => commands.Find(id)!.CanRun).Should().Contain([CommandId.Undo, CommandId.Cut, CommandId.Copy, CommandId.SelectAll]);

        Window[] controls = [search.Tree, search.Pane.MatchCaseBox!, search.Pane.SearchButton!];
        foreach (var control in controls) {
            control.SetFocus();
            control.HasFocus.Should().BeTrue();
            // Copy alone, of the result Windows selects as the tree takes the focus; the palette lists what can be done.
            CommandId[] expected = ReferenceEquals(control, search.Tree) ? [CommandId.Copy] : [];
            ids.Where(id => commands.Find(id)!.CanRun).Should().Equal(expected);
            commands.ListEnabled().Select(static command => command.Id).Intersect(ids).Should().Equal(expected);
        }

        // The shortcut itself.
        search.Tree.SetFocus();
        var isUp = false;
        search.Tree.KeyUp += (_, e) => {
            e.Skip();
            isUp = true;
        };
        await KeyPresser.PostWithControl(search.Tree.NativeHandle, 'A', () => isUp);
        (editor.SelectionStart, editor.SelectionLength).Should().Be((1, 2));
        search.Window.Page.Text.Should().Be("typed");
    });

    [Fact]
    public Task FilesAreRootsWithTheirCountAndTheirMatchesUnderThem() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find([
            new SearchFileResult(".gitignore", [new SearchMatch(".gitignore", 1, 1, 3, "red")]),
            new SearchFileResult(@"src\App\Program.cs", [
                new SearchMatch(@"src\App\Program.cs", 12, 9, 3, "        var red = 1;  "),
                new SearchMatch(@"src\App\Program.cs", 30, 1, 0, "  "),
            ]),
        ]);
        await search.WaitForFiles(2);

        // By path: what is in a folder comes before the files beside it.
        search.FileTexts.Should().Equal(@"Program.cs, src\App, 2 results", ".gitignore, 1 result");
        var program = search.Pane.Results.Files[0];
        search.Tree.IsExpanded(program.Item!.Value).Should().BeFalse();
        search.Tree.Expand(program.Item.Value);
        search.Tree.GetChildren(program.Item.Value).Select(search.Tree.GetItemText).Should().Equal(
            "var red = 1;, line 12, column 9",
            "Blank, line 30, column 1"
        );
        search.Tree.GetItemData(search.ItemOf(program.Matches[0])).Should().BeSameAs(program.Matches[0]);

        // The rest of a file comes later.
        run.Find(@"src\App\Program.cs", 1, line: 40);
        await Gui.WaitUntil(() => program.ShownMatches == 3);
        search.FileTexts.Should().Equal(@"Program.cs, src\App, 3 results", ".gitignore, 1 result");
        search.Tree.GetItemText(search.Tree.GetLastChild(program.Item.Value)!.Value).Should().Be("var x40 = red;, line 40, column 5");
        run.End(4, 2);
        await search.WaitForEnd();
    });

    // A mark for the eye would be in what the screen reader reads, and stop a typed letter from finding the file.
    [Fact]
    public Task NoItemHasADirectionMarkInHebrew() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");
        SearchResultNode file = new(@".github\.gitignore", ".gitignore", ".github");
        var match = file.Add(new SearchMatch(file.Path, 3, 1, 3, "red;"));

        SearchResultTree.TextOf(file).Should().StartWith(".gitignore, .github, ").And.NotContain("\u200E");
        SearchResultTree.TextOf(match).Should().StartWith("red;, ").And.NotContain("\u200E");
    });

    [Fact]
    public Task TheSessionKeepsTheFieldsWhetherThePageWasShownOrNot() => SearchWindow.Run(async search => {
        var tabs = new WindowState { Tabs = [new TabState { UntitledName = "Untitled 1" }], ActiveTab = 0 };
        await search.Window.RestoreAsync(tabs with { Search = Typed });
        search.Pane.IsBuilt.Should().BeFalse("the panel wasn't shown");
        search.Window.CaptureState(null, _ => null).Search.Should().Be(Typed);

        search.Window.Commands.Run(CommandId.Search);
        var pane = search.Pane;
        (pane.QueryField!.Value, pane.IncludeField!.Value, pane.ExcludeField!.Value).Should().Be(("red", "*.cs", "docs/"));
        new[] { pane.MatchCaseBox!, pane.WholeWordBox!, pane.RegularExpressionBox! }.Should().OnlyContain(static box => box.IsChecked);
        search.Window.CaptureState(null, _ => null).Search.Should().Be(Typed);

        pane.QueryField.ChangeValue("blue");
        pane.WholeWordBox!.IsChecked = false;
        search.Window.CaptureState(null, _ => null).Search.Should().Be(Typed with { Text = "blue", WholeWord = false });
    });

    [Fact]
    public Task APanelShownInTheSessionComesBackOnThePageWithItsFields() => SearchWindow.Run(async search => {
        await search.Window.RestoreAsync(new WindowState {
            BottomPaneVisible = true,
            BottomPanePage = SearchPane.PageName,
            Search = Typed,
            Tabs = [new TabState { UntitledName = "Untitled 1" }],
            ActiveTab = 0,
        });

        search.Pane.QueryField!.Value.Should().Be("red");
        Window.FindFocus().Should().BeSameAs(search.Window.Editor);
        search.Announcer.Messages.Should().BeEmpty();
    });

    // As fast as they can come, and more files than leave the tree at once.
    [Fact]
    public Task TheWindowTakesWorkWhileManyResultsComeAndGo() => SearchWindow.Run(async search => {
        const int perFile = 5;
        const int batches = 50;
        const int filesInBatch = 40;
        search.Open();
        var run = await search.PressEnter();
        for (var batch = 0; batch < batches; batch++) {
            var first = batch * filesInBatch;
            run.Find([
                .. Enumerable.Range(first, filesInBatch).Select(static file => $@"src\Folder\File{file}.cs").Select(static path =>
                    new SearchFileResult(path, [.. Enumerable.Range(1, perFile).Select(line => new SearchMatch(path, line, 1, 3, $"red {line}"))])),
            ]);
        }

        run.End(batches * filesInBatch * perFile, batches * filesInBatch);
        var filling = await LongestTurn(() => !search.Controller.IsRunning);
        search.Pane.Results.Files.Should().HaveCount(batches * filesInBatch).And.HaveCountGreaterThan(SearchResultTree.RemovedAtOnce);

        // What the next search finds doesn't wait for the old results to go: they do so with their tree, out of sight.
        var old = search.Tree;
        var next = await search.PressEnter();
        search.Tree.Should().NotBeSameAs(old);
        search.Tree.IsEmpty.Should().BeTrue();
        next.Find("new.cs", 1);
        next.End(1, 1);
        var emptying = await LongestTurn(() => !search.Controller.IsRunning && old.IsDisposed);

        search.FileTexts.Should().Equal("new.cs, 1 result");
        TestContext.Current.TestOutputHelper?.WriteLine(String.Create(
            CultureInfo.InvariantCulture,
            $"Longest turn: {filling.TotalMilliseconds:0} ms filling, {emptying.TotalMilliseconds:0} ms emptying."
        ));
        // A tenth of it here; CI's computers are slower.
        filling.Should().BeLessThan(TimeSpan.FromSeconds(1));
        emptying.Should().BeLessThan(TimeSpan.FromSeconds(1));
    });

    /// <summary>
    /// The longest the GUI thread worked while other work waited, until <paramref name="isDone"/>: not the time that passed,
    /// which has what the rest of the computer does in it.
    /// </summary>
    private static async Task<TimeSpan> LongestTurn(Func<bool> isDone) {
        var longest = TimeSpan.Zero;
        while (!isDone()) {
            var before = Gui.ReadProcessorTime();
            await Task.Delay(1);
            var taken = Gui.ReadProcessorTime() - before;
            longest = taken > longest ? taken : longest;
        }

        return longest;
    }
}
