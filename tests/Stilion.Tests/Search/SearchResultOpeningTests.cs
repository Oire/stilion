using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Search;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;
using UiMethods = Oire.Stilion.Tests.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// Opening what a search found: Enter in the tree, and Next and Previous Search Result (F4, Shift+F4) from anywhere in
/// the window; where the match is selected, what is said, and what happens when its file changed, went or takes its time.
/// That the tree stays silent is <see cref="Accessibility.SearchResultsSilenceTests"/>'.
/// </summary>
public sealed class SearchResultOpeningTests {
    private const string First = "Wrapped to the first result.";
    private const string Last = "Wrapped to the last result.";
    private const string SecondLine = "Line 2: red and red";
    private const string None = "No search results.";
    private const string Note = "Unsaved changes may have moved results.";

    /// <summary>The files searched, by name.</summary>
    private static readonly Dictionary<string, string> Files = new() {
        [@"src\a.cs"] = "one\n  red and red\n",
        ["b.cs"] = "red\n",
        ["c.cs"] = "// none\n// none\nvar red = 1;\n",
    };

    /// <summary>What the search finds in <see cref="Files"/>, in the tree's order.</summary>
    private static readonly SearchFileResult[] Found = [
        new(@"src\a.cs", [
            new SearchMatch(@"src\a.cs", 2, 3, 3, "  red and red"), new SearchMatch(@"src\a.cs", 2, 11, 3, "  red and red"),
        ]),
        new("b.cs", [new SearchMatch("b.cs", 1, 1, 3, "red")]),
        new("c.cs", [new SearchMatch("c.cs", 3, 5, 3, "var red = 1;")]),
    ];

    /// <summary>Runs <paramref name="body"/> with a window whose search page searches a folder of <paramref name="files"/>.</summary>
    private static async Task WithFolder(IReadOnlyDictionary<string, string> files, Func<SearchWindow, Task> body) {
        var folder = Directory.CreateTempSubdirectory("stilion-results-").FullName;
        try {
            foreach (var (name, text) in files) {
                var path = Path.Combine(folder, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, text);
            }

            await SearchWindow.Run(body, folder: folder);
        } finally {
            FolderDeleter.Delete(folder);
        }
    }

    /// <summary>Runs <paramref name="body"/> once a search has found <see cref="Found"/>, the focus in the editor.</summary>
    private static Task WithResults(Func<SearchWindow, Task> body) => WithFolder(Files, async search => {
        await Search(search, Found);
        await body(search);
    });

    private static async Task Search(SearchWindow search, SearchFileResult[] found) {
        search.Open();
        var run = await search.PressEnter();
        run.Find(found);
        run.End(found.Sum(static file => file.Matches.Count), found.Length);
        await search.WaitForEnd();
        search.Window.Tabs.FocusCurrent();
        search.Announcer.Clear();
    }

    /// <summary>The current file, what is selected in it, and where.</summary>
    private static (string Name, string Text, int Start) Shown(SearchWindow search) {
        var page = search.Window.Page;
        var (start, length) = (page.Editor.SelectionStart, page.Editor.SelectionLength);
        return (page.DocumentName, page.GetText(start, length), start);
    }

    private static Task Next(SearchWindow search) => search.Controller.GoAsync(forward: true);

    private static Task Previous(SearchWindow search) => search.Controller.GoAsync(forward: false);

    [Fact]
    public Task EnterOnAMatchOpensItsFileWithTheMatchSelected() => WithResults(async search => {
        var match = search.Pane.Results.Files[2].Matches[0];
        search.Tree.SetFocus();
        search.Tree.SelectItem(search.ItemOf(match));
        search.Window.Tabs.Count.Should().Be(1);

        await KeyPresser.Post(search.Tree.NativeHandle, KeyPresser.Return, () => search.Window.Editor.SelectionLength > 0);

        Shown(search).Should().Be(("c.cs", "red", Files["c.cs"].IndexOf("red", StringComparison.Ordinal)));
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected.Should().BeSameAs(match);
        search.Announcer.Messages.Should().BeEmpty("the screen reader reads the selection by itself");
        search.Window.Tabs.Count.Should().Be(1, "it takes the place of the blank tab");

        // In the file open already, wherever the caret was.
        search.Window.Editor.Select(0..0);
        search.Tree.SetFocus();
        await KeyPresser.Post(search.Tree.NativeHandle, KeyPresser.Return, () => search.Window.Editor.SelectionLength > 0);
        Shown(search).Text.Should().Be("red");
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Window.Tabs.Count.Should().Be(1);
    });

    [Fact]
    public Task EnterOnAFileExpandsAndCollapsesIt() => WithResults(async search => {
        var item = search.Pane.Results.Files[0].Item!.Value;
        search.Tree.SetFocus();
        search.Tree.SelectItem(item);

        await KeyPresser.Post(search.Tree.NativeHandle, KeyPresser.Return, () => search.Tree.IsExpanded(item));
        await KeyPresser.Post(search.Tree.NativeHandle, KeyPresser.Return, () => !search.Tree.IsExpanded(item));

        search.Tree.HasFocus.Should().BeTrue();
        search.Window.Page.Document.Path.Should().BeNull("nothing opened");
    });

    [Fact]
    public Task ADoubleClickDoesTheSame() => WithResults(async search => {
        var file = search.Pane.Results.Files[0];
        var item = file.Item!.Value;
        search.Tree.SetFocus();

        // Once: Windows' own double click, which does it too, would undo it.
        DoubleClick(search, item);
        search.Tree.IsExpanded(item).Should().BeTrue();
        DoubleClick(search, item);
        search.Tree.IsExpanded(item).Should().BeFalse();

        search.Tree.Expand(item);
        DoubleClick(search, search.ItemOf(file.Matches[1]));
        await Gui.WaitUntil(() => search.Window.Editor.SelectionLength > 0);
        Shown(search).Should().Be(("a.cs", "red", 14));
        search.Window.Editor.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task SelectingAMatchOpensNothing() => WithResults(async search => {
        search.Tree.SetFocus();
        search.Tree.SelectItem(search.ItemOf(search.Pane.Results.Files[1].Matches[0]));

        await Task.Delay(100);

        search.Tree.HasFocus.Should().BeTrue();
        search.Window.Page.Document.Path.Should().BeNull();
    });

    /// <summary>
    /// Runs <paramref name="body"/> once a search has found 2,500 results in a.cs, a line each, and one in b.cs, the focus in
    /// the editor.
    /// </summary>
    private static Task WithLongFile(Func<SearchWindow, SearchResultNode, Task> body) => WithFolder(
        new Dictionary<string, string> { ["a.cs"] = String.Concat(Enumerable.Repeat("red\n", 2_500)), ["b.cs"] = "red\n" },
        async search => {
            await Search(search, [
                new("a.cs", [.. Enumerable.Range(1, 2_500).Select(static line => new SearchMatch("a.cs", line, 1, 3, "red"))]),
                new("b.cs", [new SearchMatch("b.cs", 1, 1, 3, "red")]),
            ]);
            await body(search, search.Pane.Results.Files[0]);
        }
    );

    private static Task Settle(SearchWindow search) => Gui.WaitUntil(() => search.Pane.Results.IsSettled);

    private static List<string> TextsIn(SearchWindow search, SearchResultNode file) =>
        [.. search.Tree.GetChildren(file.Item!.Value).Select(search.Tree.GetItemText)];

    private static IEnumerable<string> Reds(params IEnumerable<int> lines) => lines.Select(static line => $"red, line {line}, column 1");

    // A file shows a thousand of them. One gone to past those has its item alone, in its place, and the item for the rest
    // stays last.
    [Fact]
    public Task F4GoesPastWhatTheFileShowsAndTheTreeHasThatResult() => WithLongFile(async (search, file) => {
        // From before the first result, wrapping to the second file, then back into the first at its end.
        await Previous(search);
        await Previous(search);
        Shown(search).Should().Be(("a.cs", "red", 2_499 * 4));
        await Previous(search);
        await Settle(search);
        Shown(search).Start.Should().Be(2_498 * 4);

        search.Tree.SetFocus();

        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[2_498]);
        search.Tree.Selection.Should().Be(file.Matches[2_498].Item);
        search.Tree.IsVisible(file.Matches[2_498].Item!.Value).Should().BeTrue();
        TextsIn(search, file).Should().Equal([
            .. Reds(Enumerable.Range(1, 1_000)), .. Reds(2_499, 2_500), "Show 1,000 more results, 1,498 left",
        ]);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.UpArrow);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[999]);

        // The next thousand go between them, and then only what is left.
        search.Tree.SelectItem(file.Rest!.Item!.Value);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.Return);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[1_000]);
        await Settle(search);
        TextsIn(search, file).Should().Equal([
            .. Reds(Enumerable.Range(1, 2_000)), .. Reds(2_499, 2_500), "Show 498 more results",
        ]);
        search.Tree.SelectItem(file.Rest.Item!.Value);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.Return);
        await Settle(search);
        TextsIn(search, file).Should().Equal(Reds(Enumerable.Range(1, 2_500)));
    });

    // The item for the rest comes just before the first result it hides, as a file does before its own.
    [Theory]
    [InlineData(true, 1_000)]
    [InlineData(false, 999)]
    public Task FromTheItemForTheRestF4GoesToTheResultBesideIt(bool forward, int match) => WithLongFile(async (search, file) => {
        search.Tree.SetFocus();
        search.Tree.Expand(file.Item!.Value);
        await Settle(search);
        search.Tree.SelectItem(file.Rest!.Item!.Value);

        await search.Controller.GoAsync(forward);

        Shown(search).Start.Should().Be(match * 4);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[match]);
        await Settle(search);
        TextsIn(search, file)[^1].Should().Be(forward ? "Show 1,000 more results, 1,499 left" : "Show 1,000 more results, 1,500 left");
    });

    // With nothing left to show, it goes once the user isn't on it, and they are never on a neighbor of it.
    [Fact]
    public Task TheItemForTheRestGoesOnceTheUserLeavesItWithNothingLeft() => WithFolder(Files, async search => {
        await Search(search, [new("b.cs", [.. Enumerable.Range(1, 1_001).Select(static line => new SearchMatch("b.cs", line, 1, 3, "red"))])]);
        var file = search.Pane.Results.Files[0];
        search.Tree.SetFocus();
        search.Tree.Expand(file.Item!.Value);
        await Settle(search);
        search.Tree.SelectItem(file.Rest!.Item!.Value);

        await Next(search);
        await Settle(search);

        search.Tree.Selection.Should().Be(file.Rest.Item).And.NotBeNull();
        search.Tree.SetFocus();
        search.Tree.Selection.Should().Be(file.Matches[1_000].Item);
        await Gui.WaitUntil(() => file.Rest.Item is null);
        search.Tree.Selection.Should().Be(file.Matches[1_000].Item);
        TextsIn(search, file).Should().Equal(Reds(Enumerable.Range(1, 1_001)));
    });

    [Fact]
    public Task ADoubleClickOnTheItemForTheRestShowsMore() => WithLongFile(async (search, file) => {
        search.Tree.SetFocus();
        search.Tree.Expand(file.Item!.Value);
        await Settle(search);
        search.Tree.SelectItem(file.Rest!.Item!.Value);

        DoubleClick(search, file.Rest.Item.Value);

        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[1_000]);
        search.Tree.HasFocus.Should().BeTrue();
        await Settle(search);
        TextsIn(search, file).Should().Equal([.. Reds(Enumerable.Range(1, 2_000)), "Show 500 more results"]);
        search.Window.Page.Document.Path.Should().BeNull("nothing opened");
    });

    [Fact]
    public Task F4WalksTheResultsAndWraps() => WithResults(async search => {
        var editor = () => search.Window.Editor;
        (string Name, int Start)[] places = [("a.cs", 6), ("a.cs", 14), ("b.cs", 0), ("c.cs", 20)];

        foreach (var place in places) {
            await KeyPresser.Post(editor().NativeHandle, KeyPresser.F4, () => IsAt(place));
            search.Pane.Results.Selected!.Match.Should().NotBeNull();
        }

        search.Announcer.Clear();

        await KeyPresser.Post(editor().NativeHandle, KeyPresser.F4, () => IsAt(places[0]));
        search.Announcer.Messages.Should().Equal(First);
        search.Window.GetStatusText(StatusBarField.Message).Should().Be(First);
        search.Announcer.Clear();

        foreach (var place in places.Reverse()) {
            await KeyPresser.PostWithShift(editor().NativeHandle, KeyPresser.F4, () => IsAt(place));
            search.Window.GetStatusText(StatusBarField.Message).Should().Be(place == places[^1] ? Last : String.Empty);
        }

        // The last one is in another tab, and so are the ones before it, but for the first two, in one file.
        search.Announcer.Messages.Should().Equal(Last, SecondLine);
        search.Window.Tabs.Count.Should().Be(3);

        bool IsAt((string Name, int Start) place) =>
            Shown(search) == (place.Name, "red", place.Start)
            && editor().HasFocus
            && search.Pane.Results.Selected is { Match: not null } selected
            && selected.Name == place.Name;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ItWorksFromTheFieldAndFromTheTree(bool isInTree) => WithResults(async search => {
        Window from = isInTree ? search.Tree : search.Pane.QueryField!;
        from.SetFocus();

        await KeyPresser.Post(from.NativeHandle, KeyPresser.F4, () => Shown(search).Text == "red");

        search.Window.Editor.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task ItWorksWithThePanelHiddenWhichStaysSo() => WithResults(async search => {
        search.Window.Commands.Run(CommandId.Panel);

        await Next(search);

        Shown(search).Should().Be(("a.cs", "red", 6));
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Window.PanelSplitter.IsPaneShown.Should().BeFalse();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task WithNoResultsItSaysSo(bool forward) => SearchWindow.Run(async search => {
        search.Window.Commands.Run(forward ? CommandId.NextSearchResult : CommandId.PreviousSearchResult).Should().BeFalse("the page was never shown");
        search.Announcer.Messages.Should().Equal(None);

        search.Announcer.Clear();
        await Search(search, []);
        var editor = search.Window.Editor;
        await (forward
            ? KeyPresser.Post(editor.NativeHandle, KeyPresser.F4, () => search.Announcer.Messages.Count > 0)
            : KeyPresser.PostWithShift(editor.NativeHandle, KeyPresser.F4, () => search.Announcer.Messages.Count > 0));
        search.Announcer.Messages.Should().Equal(None);
    });

    // As Find Next does: only the selection changes, which a screen reader may leave unread.
    [Fact]
    public Task InTheEditorThatHasTheFocusTheLineIsSaidAsFindNextSaysIt() => WithResults(async search => {
        await Next(search);
        search.Announcer.Announced.Should().Equal([(SecondLine, AnnouncementPriority.Medium)], "the blank tab took the file");
        search.Announcer.Clear();
        await Next(search);
        search.Announcer.Messages.Should().Equal(SecondLine);
        search.Announcer.Clear();
        await Previous(search);
        search.Announcer.Messages.Should().Equal(SecondLine);

        // Find Next's own words, and its own switch.
        search.Announcer.Clear();
        search.Window.FindReplace.ShowFind();
        search.Window.FindReplace.Dialog!.FindField.ChangeValue("red");
        search.Window.FindReplace.Dialog.Hide();
        search.Window.Tabs.FocusCurrent();
        search.Window.FindReplace.FindNext();
        search.Announcer.Messages.Should().Equal(SecondLine);
        search.Announcer.Clear();
        search.Window.FindReplace.IsMatchAnnouncedFromEditor = false;
        await Next(search);
        Shown(search).Should().Be(("a.cs", "red", 14));
        search.Announcer.Messages.Should().BeEmpty();
    });

    // The screen reader reads the editor the focus comes to.
    [Fact]
    public Task InAnotherTabOrFromAnotherPaneTheLineIsntSaid() => WithResults(async search => {
        await Next(search);
        await Next(search);
        search.Announcer.Clear();
        await Next(search);
        Shown(search).Name.Should().Be("b.cs");
        search.Announcer.Messages.Should().BeEmpty("it's in another tab");

        await Previous(search);
        search.Announcer.Clear();
        foreach (var from in (Window[])[search.Tree, search.Pane.QueryField!]) {
            // In the tab that is current already.
            from.SetFocus();
            await Previous(search);
            search.Window.Editor.HasFocus.Should().BeTrue();
            from.SetFocus();
            await Next(search);
            Shown(search).Should().Be(("a.cs", "red", 14));
        }

        search.Announcer.Messages.Should().BeEmpty();
    });

    // Where the focus is as the file opens counts, not where it was as it was asked for.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheFocusThatMovesWhileTheFileIsReadCounts(bool leaves) => WithResults(async search => {
        var editor = search.Window.Editor;
        var reading = Hold(search, "a.cs");
        (leaves ? editor : (Window)search.Tree).SetFocus();
        var opening = Next(search);

        (leaves ? search.Tree : (Window)editor).SetFocus();
        reading.SetResult();
        await opening;

        editor.HasFocus.Should().BeTrue();
        search.Announcer.Messages.Should().Equal(leaves ? [] : [SecondLine]);
    });

    [Fact]
    public Task WrappingInTheSameFileIsSaidBeforeTheLineInOneAnnouncement() => WithFolder(Files, async search => {
        await Search(search, [Found[0]]);
        await Next(search);
        await Next(search);
        search.Announcer.Clear();

        await Next(search);
        search.Announcer.Messages.Should().Equal($"{First} {SecondLine}");
        search.Window.GetStatusText(StatusBarField.Message).Should().Be(First);

        search.Announcer.Clear();
        await Previous(search);
        search.Announcer.Messages.Should().Equal($"{Last} {SecondLine}");
        search.Window.GetStatusText(StatusBarField.Message).Should().Be(Last);

        // Alone, as the focus moves.
        search.Announcer.Clear();
        search.Pane.QueryField!.SetFocus();
        await Next(search);
        search.Announcer.Messages.Should().Equal(First);
    });

    [Fact]
    public Task WithNothingOpenedShiftF4StartsAtTheLastResult() => WithResults(async search => {
        await Previous(search);

        Shown(search).Name.Should().Be("c.cs");
        search.Announcer.Messages.Should().Equal(["Line 3: var red = 1;"], "it's not said that it wrapped");
    });

    // What the user chose in the tree since the last one opened.
    [Fact]
    public Task ItStartsAtWhatTheUserSelectedInTheTree() => WithResults(async search => {
        var (a, b, c) = (search.Pane.Results.Files[0], search.Pane.Results.Files[1], search.Pane.Results.Files[2]);

        search.Tree.SelectItem(search.ItemOf(a.Matches[1]));
        await Next(search);
        Shown(search).Should().Be(("a.cs", "red", 14), "the match itself");
        await Next(search);
        Shown(search).Name.Should().Be("b.cs", "then the ones after it");

        search.Tree.SelectItem(c.Item!.Value);
        await Next(search);
        Shown(search).Name.Should().Be("c.cs", "a file's first match");
        search.Pane.Results.Selected.Should().BeSameAs(c.Matches[0]);

        search.Tree.SelectItem(b.Item!.Value);
        await Previous(search);
        Shown(search).Should().Be(("a.cs", "red", 14), "the match before the file");

        search.Tree.SelectItem(a.Item!.Value);
        await Previous(search);
        Shown(search).Name.Should().Be("c.cs");
        search.Announcer.Messages[^1].Should().Be(Last);
    });

    [Fact]
    public Task WhileTheSearchRunsItWalksWhatHasCome() => WithFolder(Files, async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find([Found[1]]);
        await search.WaitForFiles(1);

        await Next(search);
        Shown(search).Name.Should().Be("b.cs");
        run.Find([Found[2]]);
        await search.WaitForFiles(2);
        await Next(search);

        Shown(search).Name.Should().Be("c.cs");
        search.Announcer.Messages.Should().BeEmpty("from the field, then in another tab");
        run.End(2, 2);
        await search.WaitForEnd();

        // Another search's results start from their first.
        await Search(search, Found);
        await Next(search);
        Shown(search).Should().Be(("a.cs", "red", 6));
        search.Announcer.Messages.Should().BeEmpty("nothing wrapped, and it's in another tab");
    });

    [Fact]
    public Task AFileThatIsGoneSaysWhyAndTheNextOneGoesOnPastIt() => WithResults(async search => {
        List<string> errors = [];
        search.Window.ShowError = errors.Add;
        File.Delete(Path.Combine(search.Workspace.Root, "b.cs"));
        await Next(search);
        await Next(search);

        await Next(search);
        errors.Should().Equal("Stilion couldn't open b.cs: the file isn't there.");
        Shown(search).Name.Should().Be("a.cs");
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected!.Name.Should().Be("b.cs");

        await Next(search);
        Shown(search).Name.Should().Be("c.cs");
        errors.Should().ContainSingle();
    });

    [Fact]
    public Task AFileThatTakesItsTimeHasItsMatchSelectedOnceItsThere() => WithResults(async search => {
        var reading = Hold(search, "a.cs");

        var opening = Next(search);
        await Task.Delay(50);
        opening.IsCompleted.Should().BeFalse();
        search.Pane.Results.Selected.Should().BeNull("it isn't there yet");
        reading.SetResult();
        await opening;

        Shown(search).Should().Be(("a.cs", "red", 6));
        search.Pane.Results.Selected.Should().BeSameAs(search.Pane.Results.Files[0].Matches[0]);
    });

    // Its own file, read at last, would open over the one the user is in by then.
    [Fact]
    public Task AMatchTheUserWentOnFromDoesntComeOverTheNextOne() => WithResults(async search => {
        List<string> errors = [];
        search.Window.ShowError = errors.Add;
        search.Tree.SelectItem(search.ItemOf(search.Pane.Results.Files[0].Matches[1]));
        var reading = Hold(search, "a.cs");

        var slow = Next(search);
        await Next(search);
        Shown(search).Should().Be(("b.cs", "red", 0));
        reading.SetResult();
        await slow;

        Shown(search).Should().Be(("b.cs", "red", 0));
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Window.Tabs.Count.Should().Be(1);
        search.Pane.Results.Selected!.Name.Should().Be("b.cs");

        // Nor does what went wrong with it.
        File.Delete(Path.Combine(search.Workspace.Root, "src", "a.cs"));
        reading = Hold(search, "a.cs");
        slow = Previous(search);
        await Next(search);
        reading.SetResult();
        await slow;
        errors.Should().BeEmpty();
    });

    [Fact]
    public Task AnotherTabMeanwhileKeepsTheFocusAndTheMatchComesNextTime() => WithResults(async search => {
        await Next(search);
        await Next(search);
        var reading = Hold(search, "b.cs");

        var opening = Next(search);
        var other = search.Window.Tabs.AddUntitled();
        search.Window.Tabs.Current.Should().BeSameAs(other);
        reading.SetResult();
        await opening;

        search.Window.Tabs.Current.Should().BeSameAs(other);
        other.Editor.HasFocus.Should().BeTrue();
        search.Window.Tabs.Count.Should().Be(2);

        search.Workspace.BeforeRead = null;
        await Next(search);
        Shown(search).Name.Should().Be("b.cs");
    });

    // F4 goes to any file found, one the tree hasn't shown yet too.
    [Fact]
    public Task AMatchBeingOpenedStaysInTheResultsOfAStoppedSearch() => WithFolder(Files, async search => {
        using SlowListener listener = new();
        var results = search.Pane.Results;
        search.Open();
        var run = await search.PressEnter();
        run.Find([.. Enumerable.Range(0, 1_000).Select(static file => $"a{file}.cs").Select(static path =>
            new SearchFileResult(path, [new SearchMatch(path, 1, 1, 3, "red")])), Found[2]]);
        await Gui.WaitUntil(() => results.Files.Count == 1_001);
        var file = results.Files[^1];
        file.Item.Should().BeNull();
        var reading = Hold(search, "c.cs");

        var opening = Previous(search);
        search.Controller.Stop();
        reading.SetResult();
        await opening;

        Shown(search).Text.Should().Be("red");
        results.Files[^1].Should().BeSameAs(file);
        results.Selected.Should().BeSameAs(file.Matches[0]);
        search.FileTexts.Should().HaveCount(results.Files.Count).And.HaveCountLessThan(1_001).And.EndWith("c.cs, 1 result");
    });

    // They went on to a result within the typing pause, and its file takes longer than that.
    [Fact]
    public Task AMatchAskedForSinceTheFieldWasEmptiedOpensThoughTheResultsGo() => WithResults(async search => {
        var match = search.Pane.Results.Files[2].Matches[0];
        var reading = Hold(search, "c.cs");
        search.Pane.QueryField!.SetFocus();
        search.Pane.QueryField.Value = String.Empty;
        search.Tree.SetFocus();
        search.Tree.SelectItem(search.ItemOf(match));

        var opening = Next(search);
        search.Typing.Fire().Should().BeTrue();
        search.Announcer.Messages.Should().ContainSingle();
        opening.IsCompleted.Should().BeFalse();
        search.FileTexts.Should().BeEmpty();
        reading.SetResult();
        await opening;

        Shown(search).Should().Be(("c.cs", "red", Files["c.cs"].IndexOf("red", StringComparison.Ordinal)));
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected.Should().BeNull();
        search.Announcer.Messages.Should().Equal("Search cleared.");
        await Next(search);
        search.Announcer.Messages.Should().Equal("Search cleared.", None);
    });

    // It would take the focus from the field they came back to.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AMatchAskedForBeforeTheFieldWasEmptiedDoesntOpen(bool withEnter) => WithResults(async search => {
        var reading = Hold(search, "a.cs");

        var opening = Next(search);
        search.Pane.QueryField!.SetFocus();
        search.Pane.QueryField.Value = String.Empty;
        if (withEnter) {
            await search.Controller.SearchAsync();
        } else {
            await search.Controller.SearchTypedAsync();
        }

        reading.SetResult();
        await opening;

        search.Window.Page.DocumentName.Should().NotBe("a.cs");
        search.Pane.QueryField.HasFocus.Should().BeTrue();
        search.Announcer.Messages.Should().Equal(withEnter ? "Type what to search for." : "Search cleared.");
    });

    // In the tab that is current all along.
    [Fact]
    public Task ALineChosenMeanwhileInTheCurrentFileKeepsItAndTheMatchComesNextTime() => WithResults(async search => {
        await Next(search);
        await Next(search);
        var reading = Hold(search, "b.cs");

        var opening = Next(search);
        search.Window.QuickOpen.ShowDialog = static dialog => {
            dialog.Initializing += (_, _) => Application.Post(() => {
                dialog.Filter.Value = ":1";
                ButtonClicker.Click(dialog, dialog.OkButton);
            });
            return dialog.ShowModal();
        };
        await search.Window.QuickOpen.ShowAsync();
        reading.SetResult();
        await opening;

        Shown(search).Should().Be(("a.cs", "", 0));
        search.Window.Tabs.Count.Should().Be(1);
        search.Window.Editor.HasFocus.Should().BeTrue();

        search.Workspace.BeforeRead = null;
        await Next(search);
        Shown(search).Name.Should().Be("b.cs");
    });

    // Its focus comes back to the editor as the dialog closes, so the screen reader reads the match's line by itself, as in
    // another tab.
    [Fact]
    public Task ASlowFileWhoseDialogShowsHasItsMatchSelectedAndNothingAnnounced() => WithResults(async search => {
        var openings = search.Window.Documents.Openings;
        openings.Delay = TimeSpan.FromMilliseconds(20);
        search.Window.Editor.HasFocus.Should().BeTrue();
        var reading = Hold(search, "a.cs");

        var opening = Next(search);
        await Gui.WaitUntil(() => openings.Shown?.Dialog is { IsModal: true });
        openings.Shown!.Dialog!.CancelButton.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected.Should().BeNull("the tree stays as it was until the file is open");
        reading.SetResult();
        await opening;

        Shown(search).Should().Be(("a.cs", "red", 6));
        search.Window.Editor.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected.Should().BeSameAs(search.Pane.Results.Files[0].Matches[0]);
        search.Announcer.Messages.Should().BeEmpty();

        // The next match of the same file is announced as ever.
        await Next(search);
        search.Announcer.Messages.Should().Equal(SecondLine);
    });

    [Fact]
    public Task TheTabClosedMeanwhileOpensNothingAndFailsNothing() => WithResults(async search => {
        var tabs = search.Window.Tabs;
        var other = tabs.AddUntitled();
        var closed = tabs.AddUntitled();
        var reading = Hold(search, "a.cs");
        var opening = Next(search);

        (await tabs.CloseAsync(closed)).Should().BeTrue();
        await Gui.WaitUntil(() => closed.IsDisposed);
        reading.SetResult();
        await opening;

        tabs.Current.Should().BeSameAs(other);
        search.Window.Page.Document.Path.Should().BeNull();
    });

    [Fact]
    public Task AnotherSearchMeanwhileKeepsTheFocus() => WithResults(async search => {
        var reading = Hold(search, "a.cs");
        var opening = Next(search);

        search.Window.Commands.Run(CommandId.Search);
        await search.PressEnter();
        reading.SetResult();
        await opening;

        search.Pane.QueryField!.HasFocus.Should().BeTrue();
        search.Window.Page.Document.Path.Should().BeNull();
    });

    // What the user moved to in the tree while the file was read stays selected, and is where the next one starts.
    [Fact]
    public Task AnotherItemSelectedMeanwhileStaysSelected() => WithResults(async search => {
        var reading = Hold(search, "a.cs");
        var opening = Next(search);
        var chosen = search.Pane.Results.Files[2].Matches[0];
        search.Tree.SelectItem(search.ItemOf(chosen));
        reading.SetResult();
        await opening;

        Shown(search).Should().Be(("a.cs", "red", 6));
        search.Pane.Results.Selected.Should().BeSameAs(chosen);
        await Next(search);
        Shown(search).Name.Should().Be("c.cs");
    });

    // A line wrapped onto several of the control's is still one line of the text.
    [Fact]
    public Task WordWrapDoesntMoveIt() {
        var text = String.Join('\n', Enumerable.Range(1, 200).Select(static line => $"{line}: " + new string('w', 40) + String.Concat(Enumerable.Repeat(" word", 80))))
            + "\nlast red\n";
        return WithFolder(new Dictionary<string, string> { ["long.txt"] = text }, async search => {
            // The blank tab, whose place the file takes.
            search.Window.Page.IsWordWrapped = true;
            await Search(search, [new("long.txt", [new SearchMatch("long.txt", 201, 6, 3, "last red")])]);

            await Next(search);

            var page = search.Window.Page;
            page.IsWordWrapped.Should().BeTrue();
            Shown(search).Should().Be(("long.txt", "red", text.LastIndexOf("red", StringComparison.Ordinal)));
            page.Viewport.GetVisibleLines(page.Lines.LineCount).Contains(200).Should().BeTrue("it's scrolled into view");
        });
    }

    // ripgrep's own places, in the files as they are on disk.
    [Fact]
    public Task RipgrepsPlacesAreTheEditors() => WithFolder(
        new Dictionary<string, string> { ["a.txt"] = "\U0001F600\U0001F600 é red\r\nצבע red, \U0001F600red\r\n" },
        async search => {
            _ = TestRipgrep.Path;
            (await search.Window.OpenFolderAsync(search.Workspace.Root)).Should().BeTrue();
            search.Controller.FindWorkspace = () => search.Window.Workspace;
            search.Open();
            await search.Controller.SearchAsync();
            search.Pane.Results.Files.Should().ContainSingle().Which.Matches.Should().HaveCount(3);

            List<int> starts = [];
            for (var match = 0; match < 3; match++) {
                await Next(search);
                Shown(search).Text.Should().Be("red");
                starts.Add(Shown(search).Start);
            }

            starts.Should().Equal(7, 15, 22);
        }
    );

    /// <summary>A text, the match a search found in it before, and what is selected now.</summary>
    public static TheoryData<string, int, int, int, string, int, int> Places() => new() {
        { "one\nred\n", 2, 1, 3, "red", 4, 7 },
        // An empty match, at a line's end.
        { "one\nred\n", 1, 4, 0, "one", 3, 3 },
        // The file is shorter now: its last line, as near the column as that lets it.
        { "one\ntwo", 9, 2, 3, "red", 5, 7 },
        { "", 3, 5, 3, "red", 0, 0 },
        // The line is: nothing of the next one.
        { "one\nre\nthree", 2, 1, 3, "red", 4, 6 },
        { "one\nre\nthree", 2, 9, 3, "        red", 6, 6 },
        // It goes past its line's end, a \r alone, which ripgrep takes for a character.
        { "one\nred\nblue\n", 2, 2, 5, "red", 5, 10 },
        { "one\nredder\nblue\n", 2, 2, 50, "red", 5, 16 },
        { "one\nrid\nblue\n", 2, 2, 5, "red", 5, 7 },
        // The preview was cut at both ends.
        { "a long red line", 1, 8, 3, "…ng red li…", 7, 10 },
    };

    [Theory]
    [MemberData(nameof(Places))]
    public Task AMatchIsTakenToTheNearestPlaceTheTextHas(
        string text,
        int line,
        int column,
        int length,
        string preview,
        int start,
        int end
    ) => SearchWindow.Run(search => {
        var page = search.Window.Page;
        page.SetText(text);

        SearchController.FindRange(page, new SearchMatch("a", line, column, length, preview)).Should().Be((start, end));
        return Task.CompletedTask;
    });

    [Fact]
    public Task UnsavedChangesInAFileFoundAreShownOnThePage() => WithResults(async search => {
        await Next(search);
        NoteShown().Should().BeEmpty();
        search.Announcer.Clear();

        search.Window.Editor.WriteText("\n");
        search.Status.Should().Be($"4 results in 3 files. {Note}");
        search.Announcer.Messages.Should().BeEmpty("the user is typing");

        // Its line moved: the match is taken where it was.
        await Next(search);
        Shown(search).Name.Should().Be("a.cs");

        (await search.Window.Documents.SaveAsync(search.Window.Page)).Should().BeTrue();
        NoteShown().Should().BeEmpty();

        // Said with how the search ended, once, when the file has them already.
        search.Window.Editor.WriteText("x");
        search.Announcer.Clear();
        search.Open();
        var run = await search.PressEnter();
        NoteShown().Should().BeEmpty("nothing is found yet");
        run.Find([Found[0]]);
        run.End(2, 1);
        await search.WaitForEnd();
        search.Status.Should().Be($"2 results in 1 file. {Note}");
        search.Announcer.Messages.Should().Equal($"2 results in 1 file. {Note}");

        // In another file, they don't matter.
        search.Announcer.Clear();
        run = await search.PressEnter();
        run.Find([Found[1]]);
        run.End(1, 1);
        await search.WaitForEnd();
        NoteShown().Should().BeEmpty();
        search.Announcer.Messages.Should().Equal("1 result in 1 file.");

        string NoteShown() => search.Status.EndsWith(Note, StringComparison.Ordinal) ? Note : String.Empty;
    });

    /// <summary>
    /// Double clicks <paramref name="item"/>. wxWidgets looks where the pointer was as the message came: the window goes
    /// there, since a test never moves the pointer.
    /// </summary>
    private static void DoubleClick(SearchWindow search, TreeItemId item) {
        // WinUser.h: WM_LBUTTONDBLCLK, MK_LBUTTON.
        const int LeftButtonDoubleClick = 0x0203;
        const int LeftButton = 0x0001;
        var bounds = search.Tree.GetBoundingRect(item, true)!.Value;
        Point at = new(bounds.X + 5, bounds.Y + (bounds.Height / 2));
        var pointer = UiMethods.GetMessagePos();
        var onScreen = search.Tree.ClientToScreen(at);
        var place = search.Window.Position;
        search.Window.Position = new Point(place.X + (short)pointer - onScreen.X, place.Y + (short)(pointer >> 16) - onScreen.Y);

        InteropMethods.SendMessage(search.Tree.NativeHandle, LeftButtonDoubleClick, LeftButton, (at.Y << 16) | at.X);
    }

    /// <summary>Has reading <paramref name="name"/> wait until the test says so.</summary>
    private static TaskCompletionSource Hold(SearchWindow search, string name) {
        TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        search.Workspace.BeforeRead = read => read == name ? reading.Task : Task.CompletedTask;
        return reading;
    }
}
