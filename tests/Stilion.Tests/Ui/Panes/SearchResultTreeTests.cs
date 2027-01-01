using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Search;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils.Constants;
using WxKit;
using UiMethods = Oire.Stilion.Tests.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// The tree of results while it fills and empties with a screen reader listening (<see cref="SlowListener"/>): how many
/// items it makes, how long the window waits for it, and that a file's matches come as it's opened. That all of it is
/// silent is <see cref="SearchResultsSilenceTests"/>'s.
/// </summary>
public sealed class SearchResultTreeTests {
    /// <summary>The most matches in a batch of ripgrep's.</summary>
    private const int BatchSize = 200;

    /// <summary>
    /// The longest a listener may keep the window waiting: two turns of 15 ms, should they come one after the other, and some
    /// more. A batch whose matches all got their items took 86 ms.
    /// </summary>
    private static readonly TimeSpan LongestTurn = TimeSpan.FromMilliseconds(45);

    /// <summary><paramref name="files"/> files with <paramref name="matches"/> matches each, as a search finds them.</summary>
    private static IEnumerable<SearchFileResult[]> Batches(int files, int matches) => Enumerable.Range(0, files)
        .SelectMany(file => Enumerable.Range(1, matches).Select(line => new SearchMatch($@"data\file{file}.sql", line, 1, 4, $"row {line}")))
        .Chunk(BatchSize)
        .Select(static batch => batch.GroupBy(static match => match.Path).Select(static file => new SearchFileResult(file.Key, [.. file])).ToArray());

    /// <summary>Searches, and finds them as fast as they can come.</summary>
    private static async Task Fill(SearchWindow search, int files, int matches) {
        var run = await search.PressEnter();
        foreach (var batch in Batches(files, matches)) {
            run.Find(batch);
        }

        run.End(files * matches, files);
        await search.WaitForEnd();
    }

    /// <summary>Runs <paramref name="act"/>, and gives the longest the listener kept the window from other work meanwhile.</summary>
    private static async Task<TimeSpan> LongestHold(SlowListener listener, Func<Task> act) {
        var longest = TimeSpan.Zero;
        var before = listener.TimeTaken;
        var isDone = false;
        var watching = Watch();
        try {
            await act();
        } finally {
            isDone = true;
        }

        await watching;
        return longest;

        async Task Watch() {
            while (!isDone) {
                await Task.Delay(1);
                Note();
            }

            Note();
        }

        void Note() {
            var now = listener.TimeTaken;
            longest = now - before > longest ? now - before : longest;
            before = now;
        }
    }

    private static void Report(string what, TimeSpan hold, Stopwatch watch) => TestContext.Current.TestOutputHelper?.WriteLine(
        String.Create(CultureInfo.InvariantCulture, $"{what}: {watch.ElapsedMilliseconds} ms, {hold.TotalMilliseconds:0} ms at a time.")
    );

    // 20,000 results, the most a search gives. Each item made costs a screen reader's user a third of a millisecond, and
    // leaving them all at once froze the window for four seconds.
    [Theory]
    [InlineData(1, 20_000)]
    [InlineData(2_000, 10)]
    public Task ManyResultsComeAndGoWithoutHoldingUpTheWindow(int files, int matches) => SearchWindow.Run(async search => {
        search.Open();
        using SlowListener listener = new();
        var watch = Stopwatch.StartNew();

        var filling = await LongestHold(listener, () => Fill(search, files, matches));

        Report("Filling", filling, watch);
        search.Pane.Results.Files.Sum(static file => file.Matches.Count).Should().Be(20_000);
        search.FileTexts.Should().HaveCount(files);
        listener.Created.Should().BeLessThan(files + 10, "a file's matches have no items until it's opened");
        filling.Should().BeLessThan(LongestTurn);

        // The next results don't wait for the old ones to go.
        var old = search.Tree;
        watch.Restart();
        var emptying = await LongestHold(listener, async () => {
            var run = await search.PressEnter();
            run.Find("new.cs", 1);
            await search.WaitForFiles(1);
            search.FileTexts.Should().Equal("new.cs, 1 result");
            if (files > 1) {
                old.Should().NotBeSameAs(search.Tree);
                old.IsDisposed.Should().BeFalse();
            }

            await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
        });

        Report("Emptying", emptying, watch);
        emptying.Should().BeLessThan(LongestTurn);
        search.FileTexts.Should().Equal("new.cs, 1 result");
        search.Pane.Children.OfType<TreeCtrl>().Should().ContainSingle();
    });

    [Fact]
    public Task AFileOfManyMatchesOpensAtOnceAndFillsInTurns() => SearchWindow.Run(async search => {
        search.Open();
        using SlowListener listener = new();
        await Fill(search, 1, 20_000);
        var file = search.Pane.Results.Files[0];
        var tree = search.Tree;
        tree.SetFocus();
        tree.SelectItem(file.Item!.Value);
        tree.ItemHasChildren(file.Item.Value).Should().BeTrue();
        tree.GetChildrenCount(file.Item.Value).Should().Be(0);

        var watch = Stopwatch.StartNew();
        var opening = await LongestHold(listener, async () => {
            KeyPresser.PressKey(tree.NativeHandle, KeyPresser.Right);
            tree.IsExpanded(file.Item.Value).Should().BeTrue();
            tree.GetChildrenCount(file.Item.Value).Should().BeInRange(1, 1_000, "the first ones are there already");
            KeyPresser.PressKey(tree.NativeHandle, KeyPresser.DownArrow);
            tree.Selection.Should().Be(file.Matches[0].Item);
            await Gui.WaitUntil(() => file.ShownMatches == SearchResultTree.ShownAtOnce);
        });

        Report("The first 1,000 lines", opening, watch);
        opening.Should().BeLessThan(LongestTurn);
        tree.Selection.Should().Be(file.Matches[0].Item, "the user goes on reading");
        tree.GetItemText(file.Matches[999].Item!.Value).Should().Be("row 1000, line 1000, column 1");

        // As many more, from the item after them.
        watch.Restart();
        await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
        tree.SelectItem(file.Rest!.Item!.Value);
        var growing = await LongestHold(listener, async () => {
            KeyPresser.PressKey(tree.NativeHandle, KeyPresser.Return);
            await Gui.WaitUntil(() => file.ShownMatches == 2 * SearchResultTree.ShownAtOnce);
        });
        Report("The next 1,000 lines", growing, watch);
        growing.Should().BeLessThan(LongestTurn);
        await Gui.WaitUntil(() => search.Pane.Results.IsSettled);

        // Another search, while more still come.
        tree.SelectItem(file.Rest.Item.Value);
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.Return);
        var emptying = await LongestHold(listener, async () => {
            search.Pane.Results.IsSettled.Should().BeFalse();
            search.Pane.Results.Clear();
            search.Tree.IsEmpty.Should().BeTrue();
            await Gui.WaitUntil(() => tree.IsDisposed);
        });
        emptying.Should().BeLessThan(LongestTurn);
        search.Tree.IsEmpty.Should().BeTrue();
        search.Tree.HasFocus.Should().BeTrue();
    });

    /// <summary>A file with a match on each of <paramref name="lines"/>, open, the user on the file.</summary>
    private static async Task<SearchResultNode> OpenLines(SearchWindow search, params string[] lines) {
        search.Open();
        await search.Pane.Results.AppendAsync(search.Workspace, [
            new("a.sql", [.. lines.Select(static (text, index) => new SearchMatch("a.sql", index + 1, 3, 3, text))]),
        ]);
        var file = search.Pane.Results.Files[0];
        search.Tree.SetFocus();
        search.Tree.SelectItem(file.Item!.Value);
        search.Tree.Expand(file.Item.Value);
        await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
        return file;
    }

    // Down Arrow reads what the lines say, not "line" each time.
    [Fact]
    public Task ALineSaysItsTextBeforeItsPlace() => SearchWindow.Run(async search => {
        // As long as ripgrep's parser leaves a line, which is more than MSAA gives with its place after it.
        var longLine = "…" + new string('x', RipgrepJsonParser.PreviewLimit) + "…";
        var file = await OpenLines(search, "\t  INSERT INTO blah;  ", " \t ", longLine);
        string[] texts = [
            "INSERT INTO blah;, line 1, column 3",
            "Blank, line 2, column 3",
            "…" + new string('x', 235) + "…, line 3, column 3",
        ];

        search.Tree.GetChildren(file.Item!.Value).Select(search.Tree.GetItemText).Should().Equal(texts);
        foreach (var text in texts) {
            KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);
            MsaaReader.ReadSelectedChild(search.Tree.NativeHandle, ObjectId.Client)!.Name.Should().Be(text);
        }
    });

    [Fact]
    public Task ALongLineIsNeverCutInTheMiddleOfACharacter() => Gui.Run(() => {
        SearchResultNode file = new("a.sql", "a.sql", String.Empty);
        foreach (var start in (string[])["", "x"]) {
            // An emoji is two UTF-16 code units.
            var match = file.Add(new SearchMatch("a.sql", 1, 1, 1, start + String.Concat(Enumerable.Repeat("\U0001F600", 130))));

            var text = SearchResultTree.TextOf(match);

            text.Length.Should().BeInRange(SearchResultTree.LongestText - 1, SearchResultTree.LongestText);
            text.Should().EndWith("\U0001F600…, line 1, column 1");
        }
    });

    // Without a mark: the tree reads left to right, and the keys find the line by its own first character.
    [Theory]
    [InlineData("de", "#red#;, Zeile 2, Spalte 3", "Leer, Zeile 3, Spalte 3")]
    [InlineData("fr", "#red#;, ligne 2, colonne 3", "Vide, ligne 3, colonne 3")]
    [InlineData("he", "#red#;, שורה 2, עמודה 3", "ריקה, שורה 3, עמודה 3")]
    [InlineData("ru", "#red#;, строка 2, столбец 3", "Пусто, строка 3, столбец 3")]
    [InlineData("uk", "#red#;, рядок 2, стовпець 3", "Порожньо, рядок 3, стовпець 3")]
    public async Task ALineSaysItsPlaceInTheInterfacesLanguage(string language, string line, string blank) {
        var scope = await Gui.Run(() => new InterfaceLanguageScope(language));
        try {
            await SearchWindow.Run(async search => {
                var file = await OpenLines(search, "one", "#red#;", "");
                var style = UiMethods.GetWindowLongPtr(search.Tree.NativeHandle, UiMethods.GwlStyle);
                (style & TreeView.RtlReading).Should().Be(language == "he" ? TreeView.RtlReading : 0, "Hebrew's window reads the other way");

                KeyPresser.Type(search.Tree.NativeHandle, '#');

                await Gui.WaitUntil(() => search.Tree.Selection == file.Matches[1].Item);
                MsaaReader.ReadSelectedChild(search.Tree.NativeHandle, ObjectId.Client)!.Name.Should().Be(line);
                search.Tree.GetItemText(file.Matches[2].Item!.Value).Should().Be(blank);
            });
        } finally {
            await Gui.Run(scope.Dispose);
        }
    }

    [Fact]
    public Task TypingLettersFindsALineByItsText() => SearchWindow.Run(async search => {
        var file = await OpenLines(search, "insert one", "  update two", "insert three", "\tunion");

        foreach (var letter in "uni") {
            KeyPresser.Type(search.Tree.NativeHandle, letter);
        }

        await Gui.WaitUntil(() => search.Tree.Selection == file.Matches[3].Item);
        search.Window.Page.Document.Path.Should().BeNull("nothing opened");
    });

    // A match far down a file that was never opened, as Shift+F4 goes to from the next file.
    [Fact]
    public Task GoingToAMatchMakesItsItemFirstAndTheOthersAroundIt() => SearchWindow.Run(async search => {
        search.Open();
        await Fill(search, 3, 300);
        var file = search.Pane.Results.Files[1];

        search.Pane.Results.Select(file.Matches[250]);

        var root = file.Item!.Value;
        search.Tree.IsExpanded(root).Should().BeTrue();
        search.Tree.IsVisible(file.Matches[250].Item!.Value).Should().BeTrue();
        await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
        search.Tree.GetChildren(root).Select(search.Tree.GetItemText).Should().Equal(Enumerable.Range(1, 300).Select(static line => $"row {line}, line {line}, column 1"));
        search.Tree.IsVisible(file.Matches[250].Item!.Value).Should().BeTrue("the others came above it");
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[250]);
        search.Tree.GetChildrenCount(search.Pane.Results.Files[2].Item!.Value).Should().Be(0);
    });

    /// <summary>A file with a match on its first line.</summary>
    private static SearchFileResult FileOf(string path) => new(path, [new SearchMatch(path, 1, 1, 3, "red")]);

    // A batch's files get their items in turns, and the search may be stopped between two of them.
    [Fact]
    public Task AStoppedSearchLeavesOnlyWhatTheTreeShows() => SearchWindow.Run(async search => {
        search.Open();
        using SlowListener listener = new();
        var results = search.Pane.Results;
        var run = await search.PressEnter();
        // More than a batch of ripgrep's, which a busy computer could show whole before the test looks.
        run.Find([.. Enumerable.Range(0, 1_000).Select(static file => FileOf($"m{file}.cs"))]);
        await Gui.WaitUntil(() => results.Files.Count == 1_000);

        search.Controller.Stop().Should().BeTrue();

        var made = listener.Created;
        var texts = search.FileTexts;
        texts.Count.Should().BeInRange(1, 999);
        await Gui.WaitUntil(() => results.IsSettled);
        listener.Created.Should().Be(made, "no item comes after Stop");
        search.FileTexts.Should().Equal(texts);
        results.Files.Select(SearchResultTree.TextOf).Should().Equal(texts, "F4 goes through the same files");
        results.MatchCount.Should().Be(texts.Count);
        results.HasFile("m999.cs", StringComparison.Ordinal).Should().BeFalse();
        search.Status.Should().Be("The search was stopped.");
    });

    [Fact]
    public Task AFileThatGrewKeepsItsMatchesWhenTheOthersAreDropped() => SearchWindow.Run(async search => {
        search.Open();
        using SlowListener listener = new();
        var results = search.Pane.Results;
        await results.AppendAsync(search.Workspace, [FileOf("a.cs"), FileOf("b.cs")]);
        var opened = results.Files[1].Item!.Value;
        search.Tree.Expand(opened);

        var showing = results.AppendAsync(search.Workspace, [
            .. Enumerable.Range(0, 200).Select(static file => FileOf($"m{file}.cs")),
            new("a.cs", [new("a.cs", 2, 1, 3, "two")]),
            new("b.cs", [new("b.cs", 2, 1, 3, "two")]),
            // A file twice in what waits goes once.
            new("m199.cs", [new("m199.cs", 2, 1, 3, "two")]),
        ]);
        showing.IsCompleted.Should().BeFalse();
        results.DropComing();

        await showing;
        await Gui.WaitUntil(() => results.IsSettled);
        search.FileTexts.Should().StartWith(["a.cs, 2 results", "b.cs, 2 results"]).And.HaveCountLessThan(202);
        search.FileTexts.Should().Equal(results.Files.Select(SearchResultTree.TextOf));
        search.Tree.GetChildrenCount(opened).Should().Be(2, "the user opened it");
        results.MatchCount.Should().Be(results.Files.Sum(static file => file.Matches.Count));

        // A dropped file can be found again.
        await results.AppendAsync(search.Workspace, [FileOf("m199.cs")]);
        search.FileTexts.Should().ContainSingle(static text => text == "m199.cs, 1 result");
    });

    // As the explorer would show them with every folder open: a folder before the files beside it, names without letter case,
    // their numbers as numbers.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(100)]
    public Task EachFileGoesIntoItsPlaceByPath(int batchSize) => SearchWindow.Run(async search => {
        string[] paths = [
            @".github\workflows\ci.yml", @"Docs\guide.md", @"src\App\Ui\a.cs", @"src\App\B.cs", @"src\App\program.cs",
            @"src\App.Tests\a.cs", @"src\a.cs", @"src\file2.cs", @"src\File10.cs", ".gitignore", "a.txt", "README.md", "z.txt",
        ];
        search.Open();
        var results = search.Pane.Results;
        // Always the same, so a failure comes again.
        Random random = new(7);

        foreach (var batch in paths.OrderBy(_ => random.Next()).Chunk(batchSize)) {
            await results.AppendAsync(search.Workspace, [.. batch.Select(FileOf)]);
        }

        results.Files.Select(static file => file.Path).Should().Equal(paths);
        search.FileTexts.Should().Equal(results.Files.Select(SearchResultTree.TextOf));
        // F4's order is the tree's.
        var match = results.FindMatch(null, forward: true).Match;
        foreach (var path in paths) {
            match!.Path.Should().Be(path);
            match = results.FindMatch(match, forward: true).Match;
        }

        match!.Path.Should().Be(paths[0]);
    });

    [Fact]
    public Task FilesThatComeBeforeTheUsersLeaveItWhereItIs() => SearchWindow.Run(async search => {
        search.Open();
        var results = search.Pane.Results;
        await results.AppendAsync(search.Workspace, [.. Enumerable.Range(0, 50).Select(static file => FileOf($"m{file}.cs"))]);
        var tree = search.Tree;
        tree.SetFocus();
        // Scrolled down, as by the user's keys.
        tree.SelectItem(results.Files[30].Item!.Value);
        tree.SelectItem(results.Files[28].Item!.Value);
        var selected = tree.Selection!.Value;
        var bounds = tree.GetBoundingRect(selected, true);

        await results.AppendAsync(search.Workspace, [.. Enumerable.Range(0, 60).Select(static file => FileOf($"a{file}.cs"))]);

        tree.Selection.Should().Be(selected);
        tree.GetItemText(selected).Should().Be("m28.cs, 1 result");
        tree.GetBoundingRect(selected, true).Should().Be(bounds);
        results.Selected!.Name.Should().Be("m28.cs");
        tree.HasFocus.Should().BeTrue();

        // At the top, where Windows shows what comes first.
        tree.SelectItem(results.Files[0].Item!.Value);
        selected = tree.Selection!.Value;
        await results.AppendAsync(search.Workspace, [.. Enumerable.Range(0, 60).Select(static file => FileOf($"0-{file}.txt"))]);
        tree.Selection.Should().Be(selected);
        tree.IsVisible(selected).Should().BeTrue();
    });

    [Fact]
    public Task MoreMatchesOfAnOpenedFileComeAfterItsOthers() => SearchWindow.Run(async search => {
        search.Open();
        var results = search.Pane.Results;
        await results.AppendAsync(search.Workspace, [new("a.cs", [new("a.cs", 1, 1, 3, "one")])]);
        var root = results.Files[0].Item!.Value;
        search.Tree.Expand(root);

        await results.AppendAsync(search.Workspace, [new("a.cs", [new("a.cs", 2, 1, 3, "two"), new("a.cs", 3, 1, 3, "three")])]);
        await Gui.WaitUntil(() => results.IsSettled);
        search.Tree.GetChildren(root).Select(search.Tree.GetItemText).Should().Equal(
            "one, line 1, column 1",
            "two, line 2, column 1",
            "three, line 3, column 1"
        );

        // Closed, it keeps them, and opens with them again.
        search.Tree.Collapse(root);
        search.Tree.Expand(root);
        search.Tree.GetChildrenCount(root).Should().Be(3);
    });

    // The tree that takes the place of another is in every way like it.
    [Fact]
    public Task TheTreeThatTakesThePlaceHasItsNameItsKeysAndItsPlace() => SearchWindow.Run(async search => {
        search.Open();
        await Fill(search, SearchResultTree.RemovedAtOnce + 1, 1);
        var old = search.Tree;
        var bounds = (old.Position, old.Size, old.Style);

        search.Pane.Results.Clear();

        var tree = search.Tree;
        tree.Should().NotBeSameAs(old);
        (tree.Position, tree.Size, tree.Style).Should().Be(bounds);
        old.IsShown.Should().BeFalse();
        var accessible = AccessibilityInfo.Of(tree);
        (accessible.Role, accessible.Name).Should().Be((AccessibleRole.Outline, "Results"));
        search.Pane.SearchButton!.SetFocus();
        await KeyPresser.Post(search.Pane.SearchButton.NativeHandle, KeyPresser.Tab, () => tree.HasFocus);

        await search.Pane.Results.AppendAsync(search.Workspace, [new("a.cs", [new("a.cs", 1, 1, 3, "red")])]);
        SearchResultNode? opened = null;
        // There is no such file.
        search.Window.ShowError = static _ => { };
        search.Pane.Results.OpenRequested += (_, match) => opened = match;
        var file = search.Pane.Results.Files[0];
        tree.SelectItem(file.Item!.Value);
        await KeyPresser.Post(tree.NativeHandle, KeyPresser.Return, () => tree.IsExpanded(file.Item.Value));
        tree.SelectItem(file.Matches[0].Item!.Value);
        await KeyPresser.Post(tree.NativeHandle, KeyPresser.Return, () => opened is not null);
        opened.Should().BeSameAs(file.Matches[0]);
    });
}
