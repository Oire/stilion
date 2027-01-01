using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Search;
using Oire.Stilion.Tests.Search;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Search results fill the tree, and leave it for the next search's, without a word from a screen reader: no focus, no
/// selection, and no new name of what the user is on, neither on MSAA nor on UI Automation, wherever the focus is. The
/// control tests come first: the user's own keys, and a count shown at once, are heard on both.
/// </summary>
/// <remarks>
/// Filling a tree raises events of items made, and new names of items the user isn't on, which screen readers leave
/// unsaid: they follow the focus.
/// </remarks>
public sealed class SearchResultsSilenceTests {
    /// <summary>How long events that shouldn't come are given to come.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Runs <paramref name="act"/> on the window <paramref name="prepare"/> left as the test wants it, while both
    /// recorders listen to the tree.
    /// </summary>
    /// <param name="prepare">What the window is like before.</param>
    /// <param name="act">What is listened to.</param>
    /// <param name="folder">The folder searched, whose files open; one that isn't there when null.</param>
    /// <param name="inEveryWindow">
    /// Whether MSAA is listened to in every window rather than in the tree alone, as another may take its place. UI
    /// Automation tells of the focus wherever it goes.
    /// </param>
    /// <returns>The events of the focus, the selection and names on each.</returns>
    private static async Task<(IReadOnlyList<RecordedWinEvent> Msaa, IReadOnlyList<string> Uia)> Record(
        Func<SearchWindow, Task> prepare,
        Func<SearchWindow, Task> act,
        string? folder = null,
        bool inEveryWindow = false
    ) {
        await UiaTreeEventRecorder.PrepareClient();
        TaskCompletionSource<nint> prepared = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource listened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IReadOnlyList<RecordedWinEvent> msaa = [];
        var running = SearchWindow.Run(async search => {
            try {
                search.Open();
                await prepare(search);
                prepared.SetResult(search.Tree.NativeHandle);
            } catch (Exception error) {
                prepared.SetException(error);
                throw;
            }

            using WinEventRecorder recorder = new(inEveryWindow ? 0 : search.Tree.NativeHandle);
            await listening.Task;
            recorder.Clear();
            await act(search);
            await Task.Delay(QuietPeriod);
            msaa = [
                // The tree's own: the managed UI Automation client raises some for what it tells of, in this process.
                .. recorder.Events.Where(static recorded => recorded.ObjectId == ObjectId.Client && recorded.EventType is
                    WinEvent.ObjectFocus or WinEvent.ObjectSelection or WinEvent.ObjectNameChange),
            ];
            listened.SetResult();
            // The window goes only then: the client would still take in the events of its end, and stop only seconds later.
            await stopped.Task;
        }, folder: folder);
        IReadOnlyList<string> uia = [];
        // Off the GUI thread, which goes on taking work meanwhile.
        var window = await prepared.Task;
        try {
            using UiaTreeEventRecorder recorder = new(window);
            await Task.Delay(QuietPeriod, TestContext.Current.CancellationToken);
            await recorder.CatchUp();
            recorder.Clear();
            listening.SetResult();
            if (await Task.WhenAny(listened.Task, running) == listened.Task) {
                await recorder.CatchUp();
            }

            uia = recorder.Events;
        } finally {
            stopped.SetResult();
        }

        await running;
        return (msaa, uia);
    }

    private static async Task ExpectSilence(Func<SearchWindow, Task> prepare, Func<SearchWindow, Task> act) {
        var (msaa, uia) = await Record(prepare, act);

        using AssertionScope scope = new();
        msaa.Should().BeEmpty();
        uia.Should().BeEmpty();
    }

    /// <summary>A search that found a file with two matches, and goes on.</summary>
    private static async Task<SearchRun> StartSearch(SearchWindow search) {
        var run = await search.PressEnter();
        run.Find("a.cs", 2);
        await search.WaitForFiles(1);
        return run;
    }

    /// <summary>Selects the first file with the user's own key, the focus in the tree.</summary>
    private static void SelectFirst(SearchWindow search) {
        search.Tree.SetFocus();
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.UpArrow);
        search.Tree.Selection.Should().Be(search.Pane.Results.Files[0].Item);
    }

    [Fact]
    public async Task BothRecordersHearTheUsersKeys() {
        var (msaa, uia) = await Record(
            async search => {
                var run = await StartSearch(search);
                run.Find("b.cs", 1);
                await search.WaitForFiles(2);
                SelectFirst(search);
            },
            static search => {
                KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);
                return Task.CompletedTask;
            }
        );

        msaa.Select(static recorded => recorded.EventType).Should().Contain([WinEvent.ObjectFocus, WinEvent.ObjectSelection]);
        uia.Should().Contain("selected: b.cs, 1 result");
    }

    [Fact]
    public async Task BothRecordersHearANewNameOfTheSelectedFile() {
        var (msaa, uia) = await Record(
            async search => {
                await StartSearch(search);
                SelectFirst(search);
            },
            static search => {
                search.Tree.SetItemText(search.Pane.Results.Files[0].Item!.Value, "new");
                return Task.CompletedTask;
            }
        );

        msaa.Select(static recorded => recorded.EventType).Should().NotBeEmpty().And.OnlyContain(static type => type == WinEvent.ObjectNameChange);
        uia.Should().Contain("name: new");
    }

    /// <summary>A search that found 1,500 results in a file, and goes on: the file open, the user on the item for the rest.</summary>
    private static async Task<SearchRun> GoToRest(SearchWindow search) {
        var run = await search.PressEnter();
        run.Find("a.cs", 1_500);
        await search.WaitForFiles(1);
        var file = search.Pane.Results.Files[0];
        SelectFirst(search);
        search.Tree.Expand(file.Item!.Value);
        await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
        search.Tree.SelectItem(file.Rest!.Item!.Value);
        return run;
    }

    // Results come under the file the user is in, and under the item they are on; it gets its number only as they leave.
    [Fact]
    public async Task ResultsLeaveTheUserOnTheItemForTheRest() {
        SearchRun? run = null;
        var (msaa, uia) = await Record(
            async search => run = await GoToRest(search),
            async search => {
                var file = search.Pane.Results.Files[0];
                run!.Find("a.cs", 1_000, line: 1_501);
                run.Find("0.cs", 1);
                run.End(2_501, 2);
                await search.WaitForEnd();
                await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
                file.Matches.Should().HaveCount(2_500);
                search.Pane.Results.Selected.Should().BeSameAs(file.Rest);
                search.Tree.GetItemText(file.Rest!.Item!.Value).Should().Be("Show 500 more results");
                search.FileTexts.Should().Equal("0.cs, 1 result", "a.cs, 2,500 results");
            }
        );

        using AssertionScope scope = new();
        // The file's new count, which the user isn't on.
        msaa.Should().OnlyContain(static recorded => recorded.EventType == WinEvent.ObjectNameChange).And.HaveCountLessThan(2);
        uia.Should().OnlyContain(static recorded => recorded == "name: a.cs, 2,500 results");
    }

    // The first new line is all there is to hear: not the item's new number, nor the item as it goes, nor a neighbor.
    [Theory]
    [InlineData(1_500)]
    [InlineData(2_600)]
    public async Task ShowingMoreResultsNamesTheFirstOfThemAlone(int results) {
        var (msaa, uia) = await Record(
            async search => {
                var run = await GoToRest(search);
                if (results > 1_500) {
                    run.Find("a.cs", results - 1_500, line: 1_501);
                }

                await Gui.WaitUntil(() => search.Pane.Results.MatchCount == results && search.Pane.Results.IsSettled);
                search.Announcer.Clear();
            },
            async search => {
                KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.Return);
                await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
                search.Announcer.Messages.Should().BeEmpty();
                search.Tree.GetChildrenCount(search.Pane.Results.Files[0].Item!.Value).Should().Be(Math.Min(results, 2_001));
            }
        );

        using AssertionScope scope = new();
        var line = msaa.Where(static recorded => recorded.EventType == WinEvent.ObjectFocus).Select(static recorded => recorded.ChildId)
            .Distinct().Should().ContainSingle().Subject;
        msaa.Where(static recorded => recorded.EventType != WinEvent.ObjectNameChange).Should().OnlyContain(recorded => recorded.ChildId == line);
        // The number of an item the user has left.
        msaa.Where(static recorded => recorded.EventType == WinEvent.ObjectNameChange).Should().OnlyContain(recorded => recorded.ChildId != line)
            .And.HaveCount(results > 2_000 ? 1 : 0);
        uia.Where(static recorded => !recorded.StartsWith("name: ", StringComparison.Ordinal)).Should().NotBeEmpty()
            .And.OnlyContain(static recorded => recorded.EndsWith(": var x1001 = red;, line 1001, column 5"));
        uia.Where(static recorded => recorded.StartsWith("name: ", StringComparison.Ordinal)).Should()
            .OnlyContain(static recorded => recorded == "name: Show 600 more results");
    }

    // What going to a result with F4 would raise, if the match were selected at once.
    [Fact]
    public async Task BothRecordersHearAnItemSelectedFromCodeWithTheFocusInTheEditor() {
        var (msaa, uia) = await Record(
            static async search => {
                await StartSearch(search);
                search.Tree.Expand(search.Pane.Results.Files[0].Item!.Value);
                search.Window.Tabs.FocusCurrent();
            },
            static search => {
                search.Tree.SelectItem(search.ItemOf(search.Pane.Results.Files[0].Matches[1]));
                search.Window.Editor.HasFocus.Should().BeTrue();
                return Task.CompletedTask;
            }
        );

        msaa.Select(static recorded => recorded.EventType).Should().Contain(WinEvent.ObjectFocus);
        uia.Should().Contain("selected: var x2 = red;, line 2, column 5");
    }

    [Fact]
    public Task ResultsComeSilentlyWithTheFocusInTheField() => ExpectSilence(
        static _ => Task.CompletedTask,
        static async search => {
            var run = await StartSearch(search);
            run.Find("b.cs", 1);
            run.End(3, 2);
            await search.WaitForEnd();
            search.Pane.QueryField!.HasFocus.Should().BeTrue();
            search.Tree.Selection.Should().BeNull();
        }
    );

    // A search gives its first match as soon as it has one, and the rest of that file later: the file's count changes under
    // way, which is a new name of an item the user isn't on.
    [Fact]
    public async Task AFirstMatchAloneAndTheRestOfItsFileComeSilently() {
        var (msaa, uia) = await Record(
            static _ => Task.CompletedTask,
            static async search => {
                var run = await search.PressEnter();
                run.Find("a.cs", 1);
                await search.WaitForFiles(1);
                search.FileTexts.Should().Equal("a.cs, 1 result");
                run.Find("a.cs", 2, line: 2);
                run.Find("b.cs", 1);
                await search.WaitForFiles(2);
                search.FileTexts.Should().Equal("a.cs, 3 results", "b.cs, 1 result");
                search.Announcer.Messages.Should().BeEmpty();
                run.End(4, 2);
                await search.WaitForEnd();
                search.Announcer.Messages.Should().Equal("4 results in 2 files.");
                search.Pane.QueryField!.HasFocus.Should().BeTrue();
                search.Tree.Selection.Should().BeNull();
            }
        );

        using AssertionScope scope = new();
        msaa.Should().OnlyContain(static recorded => recorded.EventType == WinEvent.ObjectNameChange && recorded.ChildId != 0);
        uia.Should().OnlyContain(static recorded => recorded == "name: a.cs, 3 results");
    }

    // Windows selects a tree's first item as the tree takes the focus, never as the item comes.
    [Fact]
    public Task TheFirstResultsComeSilentlyWithTheFocusInTheEmptyTree() => ExpectSilence(
        static search => {
            search.Tree.SetFocus();
            return Task.CompletedTask;
        },
        static async search => {
            search.Pane.QueryField!.Value.Should().Be("red");
            var searching = search.Controller.SearchAsync();
            await Gui.WaitUntil(() => search.Workspace.Runs.Count == 1);
            var run = search.Workspace.Runs[0];
            run.Find("a.cs", 2);
            run.Find("b.cs", 1);
            run.End(3, 2);
            await searching;
            search.Tree.HasFocus.Should().BeTrue();
            search.Tree.Selection.Should().BeNull();
        }
    );

    // The user reads the first file while its other matches, and other files, still come.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResultsLeaveTheUserOnTheirItem(bool isOnMatch) {
        SearchRun? run = null;
        await ExpectSilence(
            async search => {
                run = await StartSearch(search);
                SelectFirst(search);
                if (isOnMatch) {
                    var file = search.Pane.Results.Files[0];
                    search.Tree.Expand(file.Item!.Value);
                    search.Tree.SelectItem(search.ItemOf(file.Matches[1]));
                }
            },
            async search => {
                var file = search.Pane.Results.Files[0];
                var selected = search.Tree.Selection;
                run!.Find("b.cs", 1);
                // Its place is just before the user's file.
                run.Find("0.cs", 1);
                await search.WaitForFiles(3);
                search.FileTexts.Should().Equal("0.cs, 1 result", "a.cs, 2 results", "b.cs, 1 result");
                if (!isOnMatch) {
                    // More of the file the user is on.
                    run.Find("a.cs", 3, line: 10);
                    await Gui.WaitUntil(() => file.Matches.Count == 5);
                }

                run.End(7, 3);
                await search.WaitForEnd();
                search.Tree.HasFocus.Should().BeTrue();
                search.Tree.Selection.Should().Be(selected);
                search.Tree.GetItemText(file.Item!.Value).Should().Be("a.cs, 2 results");
            }
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheCountThatWaitedIsShownOnceTheUserLeavesTheFile(bool isInTheTree) => SearchWindow.Run(async search => {
        search.Open();
        var run = await StartSearch(search);
        run.Find("b.cs", 1);
        await search.WaitForFiles(2);
        SelectFirst(search);
        run.Find("a.cs", 3, line: 10);
        await Gui.WaitUntil(() => search.Pane.Results.Files[0].Matches.Count == 5);
        search.FileTexts[0].Should().Be("a.cs, 2 results");

        if (isInTheTree) {
            KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);
        } else {
            search.Window.Tabs.FocusCurrent();
        }

        await Gui.WaitUntil(() => search.FileTexts[0] == "a.cs, 5 results");
        // Not on it, the next ones show at once.
        run.Find("a.cs", 1, line: 20);
        await Gui.WaitUntil(() => search.FileTexts[0] == "a.cs, 6 results");
    });

    // As the selected item goes, wxWidgets would select its neighbors one after the other, and give the tree the focus.
    [Fact]
    public async Task ANewSearchTakesTheOldResultsAwayWithTheFocusStillInTheField() {
        var (msaa, uia) = await Record(
            static async search => {
                var run = await StartSearch(search);
                run.Find("b.cs", 1);
                run.End(3, 2);
                await search.WaitForEnd();
                SelectFirst(search);
                search.Pane.QueryField!.SetFocus();
            },
            static async search => {
                await search.PressEnter();
                search.Tree.IsEmpty.Should().BeTrue();
                search.Pane.QueryField!.HasFocus.Should().BeTrue();
            }
        );

        uia.Should().BeEmpty();
        // MSAA's one event is of the tree itself, no item, while the focus is elsewhere: screen readers leave it.
        msaa.Should().OnlyContain(static recorded => recorded.EventType == WinEvent.ObjectFocus && recorded.ChildId == 0);
    }

    // What the user was on is gone: at most the tree is named again, never a neighbor on its way out.
    [Fact]
    public async Task ANewSearchNamesNoOldResultWithTheFocusInTheTree() {
        var (msaa, uia) = await Record(
            static async search => {
                var run = await StartSearch(search);
                run.Find("b.cs", 1);
                run.End(3, 2);
                await search.WaitForEnd();
                SelectFirst(search);
            },
            static async search => {
                var searching = search.Controller.SearchAsync();
                await Gui.WaitUntil(() => search.Workspace.Runs.Count == 2);
                search.Workspace.Runs[1].Find("c.cs", 1);
                search.Workspace.Runs[1].End(1, 1);
                await searching;
                search.Tree.HasFocus.Should().BeTrue();
                search.Tree.Selection.Should().BeNull();
            }
        );

        msaa.Should().OnlyContain(static recorded => recorded.EventType == WinEvent.ObjectFocus && recorded.ChildId == 0)
            .And.HaveCountLessThan(2);
        uia.Should().OnlyContain(static recorded => recorded == "focus: Results").And.HaveCountLessThan(2);
    }

    // More results than leave a tree at once: an empty tree takes the place of theirs, which goes out of sight.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherTreeTakesThePlaceOfManyResultsWithoutAWord(bool isInTree) {
        const int files = SearchResultTree.RemovedAtOnce + 10;
        var (msaa, uia) = await Record(
            async search => {
                var run = await search.PressEnter();
                run.Find([
                    .. Enumerable.Range(0, files).Select(static file => $"a{file}.cs").Select(static path =>
                        new SearchFileResult(path, [new SearchMatch(path, 1, 5, 3, "    red;")])),
                ]);
                await search.WaitForFiles(files);
                run.End(files, files);
                await search.WaitForEnd();
                SelectFirst(search);
                if (!isInTree) {
                    search.Pane.QueryField!.SetFocus();
                }
            },
            async search => {
                var old = search.Tree;
                var searching = search.Controller.SearchAsync();
                await Gui.WaitUntil(() => search.Workspace.Runs.Count == 2);
                search.Workspace.Runs[1].Find("c.cs", 1);
                search.Workspace.Runs[1].End(1, 1);
                await searching;
                await Gui.WaitUntil(() => old.IsDisposed);
                search.FileTexts.Should().Equal("c.cs, 1 result");
                (isInTree ? search.Tree : (Window)search.Pane.QueryField!).HasFocus.Should().BeTrue();
                search.Tree.Selection.Should().BeNull();
            },
            inEveryWindow: true
        );

        using AssertionScope scope = new();
        // No item, old or new: a whole control at most, as the new tree gets its name before it has the focus, and the line
        // above the results its text. The tree is named again only for a user who is in it.
        msaa.Should().OnlyContain(static recorded => recorded.ChildId == 0 && recorded.EventType != WinEvent.ObjectSelection);
        uia.Should().OnlyContain(static recorded => recorded == "focus: Results").And.HaveCountLessThan(isInTree ? 2 : 1);
    }

    // "Search cleared." is all there is to hear: no result on its way out, and no focus but the new tree's, for a user in it.
    [Theory]
    [InlineData(2, false)]
    [InlineData(2, true)]
    [InlineData(SearchResultTree.RemovedAtOnce + 10, false)]
    [InlineData(SearchResultTree.RemovedAtOnce + 10, true)]
    public async Task ResultsGoWithTheTextWithoutAWordOfTheTrees(int files, bool isInTree) {
        var (msaa, uia) = await Record(
            async search => {
                var run = await search.PressEnter();
                run.Find([
                    .. Enumerable.Range(0, files).Select(static file => $"a{file}.cs").Select(static path =>
                        new SearchFileResult(path, [new SearchMatch(path, 1, 5, 3, "    red;")])),
                ]);
                await search.WaitForFiles(files);
                run.End(files, files);
                await search.WaitForEnd();
                SelectFirst(search);
                if (!isInTree) {
                    search.Pane.QueryField!.SetFocus();
                }

                search.Pane.QueryField!.ChangeValue(String.Empty);
                search.Announcer.Clear();
            },
            async search => {
                await search.Controller.SearchTypedAsync();
                await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
                search.Announcer.Messages.Should().Equal("Search cleared.");
                search.Tree.IsEmpty.Should().BeTrue();
                (isInTree ? search.Tree : (Window)search.Pane.QueryField!).HasFocus.Should().BeTrue();
            },
            inEveryWindow: true
        );

        using AssertionScope scope = new();
        msaa.Should().OnlyContain(static recorded => recorded.ChildId == 0 && recorded.EventType != WinEvent.ObjectSelection);
        uia.Should().OnlyContain(static recorded => recorded == "focus: Results").And.HaveCountLessThan(isInTree ? 2 : 1);
    }

    // The bar moves, the number grows and the button is Stop for a while: nothing of it is where the user is.
    [Fact]
    public async Task ALongSearchShowsThatItGoesOnWithoutAWord() {
        List<uint> bar = [];
        var (msaa, uia) = await Record(
            static _ => Task.CompletedTask,
            async search => {
                var run = await StartSearch(search);
                using WinEventRecorder recorder = new(search.Pane.Bar!.NativeHandle);
                search.Controller.Progress.Show(SearchProgress.LongAfter);
                await Task.Delay(QuietPeriod);
                run.Find("a.cs", 3, line: 10);
                await Gui.WaitUntil(() => search.Pane.Results.MatchCount == 5);
                search.Controller.Progress.Show(2 * SearchProgress.LongAfter);
                await Task.Delay(QuietPeriod);
                run.End(5, 1);
                await search.WaitForEnd();
                search.Pane.QueryField!.HasFocus.Should().BeTrue();
                await Task.Delay(QuietPeriod);
                bar.AddRange(recorder.Events.Select(static recorded => recorded.EventType));
            },
            inEveryWindow: true
        );

        using AssertionScope scope = new();
        // The file's new count, which the user isn't on.
        msaa.Should().OnlyContain(static recorded => recorded.EventType == WinEvent.ObjectNameChange && recorded.ChildId != 0);
        uia.Should().OnlyContain(static recorded => recorded == "name: a.cs, 5 results");
        // A screen reader reads, or beeps for, each value a bar tells of while it shows.
        bar.Should().ContainInOrder(WinEvent.ObjectShow, WinEvent.ObjectHide);
        bar[bar.IndexOf(WinEvent.ObjectShow)..bar.IndexOf(WinEvent.ObjectHide)].Should().NotContain(WinEvent.ObjectValueChange);
    }

    // Windows tells of a selected item as if it had the focus, wherever the focus is, so the match is only highlighted
    // until the user comes to the tree. From the tree, the focus leaves it first.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task GoingToAResultLeavesTheTreeSilentAndTheFocusInTheEditor(bool isInTree, bool isOpen) {
        var folder = Directory.CreateTempSubdirectory("stilion-silence-").FullName;
        try {
            foreach (var name in (string[])["a.cs", "b.cs"]) {
                await File.WriteAllTextAsync(
                    Path.Combine(folder, name),
                    "    var x1 = red;\n    var x2 = red;\n",
                    TestContext.Current.CancellationToken
                );
            }

            var (msaa, uia) = await Record(
                async search => {
                    var run = await StartSearch(search);
                    run.Find("b.cs", 2);
                    run.End(4, 2);
                    await search.WaitForEnd();
                    if (isOpen) {
                        // The next one is in the file the focus is in, or was.
                        await search.Controller.GoAsync(forward: true);
                    }

                    if (isInTree) {
                        search.Tree.SetFocus();
                    } else {
                        search.Window.Tabs.FocusCurrent();
                    }

                    search.Announcer.Clear();
                },
                static async search => {
                    // Into the second file, whose item is still collapsed.
                    for (var match = 0; match < 3; match++) {
                        await search.Controller.GoAsync(forward: true);
                        search.Window.Editor.HasFocus.Should().BeTrue();
                        search.Pane.Results.Selected!.Match.Should().NotBeNull();
                        search.Tree.IsVisible(search.Pane.Results.Selected.Item!.Value).Should().BeTrue();
                    }

                    search.Pane.Results.Selected!.Name.Should().Be("b.cs");
                },
                folder
            );

            using AssertionScope scope = new();
            msaa.Should().BeEmpty();
            uia.Should().BeEmpty();
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    // As F4 does. The item for the rest gets its new number, and goes when none is left, without a word.
    [Theory]
    [InlineData(1_500, 1_200)]
    [InlineData(1_001, 1_000)]
    public async Task GoingToAResultThatIsNotShownIsSilentAndTheTreeThenNamesIt(int results, int match) {
        List<RecordedWinEvent> going = [];
        var (msaa, uia) = await Record(
            async search => {
                var run = await search.PressEnter();
                run.Find("a.cs", results);
                await search.WaitForFiles(1);
                SelectFirst(search);
                search.Tree.Expand(search.Pane.Results.Files[0].Item!.Value);
                await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
                search.Window.Tabs.FocusCurrent();
            },
            async search => {
                using WinEventRecorder recorder = new(search.Tree.NativeHandle);
                search.Pane.Results.Select(search.Pane.Results.Files[0].Matches[match]);
                await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
                await Task.Delay(QuietPeriod);
                going.AddRange(recorder.Events.Where(static recorded => recorded.ObjectId == ObjectId.Client
                    && recorded.EventType is WinEvent.ObjectFocus or WinEvent.ObjectSelection));
                search.Window.Editor.HasFocus.Should().BeTrue();

                search.Tree.SetFocus();
                search.Pane.Results.Selected.Should().BeSameAs(search.Pane.Results.Files[0].Matches[match]);
            }
        );

        using AssertionScope scope = new();
        going.Should().BeEmpty();
        // The tree itself, then the match.
        msaa.Where(static recorded => recorded.EventType == WinEvent.ObjectFocus).Select(static recorded => recorded.ChildId)
            .Distinct().Should().HaveCount(2).And.StartWith(0);
        uia.Should().Contain($"selected: var x{match + 1} = red;, line {match + 1}, column 5")
            .And.NotContain(static recorded => recorded.StartsWith("selected: Show") || recorded.EndsWith("results") && !recorded.StartsWith("name: "));
    }

    [Fact]
    public async Task ComingToTheTreeNamesTheMatchAndNotTheOneSelectedBefore() {
        var (msaa, uia) = await Record(
            static async search => {
                await StartSearch(search);
                SelectFirst(search);
                search.Window.Tabs.FocusCurrent();
                search.Pane.Results.Select(search.Pane.Results.Files[0].Matches[1]);
            },
            static search => {
                var match = search.Pane.Results.Files[0].Matches[1];
                match.Item.Should().NotBeNull();
                search.Tree.Selection.Should().NotBe(match.Item);
                search.Tree.SetFocus();
                search.Tree.Selection.Should().Be(match.Item);
                search.Pane.Results.Selected.Should().BeSameAs(match);
                return Task.CompletedTask;
            }
        );

        // The tree itself, 0, then the match, the second item made: its file opened for it alone.
        msaa.Where(static recorded => recorded.EventType == WinEvent.ObjectFocus).Select(static recorded => recorded.ChildId)
            .Distinct().Should().Equal(0, 2);
        uia.Should().Contain("selected: var x2 = red;, line 2, column 5").And.NotContain(static recorded => recorded.EndsWith("results"));
    }
}
