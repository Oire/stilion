using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Search;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Panes;

/// <summary>
/// A file shows a thousand of its results at a time, and after them an item that shows a thousand more: what it says, what
/// Enter on it does, and how the two stay right as results come and go. That none of it is said is
/// <see cref="SearchResultsSilenceTests"/>'s, and F4 past what is shown is <see cref="SearchResultOpeningTests"/>'.
/// </summary>
public sealed class SearchResultRestTests {
    private const string Path = "a.cs";

    private static SearchFileResult Lines(int first, int count) => new(
        Path,
        [.. Enumerable.Range(first, count).Select(static line => new SearchMatch(Path, line, 1, 3, $"row {line}"))]
    );

    /// <summary>
    /// Runs <paramref name="body"/> once a search that goes on has found <paramref name="count"/> results in a.cs and one in
    /// b.cs, a.cs open and shown, and the user on its first result.
    /// </summary>
    private static Task WithOpenFile(int count, Func<SearchWindow, SearchRun, SearchResultNode, Task> body) => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find([Lines(1, count), new SearchFileResult("b.cs", [new SearchMatch("b.cs", 1, 1, 3, "red")])]);
        await search.WaitForFiles(2);
        var file = search.Pane.Results.Files[0];
        search.Tree.SetFocus();
        search.Tree.SelectItem(file.Item!.Value);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.Right);
        await Settle(search);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[0]);
        await body(search, run, file);
    });

    private static Task Settle(SearchWindow search) => Gui.WaitUntil(() => search.Pane.Results.IsSettled);

    /// <summary>The texts of the items under <paramref name="file"/>, in their order.</summary>
    private static List<string> Texts(SearchWindow search, SearchResultNode file) =>
        [.. search.Tree.GetChildren(file.Item!.Value).Select(search.Tree.GetItemText)];

    private static IEnumerable<string> LineTexts(int first, int count) =>
        Enumerable.Range(first, count).Select(static line => $"row {line}, line {line}, column 1");

    /// <summary>Goes to the item for the rest with the user's own key, from the line before it, or from the next file.</summary>
    private static void GoToRest(SearchWindow search, SearchResultNode file) {
        search.Tree.SetFocus();
        search.Tree.SelectItem(search.Pane.Results.Files[1].Item!.Value);
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.UpArrow);
        search.Pane.Results.Selected.Should().BeSameAs(file.Rest);
    }

    /// <summary>Presses Enter on it, and waits until the results it shows are there.</summary>
    private static async Task PressEnterOnRest(SearchWindow search, SearchResultNode file) {
        GoToRest(search, file);
        await KeyPresser.Post(search.Tree.NativeHandle, KeyPresser.Return, () => search.Tree.Selection != file.Rest!.Item);
        await Settle(search);
    }

    [Fact]
    public Task AFileShowsAThousandResultsAndSaysHowManyAreLeft() => WithOpenFile(20_000, (search, _, file) => {
        Texts(search, file).Should().Equal([.. LineTexts(1, 1_000), "Show 1,000 more results, 19,000 left"]);
        search.FileTexts.Should().Equal("a.cs, 20,000 results", "b.cs, 1 result");
        search.Pane.Results.MatchCount.Should().Be(20_001);

        GoToRest(search, file);
        var read = MsaaReader.ReadSelectedChild(search.Tree.NativeHandle, ObjectId.Client)!;
        (read.Role, read.Name).Should().Be((MsaaReader.RoleOutlineItem, "Show 1,000 more results, 19,000 left"));
        (read.State & (MsaaReader.StateExpanded | MsaaReader.StateCollapsed)).Should().Be(0, "nothing is under it");
        return Task.CompletedTask;
    });

    // Up to that many, there's nothing more to show.
    [Theory]
    [InlineData(999, null)]
    [InlineData(1_000, null)]
    [InlineData(1_001, "Show 1 more result")]
    [InlineData(1_300, "Show 300 more results")]
    [InlineData(2_000, "Show 1,000 more results")]
    [InlineData(2_001, "Show 1,000 more results, 1,001 left")]
    public Task ItSaysWhatItShowsAndWhatIsLeft(int count, string? text) => WithOpenFile(count, (search, _, file) => {
        var texts = Texts(search, file);
        texts.Should().HaveCount(Math.Min(count, 1_000) + (text is null ? 0 : 1));
        texts[^1].Should().Be(text ?? $"row {count}, line {count}, column 1");
        return Task.CompletedTask;
    });

    // Three plurals, and a singular with no number.
    [Theory]
    [InlineData("ru", 1_001, "Показать ещё 1 результат")]
    [InlineData("ru", 1_003, "Показать ещё 3 результата")]
    [InlineData("uk", 1_005, "Показати ще 5 результатів")]
    [InlineData("he", 1_001, "הצגת תוצאה אחת נוספת")]
    [InlineData("de", 1_002, "2 weitere Ergebnisse anzeigen")]
    [InlineData("fr", 1_001, "Afficher 1 résultat de plus")]
    public async Task ItSaysSoInTheInterfacesLanguage(string language, int count, string text) {
        var scope = await Gui.Run(() => new InterfaceLanguageScope(language));
        try {
            await Gui.Run(() => {
                SearchResultNode file = new(Path, Path, String.Empty);
                foreach (var match in Lines(1, count).Matches) {
                    file.Add(match);
                }

                SearchResultTree.TextOf(file.Rest!).Should().Be(text);
            });
        } finally {
            await Gui.Run(scope.Dispose);
        }
    }

    [Fact]
    public Task EnterOnItShowsAThousandMoreWithTheUserOnTheFirst() => WithOpenFile(2_300, async (search, _, file) => {
        search.Announcer.Clear();

        await PressEnterOnRest(search, file);

        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[1_000]);
        search.Tree.HasFocus.Should().BeTrue();
        search.Tree.IsVisible(file.Matches[1_000].Item!.Value).Should().BeTrue();
        Texts(search, file).Should().Equal([.. LineTexts(1, 2_000), "Show 300 more results"]);

        // The last ones: nothing is left to show.
        await PressEnterOnRest(search, file);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[2_000]);
        Texts(search, file).Should().Equal(LineTexts(1, 2_300));
        file.Rest!.Item.Should().BeNull();
        search.Announcer.Messages.Should().BeEmpty("the screen reader reads the line by itself");
    });

    // Those that F4 went to are shown already, so they don't count among the thousand.
    [Fact]
    public Task ResultsGoneToAlreadyDontCountAmongTheThousandMore() => WithOpenFile(2_500, async (search, _, file) => {
        foreach (var index in (int[])[1_000, 1_500]) {
            search.Pane.Results.Select(file.Matches[index]);
            await Settle(search);
        }

        Texts(search, file).Should().Equal([
            .. LineTexts(1, 1_001), .. LineTexts(1_501, 1), "Show 1,000 more results, 1,498 left",
        ]);

        await PressEnterOnRest(search, file);

        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[1_001]);
        Texts(search, file).Should().Equal([.. LineTexts(1, 2_002), "Show 498 more results"]);
    });

    [Fact]
    public Task TheArrowsGoPastItAndShowNothing() => WithOpenFile(1_500, async (search, _, file) => {
        var tree = search.Tree;
        tree.SelectItem(file.Matches[999].Item!.Value);

        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.DownArrow);
        search.Pane.Results.Selected.Should().BeSameAs(file.Rest);
        // As on a line, there's nothing to open.
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.Right);
        search.Pane.Results.Selected.Should().BeSameAs(file.Rest);
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.DownArrow);
        search.Pane.Results.Selected!.Name.Should().Be("b.cs");
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.UpArrow);
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.UpArrow);

        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[999]);
        await Settle(search);
        tree.GetChildrenCount(file.Item!.Value).Should().Be(1_001);
    });

    // While the search goes on: last, with its number up to date, but for a user who is on it.
    [Fact]
    public Task ResultsThatComeKeepItLastWithItsNumber() => WithOpenFile(900, async (search, run, file) => {
        Texts(search, file).Should().Equal(LineTexts(1, 900));

        run.Find([Lines(901, 200)]);
        await Gui.WaitUntil(() => file.Matches.Count == 1_100);
        await Settle(search);
        Texts(search, file).Should().Equal([.. LineTexts(1, 1_000), "Show 100 more results"]);

        run.Find([Lines(1_101, 1_200)]);
        await Gui.WaitUntil(() => file.Matches.Count == 2_300);
        await Settle(search);
        Texts(search, file).Should().Equal([.. LineTexts(1, 1_000), "Show 1,000 more results, 1,300 left"]);

        GoToRest(search, file);
        run.Find([Lines(2_301, 100)]);
        await Gui.WaitUntil(() => file.Matches.Count == 2_400);
        await Settle(search);
        Texts(search, file)[^1].Should().Be("Show 1,000 more results, 1,300 left", "the user is on it");
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.UpArrow);
        await Gui.WaitUntil(() => Texts(search, file)[^1] == "Show 1,000 more results, 1,400 left");

        // Stopped, it still shows what was found.
        search.Controller.Stop().Should().BeTrue();
        await PressEnterOnRest(search, file);
        Texts(search, file).Should().Equal([.. LineTexts(1, 2_000), "Show 400 more results"]);
    });

    // Asked for while only some of them were there, the thousand fills up by itself.
    [Fact]
    public Task AThousandAskedForEarlyFillsUpAsResultsCome() => WithOpenFile(1_300, async (search, run, file) => {
        await PressEnterOnRest(search, file);
        Texts(search, file).Should().Equal(LineTexts(1, 1_300));

        run.Find([Lines(1_301, 1_000)]);
        await Gui.WaitUntil(() => file.Matches.Count == 2_300);
        await Settle(search);

        Texts(search, file).Should().Equal([.. LineTexts(1, 2_000), "Show 300 more results"]);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[1_000]);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ItGoesWithTheResults(bool isOnIt) => WithOpenFile(1_500, async (search, _, file) => {
        var old = search.Tree;
        if (isOnIt) {
            GoToRest(search, file);
        }

        search.Pane.Results.Clear();

        search.Tree.Should().NotBeSameAs(old);
        search.Tree.IsEmpty.Should().BeTrue();
        search.Tree.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected.Should().BeNull();
        await Gui.WaitUntil(() => old.IsDisposed);
        await Settle(search);

        // The next search's file starts again from its first thousand.
        await search.Pane.Results.AppendAsync(search.Workspace, [Lines(1, 1_200)]);
        var next = search.Pane.Results.Files[0];
        search.Tree.Expand(next.Item!.Value);
        await Settle(search);
        Texts(search, next).Should().Equal([.. LineTexts(1, 1_000), "Show 200 more results"]);
    });

    // What made the arrows slow: JAWS asks four questions about each result beside the user's, at every key.
    [Fact]
    public Task AKeyAsksAboutNoMoreThanWhatIsShown() => WithOpenFile(20_000, async (search, _, file) => {
        using PositionListener listener = new(search.Tree.NativeHandle);

        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);

        listener.Questions.Should().Be(PositionListener.QuestionsPerItem * 1_001);

        // Nor beside a result far down, which F4 went to.
        search.Window.Tabs.FocusCurrent();
        search.Pane.Results.Select(file.Matches[15_000]);
        await Settle(search);
        search.Tree.SetFocus();
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[15_000]);
        listener.Questions.Should().Be(PositionListener.QuestionsPerItem * 1_002);
        listener.Clear();
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.UpArrow);
        search.Pane.Results.Selected.Should().BeSameAs(file.Matches[999]);
        listener.Questions.Should().Be(PositionListener.QuestionsPerItem * 1_002);
    });
}
