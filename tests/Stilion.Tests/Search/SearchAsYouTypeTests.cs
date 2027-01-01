using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Search;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui.Commands;
using WxKit;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// A search that starts by itself once the user stops typing for a moment: when it does, that it never comes twice, and that
/// nothing of an older one talks over the keys. Some tests wait for the pause, and others say that it's over
/// (<see cref="SearchController.SearchTypedAsync"/>).
/// </summary>
public sealed class SearchAsYouTypeTests {
    /// <summary>Long enough for a search to have started by itself, if it were to.</summary>
    private static readonly TimeSpan Longer = SearchController.TypingPause + TimeSpan.FromMilliseconds(300);

    /// <summary>Puts <paramref name="text"/> in the field as typing does, which tells of the change.</summary>
    private static void Type(SearchWindow search, string text) => search.Pane.QueryField!.Value = text;

    /// <summary>The user stops typing: waits for the search that starts.</summary>
    private static async Task<SearchRun> Pause(SearchWindow search) {
        var before = search.Workspace.Runs.Count;
        await Gui.WaitUntil(() => search.Workspace.Runs.Count > before);
        return search.Workspace.Runs[^1];
    }

    private static SettingsService Off() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { SearchAsYouType = false } });
        return settings;
    }

    [Fact]
    public Task ItStartsOnceTypingPausesAndSaysItsEnd() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        var field = search.Pane.QueryField!;
        KeyPresser.Type(field.NativeHandle, 'r');
        KeyPresser.Type(field.NativeHandle, 'e');
        KeyPresser.Type(field.NativeHandle, 'd');

        var run = await Pause(search);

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

    [Theory]
    [InlineData("")]
    [InlineData("r")]
    public Task TooLittleStartsNothingAndSaysNothing(string text) => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 1);
        run.End(1, 1);
        await search.WaitForEnd();
        search.Pane.ShowProblem("It was about what was there before.");
        search.Announcer.Clear();

        Type(search, text);
        await Task.Delay(Longer);

        search.Workspace.Runs.Should().ContainSingle();
        search.Announcer.Messages.Should().BeEmpty();
        search.Problem.Should().BeEmpty();
        search.FileTexts.Should().ContainSingle("the results stay");

        // Enter asks for it all the same.
        if (text.Length > 0) {
            (await search.PressEnter()).Query.Text.Should().Be(text);
        } else {
            await search.Controller.SearchAsync();
            search.Announcer.Messages.Should().Equal("Type what to search for.");
        }
    });

    // Its results would go on coming for a text that's no longer there. Whoever asked for it doesn't want it anymore.
    [Theory]
    [InlineData("", false)]
    [InlineData("r", false)]
    [InlineData("", true)]
    public Task TakingTheTextAwayStopsTheSearchAndSaysNothing(string text, bool isAsked) => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = isAsked ? await search.PressEnter() : await Pause(search);
        run.Find("a.cs", 1);
        await search.WaitForFiles(1);

        Type(search, text);
        run.IsCanceled.Should().BeFalse("they may go on typing");
        await search.WaitForEnd();

        run.IsCanceled.Should().BeTrue();
        run.Find("b.cs", 1);
        run.End(2, 2);
        await Task.Delay(Longer);
        search.FileTexts.Should().Equal("a.cs, 1 result");
        search.Status.Should().Be("The search was stopped.");
        search.Workspace.Runs.Should().ContainSingle();
        search.Announcer.Messages.Should().BeEmpty();

        // The page doesn't have all of its results.
        Type(search, "red");
        (await Pause(search)).Query.Text.Should().Be("red");
    });

    // Enter comes before the typing pause would have stopped it.
    [Fact]
    public Task EnterWithTheTextGoneStopsTheSearchToo() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var run = await Pause(search);
        Type(search, String.Empty);

        await search.Controller.SearchAsync();

        run.IsCanceled.Should().BeTrue();
        search.Controller.IsRunning.Should().BeFalse();
        search.Announcer.Messages.Should().Equal("Type what to search for.");
        search.Status.Should().Be("The search was stopped.");
    });

    // Only Enter searches for a single character.
    [Fact]
    public Task ASingleCharacterTypedOnAndTakenBackKeepsItsSearch() => SearchWindow.Run(async search => {
        search.Open("r");
        var run = await search.PressEnter();

        Type(search, "re");
        Type(search, "r");
        await Task.Delay(Longer);

        run.IsCanceled.Should().BeFalse();
        run.End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    });

    [Fact]
    public Task WhatToTypeGoesAsTheTextOfTheResultsComesBack() => SearchWindow.Run(async search => {
        search.Open();
        (await search.PressEnter()).End(0, 0);
        await search.WaitForEnd();
        Type(search, String.Empty);
        await search.Controller.SearchAsync();
        search.Problem.Should().Be("Type what to search for.");

        Type(search, "red");
        await Gui.WaitUntil(() => search.Problem.Length == 0);

        search.Workspace.Runs.Should().ContainSingle("the page has its results");
        search.Status.Should().Be("No results.");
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

        await Task.Delay(Longer);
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
        await Gui.WaitUntil(() => search.Announcer.Messages.Count > 0);

        search.Announcer.Messages.Should().Equal("1 result in 1 file.");
        search.Workspace.Runs.Should().ContainSingle("the results are there");

        // Said once.
        Type(search, "redd");
        Type(search, "red");
        await Task.Delay(Longer);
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
        await Task.Delay(Longer);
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
        await Task.Delay(Longer);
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
        await Task.Delay(Longer);

        search.Workspace.Runs.Should().BeEmpty();
        search.Announcer.Messages.Should().Equal("The panel is hidden.");
    });

    [Fact]
    public Task ClosingTheWindowWhileTypingStartsNothing() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");

        search.Window.Destroy();
        await Task.Delay(Longer);

        search.Workspace.Runs.Should().BeEmpty();
    });

    [Fact]
    public Task WithTheSettingOffOnlyTheUserStartsIt() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        search.Pane.WholeWordBox!.IsChecked = true;
        await Task.Delay(Longer);
        search.Workspace.Runs.Should().BeEmpty();

        // They asked for it, and no other comes: its end is said whatever they type.
        var run = await search.PressEnter();
        Type(search, "blue");
        run.End(0, 0);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("No results.");
    }, Off());

    [Fact]
    public Task TurningTheSettingOffStopsTheOneToCome() => SearchWindow.Run(async search => {
        search.Open(String.Empty);
        Type(search, "red");
        var settings = search.Window.Settings;

        settings.Update(settings.Current with { Files = settings.Current.Files with { SearchAsYouType = false } });
        await Task.Delay(Longer);

        search.Workspace.Runs.Should().BeEmpty();
    });

    // What the session brought back is no typing.
    [Fact]
    public Task TheFieldsOfTheSessionStartNothing() => SearchWindow.Run(async search => {
        search.Pane.State = new() { Text = "red", MatchCase = true, Include = "*.cs" };
        search.Window.Commands.Run(CommandId.Search);
        await Task.Delay(Longer);

        search.Pane.QueryField!.Value.Should().Be("red");
        search.Workspace.Runs.Should().BeEmpty();
    });
}
