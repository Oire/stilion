using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Search;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Panes;
using WxKit;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// A search that starts by itself once the user stops typing for a moment: when it does, that it never comes twice, and that
/// nothing of an older one talks over the keys.
/// </summary>
/// <remarks>The pause is over when the test says so (<see cref="SearchWindow.Typing"/>), never by a clock, but in the first test.</remarks>
public sealed class SearchAsYouTypeTests {
    private const string Cleared = "Search cleared.";
    private const string NoText = "Type what to search for.";

    /// <summary>Puts <paramref name="text"/> in the field as typing does, which tells of the change.</summary>
    private static void Type(SearchWindow search, string text) => search.Pane.QueryField!.Value = text;

    /// <summary>The user has stopped typing for a moment.</summary>
    private static void StopTyping(SearchWindow search) {
        search.Typing.Fire().Should().BeTrue("a change of a field starts the pause");
        search.Typing.LastDelay.Should().Be(SearchController.TypingPause);
    }

    /// <summary>The user stops typing: waits for the search that starts.</summary>
    private static async Task<SearchRun> Pause(SearchWindow search) {
        var before = search.Workspace.Runs.Count;
        StopTyping(search);
        await Gui.WaitUntil(() => search.Workspace.Runs.Count > before);
        return search.Workspace.Runs[^1];
    }

    /// <summary>
    /// The user does nothing for a while: the pause ends, if there still is one, and no search starts. One that did would be
    /// under way at once, and the one before it stopped.
    /// </summary>
    private static void PauseInVain(SearchWindow search) {
        var (runs, isRunning) = (search.Workspace.Runs, search.Controller.IsRunning);

        search.Typing.Fire();

        search.Typing.IsRunning.Should().BeFalse("nothing is to come");
        search.Controller.IsRunning.Should().Be(isRunning);
        if (isRunning) {
            runs[^1].IsCanceled.Should().BeFalse();
        }

        search.Workspace.Runs.Should().HaveCount(runs.Count);
    }

    /// <summary>Gives what a search that was stopped still finds the time to come to the page, where nothing of it may.</summary>
    private static Task LetItCome() => Task.Delay(100);

    /// <summary>A search for "red", typed, that found a match in each of <paramref name="files"/> files and ended.</summary>
    private static async Task Find(SearchWindow search, int files = 2) {
        search.Open(String.Empty);
        Type(search, "red");
        var run = await Pause(search);
        run.Find([.. Enumerable.Range(0, files).Select(static file => $"a{file}.cs").Select(static path =>
            new SearchFileResult(path, [new SearchMatch(path, 1, 1, 3, "red")]))]);
        run.End(files, files);
        await search.WaitForEnd();
        search.FileTexts.Should().HaveCount(files);
        search.Announcer.Clear();
    }

    /// <summary>The page is as before the first search, and F4 says so.</summary>
    private static void ShouldBeClear(SearchWindow search) {
        search.Controller.IsRunning.Should().BeFalse();
        search.Pane.Results.Files.Should().BeEmpty();
        search.Pane.Results.MatchCount.Should().Be(0);
        search.FileTexts.Should().BeEmpty();
        search.Status.Should().BeEmpty();
        search.Problem.Should().BeEmpty();
        search.Pane.IsSearchingShown.Should().BeFalse();
        search.Announcer.Clear();
        foreach (var command in (CommandId[])[CommandId.NextSearchResult, CommandId.PreviousSearchResult]) {
            search.Window.Commands.Run(command);
        }

        search.Announcer.Messages.Should().Equal("No search results.", "No search results.");
        search.Announcer.Clear();
    }

    private static SettingsService Off() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { SearchAsYouType = false } });
        return settings;
    }

    // The real timer.
    [Fact]
    public Task ItStartsOnceTypingPausesAndSaysItsEnd() => SearchWindow.Run(async search => {
        search.Controller.TypingTimer = new DelayTimer();
        search.Open(String.Empty);
        var field = search.Pane.QueryField!;
        KeyPresser.Type(field.NativeHandle, 'r');
        KeyPresser.Type(field.NativeHandle, 'e');
        KeyPresser.Type(field.NativeHandle, 'd');
        search.Controller.TypingTimer.IsRunning.Should().BeTrue();
        search.Controller.IsRunning.Should().BeFalse("the user may go on typing");

        await Gui.WaitUntil(() => search.Workspace.Runs.Count > 0);
        var run = search.Workspace.Runs[0];

        run.Query.Text.Should().Be("red", "not each letter starts one");
        search.Workspace.Runs.Should().ContainSingle();
        search.Announcer.Messages.Should().BeEmpty();
        run.Find("a.cs", 2);
        run.End(2, 1);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("2 results in 1 file.");
        field.HasFocus.Should().BeTrue();
        (field.SelectionStart, field.SelectionLength).Should().Be((3, 0));
    });

    [Fact]
    public Task AnyFieldOrCheckBoxStartsItAndStopsTheOneBefore() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var before = await Pause(search);

        // The box toggles as the user's Space does.
        search.Pane.MatchCaseBox!.SetFocus();
        KeyPresser.PressKey(search.Pane.MatchCaseBox.NativeHandle, ' ');
        search.Pane.MatchCaseBox.IsChecked.Should().BeTrue();
        var run = await Pause(search);
        before.IsCanceled.Should().BeTrue();
        run.Query.MatchCase.Should().BeTrue();

        search.Pane.IncludeField!.Value = "*.cs";
        (await Pause(search)).Query.Include.Should().Equal("*.cs");
        search.Pane.ExcludeField!.Value = "docs/";
        (await Pause(search)).Query.Exclude.Should().Equal("docs/");
        run.IsCanceled.Should().BeTrue();
        search.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task ASingleCharacterStartsNothingAndSaysNothing() => SearchWindow.Run(async search => {
        await Find(search);
        search.Pane.ShowProblem("It was about what was there before.");

        Type(search, "r");
        PauseInVain(search);

        search.Workspace.Runs.Should().ContainSingle();
        search.Announcer.Messages.Should().BeEmpty();
        search.Problem.Should().BeEmpty();
        search.FileTexts.Should().HaveCount(2, "the results stay");

        // Enter asks for it all the same.
        (await search.PressEnter()).Query.Text.Should().Be("r");
    });

    // Its results would go on coming for a text that's no longer there. Whoever asked for it doesn't want it anymore.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASingleCharacterLeftStopsTheSearchAndSaysNothing(bool isAsked) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = isAsked ? await search.PressEnter() : await Pause(search);
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);

        Type(search, "r");
        run.IsCanceled.Should().BeFalse("they may go on typing");
        StopTyping(search);

        search.Controller.IsRunning.Should().BeFalse();
        run.IsCanceled.Should().BeTrue();
        run.Find("b.cs", 1);
        run.End(2, 2);
        await LetItCome();
        search.FileTexts.Should().Equal("a.cs, 1 result");
        search.Status.Should().Be("The search was stopped.");
        search.Workspace.Runs.Should().ContainSingle();
        search.Announcer.Messages.Should().BeEmpty();

        // The page doesn't have all of its results.
        Type(search, "red");
        (await Pause(search)).Query.Text.Should().Be("red");
    });

    // The tree of many results is another one after.
    [Theory]
    [InlineData(2)]
    [InlineData(SearchResultTree.RemovedAtOnce + 10)]
    public Task EmptyingTheFieldClearsTheSearchAndSaysSoOnce(int files) => SearchWindow.Run(async search => {
        await Find(search, files);
        var field = search.Pane.QueryField!;

        Type(search, String.Empty);
        search.FileTexts.Should().HaveCount(files, "they may go on typing");
        StopTyping(search);
        search.Announcer.Messages.Should().Equal(Cleared);
        PauseInVain(search);
        await LetItCome();

        search.Announcer.Messages.Should().Equal(Cleared);
        field.HasFocus.Should().BeTrue();
        ShouldBeClear(search);

        // There's nothing to clear anymore, whatever changes.
        search.Pane.IncludeField!.Value = "*.cs";
        PauseInVain(search);
        search.Pane.IncludeField.Value = String.Empty;
        Type(search, "r");
        Type(search, String.Empty);
        PauseInVain(search);
        search.Announcer.Messages.Should().BeEmpty();

        // The page has none of its results.
        Type(search, "red");
        var run = await Pause(search);
        run.Query.Text.Should().Be("red");
        run.Find("b.cs", 1);
        run.End(1, 1);
        await search.WaitForEnd();
        search.FileTexts.Should().Equal("b.cs, 1 result");
        search.Announcer.Messages.Should().Equal("1 result in 1 file.");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EmptyingTheFieldStopsTheSearchUnderWayAndTakesItAway(bool isAsked) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = isAsked ? await search.PressEnter() : await Pause(search);
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);
        search.Controller.Progress.Show(SearchProgress.LongAfter);
        search.Pane.IsSearchingShown.Should().BeTrue();

        Type(search, String.Empty);
        run.IsCanceled.Should().BeFalse("they may go on typing");
        StopTyping(search);

        search.Controller.IsRunning.Should().BeFalse();
        run.IsCanceled.Should().BeTrue();
        run.Find("b.cs", 1);
        run.End(2, 2);
        await LetItCome();
        search.Announcer.Messages.Should().Equal(Cleared);
        search.Workspace.Runs.Should().ContainSingle();
        ShouldBeClear(search);
    });

    // With no result to take away, what the page says of the search goes.
    [Theory]
    [InlineData("none")]
    [InlineData("mistake")]
    [InlineData("failure")]
    public Task EmptyingTheFieldTakesAwayWhatTheSearchSaid(string end) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "(red");
        var run = await Pause(search);
        switch (end) {
            case "none":
                run.End(0, 0);
                break;
            case "mistake":
                run.Fail(new SearchException("unclosed group"));
                break;
            default:
                run.Fail(new WorkspaceException(WorkspaceError.Other, @"C:\project", "The pipe broke."));
                break;
        }

        await search.WaitForEnd();
        (search.Status + search.Problem).Should().NotBeEmpty();
        search.Announcer.Clear();

        Type(search, String.Empty);
        StopTyping(search);

        search.Announcer.Messages.Should().Equal(Cleared);
        ShouldBeClear(search);
    });

    // What the session brought back was never searched for, nor was anything without a folder.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task EmptyingTheFieldWithNothingSearchedForSaysNothing(bool hasFolder) => SearchWindow.Run(async search => {
        search.Pane.State = new() { Text = "red" };
        search.Window.Commands.Run(CommandId.Search);
        if (!hasFolder) {
            search.Controller.FindWorkspace = static () => null;
            Type(search, "blue");
            StopTyping(search);
            search.Problem.Should().NotBeEmpty();
        }

        Type(search, String.Empty);
        PauseInVain(search);

        search.Announcer.Messages.Should().BeEmpty();
        ShouldBeClear(search);
    });

    // A mistake that a single character took away already leaves nothing to clear.
    [Fact]
    public Task AMistakeGoneAlreadyIsNotClearedAgain() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "(r");
        (await Pause(search)).Fail(new SearchException("unclosed group"));
        await search.WaitForEnd();
        Type(search, "(");
        StopTyping(search);
        search.Problem.Should().BeEmpty();

        Type(search, String.Empty);
        PauseInVain(search);

        search.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task EmptyingTheFieldAndTypingOnClearsNothingOfItsOwn() => SearchWindow.Run(async search => {
        await Find(search);

        Type(search, String.Empty);
        Type(search, "red");
        PauseInVain(search);
        search.FileTexts.Should().HaveCount(2);
        search.Workspace.Runs.Should().ContainSingle("the results are there");
        search.Announcer.Messages.Should().BeEmpty();

        Type(search, String.Empty);
        Type(search, "blue");
        (await Pause(search)).End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    });

    // They went to the results before the pause had passed: told, and still in the tree, be it another one.
    [Theory]
    [InlineData(2)]
    [InlineData(SearchResultTree.RemovedAtOnce + 10)]
    public Task AUserInTheResultsIsToldAsTheyGoAndStaysInTheTree(int files) => SearchWindow.Run(async search => {
        await Find(search, files);

        Type(search, String.Empty);
        search.Tree.SetFocus();
        KeyPresser.PressKey(search.Tree.NativeHandle, KeyPresser.DownArrow);
        search.Pane.Results.Selected.Should().NotBeNull();
        StopTyping(search);

        search.Announcer.Messages.Should().Equal(Cleared);
        search.Tree.HasFocus.Should().BeTrue();
        search.Pane.Results.Selected.Should().BeNull();
        ShouldBeClear(search);
        search.Tree.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task AnotherFolderTakesTheResultsBeforeThePauseAndNothingIsSaid() => SearchWindow.Run(async search => {
        await Find(search);

        Type(search, String.Empty);
        search.Controller.Forget();
        PauseInVain(search);

        search.Announcer.Messages.Should().BeEmpty();
        ShouldBeClear(search);
    });

    // The typing pause, which would have cleared it, ends with the panel.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task HidingThePanelAsTheFieldIsEmptiedClearsTheSearch(bool hasEnded) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = await Pause(search);
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);
        if (hasEnded) {
            run.End(1, 1);
            await search.WaitForEnd();
            search.Announcer.Clear();
        }

        Type(search, String.Empty);
        search.Window.Commands.Run(CommandId.Panel);

        run.IsCanceled.Should().Be(!hasEnded);
        string[] said = [hasEnded ? "The panel is hidden. Search cleared." : "The panel is hidden. The search was stopped. Search cleared."];
        search.Announcer.Messages.Should().Equal(said);
        search.Window.Editor.HasFocus.Should().BeTrue();
        PauseInVain(search);
        search.Announcer.Messages.Should().Equal(said, "it's said once");
        ShouldBeClear(search);

        // Nothing is left to clear.
        search.Window.Commands.Run(CommandId.Search);
        Type(search, "r");
        Type(search, String.Empty);
        search.Window.Commands.Run(CommandId.Panel);
        search.Announcer.Messages.Should().Equal("The panel is hidden.");
    });

    [Fact]
    public Task StopAsTheFieldIsEmptiedClearsTheSearch() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = await Pause(search);
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);
        search.Controller.Progress.Show(SearchProgress.LongAfter);

        Type(search, String.Empty);
        search.Pane.SearchButton!.SetFocus();
        search.Pane.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeTrue();

        run.IsCanceled.Should().BeTrue();
        search.Announcer.Messages.Should().Equal("The search was stopped. Search cleared.");
        search.Pane.SearchButton.HasFocus.Should().BeTrue();
        PauseInVain(search);
        search.Announcer.Messages.Should().ContainSingle();
        ShouldBeClear(search);
    });

    // Only an empty field clears: another text is one to come back to, and with the setting off only Enter does it.
    [Theory]
    [InlineData("blue", true)]
    [InlineData("", false)]
    public Task HidingThePanelOtherwiseKeepsTheResults(string text, bool isOn) => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);
        run.End(1, 1);
        await search.WaitForEnd();
        search.Announcer.Clear();

        Type(search, text);
        search.Window.Commands.Run(CommandId.Panel);

        search.Announcer.Messages.Should().Equal("The panel is hidden.");
        search.FileTexts.Should().ContainSingle();
    }, isOn ? null : Off());

    // Enter comes before the typing pause, and what it says is enough.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EnterWithTheFieldEmptyClearsTheSearchAndAsksForText(bool hasEnded) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = await Pause(search);
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);
        if (hasEnded) {
            run.End(1, 1);
            await search.WaitForEnd();
            search.Announcer.Clear();
        }

        Type(search, String.Empty);
        await search.Controller.SearchAsync();
        PauseInVain(search);

        run.IsCanceled.Should().Be(!hasEnded);
        search.Announcer.Messages.Should().Equal(NoText);
        search.Problem.Should().Be(NoText);
        search.Pane.QueryField!.HasFocus.Should().BeTrue();

        // That goes as they type, and wasn't of a search.
        Type(search, "r");
        Type(search, String.Empty);
        StopTyping(search);
        search.Problem.Should().BeEmpty();
        search.Announcer.Messages.Should().ContainSingle();
        ShouldBeClear(search);
    });

    // Only Enter searches for a single character.
    [Fact]
    public Task ASingleCharacterTypedOnAndTakenBackKeepsItsSearch() => SearchWindow.Run(async search => {
        search.Open("r");
        var run = await search.PressEnter();

        Type(search, "re");
        Type(search, "r");
        PauseInVain(search);

        run.IsCanceled.Should().BeFalse();
        run.End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task EnterSearchesAtOnceAndNoneComesAfterIt(bool withEnter) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");

        if (withEnter) {
            await search.PressEnter();
        } else {
            _ = search.Controller.SearchAsync();
            await Gui.WaitUntil(() => search.Workspace.Runs.Count == 1);
        }

        PauseInVain(search);
        search.Workspace.Runs.Should().ContainSingle();
        search.Workspace.Runs[0].IsCanceled.Should().BeFalse();
    });

    // The user presses Enter out of habit, with the search under way already.
    [Fact]
    public Task EnterDuringTheSameSearchTakesItOver() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "(red");
        var run = await Pause(search);

        var asked = search.Controller.SearchAsync();
        await Task.Delay(50);
        asked.IsCompleted.Should().BeFalse();
        run.IsCanceled.Should().BeFalse();
        run.Fail(new SearchException("unclosed group"));
        await asked;

        search.Workspace.Runs.Should().ContainSingle();
        search.Announcer.Messages.Should().ContainSingle("they asked for it").Which.Should().EndWith("unclosed group");

        // Once it has ended, Enter searches again, as the files may have changed.
        await search.PressEnter();
        search.Workspace.Runs.Should().HaveCount(2);
    });

    [Fact]
    public Task AnUnfinishedPatternIsShownAndNotSaidUntilEnterAsks() => SearchWindow.Run(async search => {
        const string problem = "There's a mistake in the regular expression or in a file pattern. Ripgrep says: unclosed group";
        search.Open(String.Empty);
        search.Pane.RegularExpressionBox!.IsChecked = true;
        Type(search, "(re");
        (await Pause(search)).Fail(new SearchException("unclosed group"));
        await search.WaitForEnd();

        search.Problem.Should().Be(problem);
        search.Status.Should().BeEmpty();
        search.Announcer.Messages.Should().BeEmpty();

        (await search.PressEnter()).Fail(new SearchException("unclosed group"));
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal(problem);

        // Finished, it goes.
        search.Announcer.Clear();
        Type(search, "(re)");
        var run = await Pause(search);
        search.Problem.Should().BeEmpty();
        run.End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    });

    // The end of the older search, its number so far and its failure: none of it comes while they hear their keys.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task NothingOfAnOlderTextIsSaidAsTheUserTypesOn(bool isAsked, bool fails) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "re");
        var older = isAsked ? await search.PressEnter() : await Pause(search);
        older.Find("a.cs", 3);
        await search.WaitForFiles(1);

        Type(search, "red");
        search.Controller.Progress.Show(SearchProgress.SaidAfter);
        if (fails) {
            older.Fail(new WorkspaceException(WorkspaceError.Other, @"C:\project", "The pipe broke."));
        } else {
            older.End(3, 1);
        }

        await search.WaitForEnd();
        search.Announcer.Messages.Should().BeEmpty();
        search.Status.Should().NotBeEmpty("it's there to be read");

        var run = await Pause(search);
        run.Query.Text.Should().Be("red");
        run.End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    });

    [Fact]
    public Task TakingBackWhatWasTypedGivesTheEndThatCameMeanwhile() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = await Pause(search);
        run.Find("a.cs", 1);

        Type(search, "redd");
        run.End(1, 1);
        await search.WaitForEnd();
        Type(search, "red");
        StopTyping(search);

        search.Announcer.Messages.Should().Equal("1 result in 1 file.");
        search.Workspace.Runs.Should().ContainSingle("the results are there");

        // Said once.
        Type(search, "redd");
        Type(search, "red");
        PauseInVain(search);
        search.Announcer.Messages.Should().ContainSingle();
        search.Workspace.Runs.Should().ContainSingle();
    });

    [Fact]
    public Task CtrlShiftFWithASelectionSearchesForIt() => SearchWindow.Run(async search => {
        search.Window.Page.SetText("var red = 1;");
        search.Window.Editor.Select(4..7);

        search.Window.Commands.Run(CommandId.Search);
        var run = await Pause(search);
        run.Query.Text.Should().Be("red");
        run.End(1, 1);
        await search.WaitForEnd();

        // The same again is there already.
        search.Window.Tabs.FocusCurrent();
        search.Window.Commands.Run(CommandId.Search);
        PauseInVain(search);
        search.Workspace.Runs.Should().ContainSingle();
    });

    [Fact]
    public Task WithoutAFolderItIsShownAndNotSaid() => SearchWindow.Run(async search => {
        search.Controller.FindWorkspace = static () => null;
        search.Open(String.Empty);
        Type(search, "red");

        await search.Controller.SearchTypedAsync();

        search.Problem.Should().StartWith("No folder is open.");
        search.Announcer.Messages.Should().BeEmpty();
    });

    // Each pause would say it again.
    [Fact]
    public Task AFailureIsToldOnceUntilEnterAsksOrASearchWorks() => SearchWindow.Run(async search => {
        (WorkspaceError Error, string Sentence)[] failures = [
            (WorkspaceError.ToolMissing, "Search needs ripgrep, which wasn't found."),
            (WorkspaceError.Other, @"Stilion couldn't search C:\project. The log has the details."),
        ];
        search.Open(String.Empty);
        foreach (var (error, sentence) in failures) {
            WorkspaceException failure = new(error, @"C:\project", "looked");
            search.Announcer.Clear();
            foreach (var text in (string[])["re", "red"]) {
                Type(search, text);
                (await Pause(search)).Fail(failure);
                await search.WaitForEnd();
                // The user has seen to it.
                search.Window.Notifications.Clear(search.Window);
            }

            search.Announcer.Messages.Should().Equal(sentence);
            search.Status.Should().Be(sentence);
            (await search.PressEnter()).Fail(failure);
            await search.WaitForEnd();
            search.Announcer.Messages.Should().Equal(sentence, sentence);

            Type(search, "blue");
            (await Pause(search)).End(0, 0);
            await search.WaitForEnd();
            Type(search, "green");
            (await Pause(search)).Fail(failure);
            await search.WaitForEnd();
            search.Announcer.Messages.Should().Equal(sentence, sentence, "No results.", sentence);
        }
    });

    [Fact]
    public Task AFailureWhileTheUserTypesOnIsToldByTheNextSearch() => SearchWindow.Run(async search => {
        WorkspaceException missing = new(WorkspaceError.ToolMissing, @"C:\project", "looked");
        search.Open(String.Empty);
        Type(search, "red");
        var older = await Pause(search);
        Type(search, "redd");
        older.Fail(missing);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().BeEmpty();

        // Back to what the older one was for.
        Type(search, "red");
        (await Pause(search)).Fail(missing);
        await search.WaitForEnd();

        search.Announcer.Messages.Should().Equal("Search needs ripgrep, which wasn't found.");
        search.Window.Notifications.For(search.Window).Should().ContainSingle();
    });

    // The page has only what it had found by then, or nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheSameTextAfterAStoppedSearchSearchesAgain(bool withButton) => SearchWindow.Run(async search => {
        search.Window.Page.SetText("var red = 1;");
        search.Window.Editor.Select(4..7);
        search.Window.Commands.Run(CommandId.Search);
        var stopped = await Pause(search);
        stopped.Find("a.cs", 1);
        await search.WaitForFiles(1);

        if (withButton) {
            // The button is Stop once the search has taken long.
            search.Controller.Progress.Show(SearchProgress.LongAfter);
            search.Pane.SearchButton!.SetFocus();
            search.Pane.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeTrue();
        } else {
            search.Window.Commands.Run(CommandId.Panel);
        }

        stopped.IsCanceled.Should().BeTrue();
        PauseInVain(search);
        search.Workspace.Runs.Should().ContainSingle("none starts until the user types again");
        search.Announcer.Clear();

        if (withButton) {
            Type(search, String.Empty);
            Type(search, "red");
        } else {
            search.Window.Tabs.FocusCurrent();
            search.Window.Commands.Run(CommandId.Search);
        }

        var run = await Pause(search);
        run.Query.Text.Should().Be("red");
        run.Find("a.cs", 1);
        run.Find("b.cs", 1);
        run.End(2, 2);
        await search.WaitForEnd();
        search.FileTexts.Should().HaveCount(2);
        search.Announcer.Messages.Should().Equal("2 results in 2 files.");
    });

    // "Ripgrep is ready. Search again.", with the same word selected still.
    [Theory]
    [InlineData(WorkspaceError.ToolMissing)]
    [InlineData(WorkspaceError.Other)]
    public Task TheSameSelectionAfterAToldFailureSearchesAgain(WorkspaceError error) => SearchWindow.Run(async search => {
        WorkspaceException failure = new(error, @"C:\project", "looked");
        search.Window.Page.SetText("var red = 1;");
        search.Window.Editor.Select(4..7);
        search.Window.Commands.Run(CommandId.Search);
        (await Pause(search)).Fail(failure);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().ContainSingle();
        var told = search.Status;
        search.Announcer.Clear();

        // It still fails: shown, and not said again.
        search.Window.Tabs.FocusCurrent();
        search.Window.Commands.Run(CommandId.Search);
        (await Pause(search)).Fail(failure);
        await search.WaitForEnd();
        search.Status.Should().Be(told);
        search.Announcer.Messages.Should().BeEmpty();

        search.Window.Tabs.FocusCurrent();
        search.Window.Commands.Run(CommandId.Search);
        (await Pause(search)).End(0, 0);
        await search.WaitForEnd();
        search.Status.Should().Be("No results.");
        search.Announcer.Messages.Should().Equal("No results.");
    });

    [Fact]
    public Task AWrongPatternTypedAgainShowsItsMistakeAgain() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        search.Pane.RegularExpressionBox!.IsChecked = true;
        Type(search, "[a");
        (await Pause(search)).Fail(new SearchException("unclosed character class"));
        await search.WaitForEnd();
        var problem = search.Problem;
        problem.Should().EndWith("unclosed character class");

        Type(search, "[");
        await search.Controller.SearchTypedAsync();
        search.Problem.Should().BeEmpty();
        Type(search, "[a");
        (await Pause(search)).Fail(new SearchException("unclosed character class"));
        await search.WaitForEnd();

        search.Problem.Should().Be(problem);
        search.Announcer.Messages.Should().BeEmpty("they may not have finished");
    });

    [Fact]
    public Task HidingThePanelWhileTypingStartsNothing() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");

        search.Window.Commands.Run(CommandId.Panel);
        PauseInVain(search);

        search.Workspace.Runs.Should().BeEmpty();
        search.Announcer.Messages.Should().Equal("The panel is hidden.");
    });

    [Fact]
    public Task ClosingTheWindowWhileTypingStartsNothing() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");

        search.Window.Destroy();
        await Gui.WaitUntil(() => search.Window.IsDisposed);

        search.Typing.IsDisposed.Should().BeTrue();
        PauseInVain(search);
        search.Workspace.Runs.Should().BeEmpty();
    });

    [Fact]
    public Task WithTheSettingOffOnlyTheUserStartsIt() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        search.Pane.WholeWordBox!.IsChecked = true;
        PauseInVain(search);
        search.Workspace.Runs.Should().BeEmpty();

        // They asked for it, and no other comes: its end is said whatever they type.
        var run = await search.PressEnter();
        Type(search, "blue");
        run.End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    }, Off());

    [Fact]
    public Task WithTheSettingOffAnEmptyFieldClearsNothingUntilEnter() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);
        run.End(1, 1);
        await search.WaitForEnd();
        search.Announcer.Clear();

        Type(search, String.Empty);
        PauseInVain(search);
        search.Announcer.Messages.Should().BeEmpty();
        search.FileTexts.Should().ContainSingle();
        search.Status.Should().Be("1 result in 1 file.");

        await search.Controller.SearchAsync();
        search.Announcer.Messages.Should().Equal(NoText);
        search.Problem.Should().Be(NoText);
        search.FileTexts.Should().BeEmpty();
        search.Status.Should().BeEmpty();
    }, Off());

    [Fact]
    public Task TurningTheSettingOffStopsTheOneToCome() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var settings = search.Window.Settings;

        settings.Update(settings.Current with { Files = settings.Current.Files with { SearchAsYouType = false } });
        PauseInVain(search);

        search.Workspace.Runs.Should().BeEmpty();
    });

    // What the session brought back is no typing.
    [Fact]
    public Task TheFieldsOfTheSessionStartNothing() => SearchWindow.Run(async search => {
        search.Pane.State = new() { Text = "red", MatchCase = true, Include = "*.cs" };
        search.Window.Commands.Run(CommandId.Search);
        PauseInVain(search);

        search.Pane.QueryField!.Value.Should().Be("red");
        search.Workspace.Runs.Should().BeEmpty();
    });
}
