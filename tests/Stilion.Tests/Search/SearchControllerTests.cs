using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Search;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using WxKit;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// A search from its start to its end: what is asked of the workspace, how it ended or why it didn't run, said once, and
/// what stops it. The results come from the test (<see cref="SearchedWorkspace"/>), but for one search with ripgrep.
/// </summary>
public sealed class SearchControllerTests {
    private const string NoFolder = "No folder is open. To open one, use Open Folder on the File menu.";
    private const string Stopped = "The search was stopped.";

    [Fact]
    public Task AsksForWhatTheFieldsSay() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { Excludes = ["**/bin", "*.min.js"] } });
        return SearchWindow.Run(async search => {
            search.Open(@"a\d");
            var pane = search.Pane;
            pane.MatchCaseBox!.IsChecked = true;
            pane.WholeWordBox!.IsChecked = true;
            pane.RegularExpressionBox!.IsChecked = true;
            pane.IncludeField!.ChangeValue(@"*.{cs,ts}, src\App\*.xml");
            pane.ExcludeField!.ChangeValue(@"docs\");

            var run = await search.PressEnter();

            run.Query.Should().BeEquivalentTo(new SearchQuery(@"a\d") {
                MatchCase = true,
                WholeWord = true,
                IsRegularExpression = true,
                Include = ["*.{cs,ts}", "src/App/*.xml"],
                Exclude = ["docs/"],
            });
            run.Excludes.Should().Equal("**/bin", "*.min.js");
        }, settings);
    }

    [Fact]
    public Task SaysTheEndOnceAndNothingBefore() => SearchWindow.Run(async search => {
        search.Open();
        search.Status.Should().BeEmpty();

        var run = await search.PressEnter();
        search.Status.Should().Be("Searching...");
        run.Find("a.cs", 2);
        run.Find(@"src\b.cs", 1);
        await search.WaitForFiles(2);
        search.Announcer.Messages.Should().BeEmpty("results come silently");
        run.End(3, 2);
        await search.WaitForEnd();

        search.Announcer.Announced.Should().Equal(("3 results in 2 files.", AnnouncementPriority.Medium));
        search.Status.Should().Be("3 results in 2 files.");
    });

    public static TheoryData<int, int, bool, string> Ends() => new() {
        { 0, 0, false, "No results." },
        { 1, 1, false, "1 result in 1 file." },
        { 5, 1, false, "5 results in 1 file." },
        { 1234, 21, false, "1,234 results in 21 files." },
        { 20_000, 1, true, "Stopped at 20,000 results in 1 file." },
        { 20_000, 4321, true, "Stopped at 20,000 results in 4,321 files." },
    };

    [Theory]
    [MemberData(nameof(Ends))]
    public Task EachEndHasItsSentence(int results, int files, bool isLimitReached, string sentence) => Gui.Run(() =>
        Describe(InterfaceLanguageScopeOf("en"), results, files, isLimitReached).Should().Be(sentence)
    );

    // Two numbers in one sentence, each with the plural its own number has, in the case it has there.
    [Theory]
    [InlineData("ru", 21, 21, "21 результат в 21 файле.")]
    [InlineData("ru", 22, 3, "22 результата в 3 файлах.")]
    [InlineData("ru", 5, 1, "5 результатов в 1 файле.")]
    [InlineData("uk", 21, 11, "21 результат у 11 файлах.")]
    [InlineData("uk", 25, 1, "25 результатів у 1 файлі.")]
    [InlineData("de", 5, 1, "5 Ergebnisse in 1 Datei.")]
    [InlineData("fr", 1, 1, "1 résultat dans 1 fichier.")]
    [InlineData("he", 1, 1, "תוצאה 1 בקובץ 1.")]
    [InlineData("he", 5, 3, "5 תוצאות ב-3 קבצים.")]
    public Task EachNumberHasItsOwnPlural(string language, int results, int files, string sentence) => Gui.Run(() =>
        Describe(InterfaceLanguageScopeOf(language), results, files, false).Should().Be(sentence)
    );

    [Fact]
    public Task NothingToSearchForIsSaidAndTheResultsGo() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);
        run.End(1, 1);
        await search.WaitForEnd();
        search.Announcer.Clear();
        search.Pane.QueryField!.ChangeValue(String.Empty);

        await search.Controller.SearchAsync();

        search.Announcer.Messages.Should().Equal("Type what to search for.");
        search.Problem.Should().Be("Type what to search for.");
        search.Workspace.Runs.Should().ContainSingle();
        search.FileTexts.Should().BeEmpty();
        search.Status.Should().BeEmpty();
        search.Pane.QueryField.HasFocus.Should().BeTrue();

        // It goes with the next search.
        search.Pane.QueryField.ChangeValue(" ");
        (await search.PressEnter()).Query.Text.Should().Be(" ", "spaces are something to search for");
        search.Problem.Should().BeEmpty();
    });

    [Fact]
    public Task WithNoFolderOpenItSaysSo() => SearchWindow.Run(async search => {
        search.Controller.FindWorkspace = () => search.Window.Workspace;
        search.Open(String.Empty);

        await search.Controller.SearchAsync();

        search.Announcer.Messages.Should().Equal(NoFolder);
        search.Problem.Should().Be(NoFolder);
        search.Pane.QueryField!.HasFocus.Should().BeTrue();
    });

    // The message may be about either, so the sentence blames neither.
    [Fact]
    public Task WhatRipgrepRefusesIsSaidInTheInterfaceLanguageFirst() => SearchWindow.Run(async search => {
        search.Open("(");

        (await search.PressEnter()).Fail(new SearchException("unclosed group"));
        await search.WaitForEnd();

        const string sentence = "There's a mistake in the regular expression or in a file pattern. Ripgrep says: unclosed group";
        search.Announcer.Messages.Should().Equal(sentence);
        search.Problem.Should().Be(sentence);
        search.Status.Should().BeEmpty("it isn't searching anymore");
    });

    [Fact]
    public Task AMissingRipgrepIsToldByItsNotificationAlone() => SearchWindow.Run(async search => {
        const string missing = "Search needs ripgrep, which wasn't found.";
        search.Open();

        (await search.PressEnter()).Fail(new WorkspaceException(WorkspaceError.ToolMissing, @"C:\project", "looked"));
        await search.WaitForEnd();

        search.Announcer.Messages.Should().Equal(missing);
        search.Status.Should().Be(missing);
        search.Window.Notifications.For(search.Window).Should().ContainSingle()
            .Which.Actions.Select(static action => action.Label).Should().Equal("Download &Ripgrep");

        // A search that works takes it away, silently.
        search.Announcer.Clear();
        (await search.PressEnter()).End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
        search.Window.Notifications.For(search.Window).Should().BeEmpty();
    });

    [Fact]
    public Task AnyOtherFailureIsSaidAndKeepsWhatWasFound() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);

        run.Fail(new WorkspaceException(WorkspaceError.Other, @"C:\project", "The pipe broke."));
        await search.WaitForEnd();

        const string sentence = @"Stilion couldn't search C:\project. The log has the details.";
        search.Announcer.Messages.Should().Equal(sentence);
        search.Status.Should().Be(sentence);
        search.FileTexts.Should().ContainSingle();
    });

    [Fact]
    public Task AnotherSearchStopsTheFirstAndDropsWhatItStillHad() => SearchWindow.Run(async search => {
        search.Open();
        var first = await search.PressEnter();
        first.Find("old.cs", 1);
        await search.WaitForFiles(1);

        // Found, and not shown yet.
        first.Find("late.cs", 1);
        search.Pane.QueryField!.ChangeValue("blue");
        var second = await search.PressEnter();
        first.IsCanceled.Should().BeTrue();
        first.Find("later.cs", 1);
        first.End(3, 3);
        second.Find("new.cs", 1);
        second.End(1, 1);
        await search.WaitForEnd();

        second.Query.Text.Should().Be("blue");
        search.FileTexts.Should().Equal("new.cs, 1 result");
        search.Announcer.Messages.Should().Equal("1 result in 1 file.");
        search.Status.Should().Be("1 result in 1 file.");
    });

    [Fact]
    public Task HidingThePanelStopsItAndSaysThatItDid() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);

        search.Window.Commands.Run(CommandId.Panel);
        run.IsCanceled.Should().BeTrue();
        run.Find("b.cs", 1);
        run.End(2, 2);
        search.Window.Commands.Run(CommandId.Search);

        search.Controller.IsRunning.Should().BeFalse();
        // The page that shows it is hidden with the panel.
        search.Announcer.Messages.Should().Equal("The panel is hidden. The search was stopped.");
        search.Status.Should().Be(Stopped);
        search.FileTexts.Should().Equal(["a.cs, 1 result"], "what it found stays");

        // Nothing is under way now.
        search.Announcer.Clear();
        search.Window.Commands.Run(CommandId.Panel);
        search.Announcer.Messages.Should().Equal("The panel is hidden.");
    });

    // The Notifications page takes its place, and the search goes on.
    [Fact]
    public Task AnotherPageOfThePanelDoesntStopIt() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();

        search.Window.BottomPane.Select(NotificationsPane.PageName);
        run.End(0, 0);
        await search.WaitForEnd();

        run.IsCanceled.Should().BeFalse();
        search.Announcer.Messages.Should().Equal("No results.");
    });

    [Fact]
    public Task ClosingTheWindowStopsIt() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);

        search.Window.Destroy();
        // What was found has its turn on the GUI thread after the window began to go.
        run.Find("b.cs", 1);
        await Gui.WaitUntil(() => run.IsCanceled);
        run.End(2, 2);

        await search.WaitForEnd();
        search.Announcer.Messages.Should().BeEmpty();
        // Gui.Run fails the test when anything touched the destroyed controls.
        await Task.Delay(100);
    });

    // Ripgrep's own copy: that the pieces fit, from the folder opened to the tree.
    [Fact]
    public Task SearchesTheOpenFolderWithRipgrep() => Gui.Run(async () => {
        var folder = Directory.CreateTempSubdirectory("stilion-search-").FullName;
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, ripgrep: TestRipgrep.Require());
        try {
            Directory.CreateDirectory(Path.Combine(folder, "src"));
            await File.WriteAllTextAsync(Path.Combine(folder, "src", "a.cs"), "one\n  var red = 1; // red\nred\n");
            await File.WriteAllTextAsync(Path.Combine(folder, "b.txt"), "red\n");
            MainWindowBuilder.ShowInBackground(window);
            (await window.OpenFolderAsync(folder)).Should().BeTrue();
            window.Commands.Run(CommandId.Search);
            window.SearchPane.QueryField!.ChangeValue("red");
            window.SearchPane.IncludeField!.ChangeValue(@"src\*.{cs,ts}");
            announcer.Clear();

            await window.Search.SearchAsync();

            announcer.Messages.Should().Equal("3 results in 1 file.");
            var file = window.SearchPane.Results.Files.Should().ContainSingle().Subject;
            window.SearchPane.Tree!.GetItemText(file.Item!.Value).Should().Be("a.cs, src, 3 results");
            file.Matches.Select(match => window.SearchPane.Tree.GetItemText(window.SearchPane.Results.GetItem(match))).Should().Equal(
                "var red = 1; // red, line 2, column 7",
                "var red = 1; // red, line 2, column 19",
                "red, line 3, column 1"
            );

            window.SearchPane.IncludeField.ChangeValue("*.{cs");
            announcer.Clear();
            await window.Search.SearchAsync();
            announcer.Messages.Should().ContainSingle().Which.Should()
                .StartWith("There's a mistake in the regular expression or in a file pattern. Ripgrep says: error parsing glob");

            // Another folder: these results are of a folder no longer open.
            Directory.CreateDirectory(Path.Combine(folder, "other"));
            (await window.OpenFolderAsync(Path.Combine(folder, "other"))).Should().BeTrue();
            window.SearchPane.Results.Files.Should().BeEmpty();
            window.SearchPane.Tree.IsEmpty.Should().BeTrue();
            window.SearchPane.Problem!.IsShown.Should().BeFalse();
        } finally {
            window.Destroy();
            await Gui.WaitUntil(() => window.IsDisposed);
            Directory.Delete(folder, recursive: true);
        }
    });

    private static Func<IDisposable> InterfaceLanguageScopeOf(string language) => () => new InterfaceLanguageScope(language);

    /// <summary>The sentence in a language, its numbers written as in English.</summary>
    private static string Describe(Func<IDisposable> open, int results, int files, bool isLimitReached) {
        using var scope = open();
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try {
            return SearchController.Describe(new SearchSummary(results, files, isLimitReached));
        } finally {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
