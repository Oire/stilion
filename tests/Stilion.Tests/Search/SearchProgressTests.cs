using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Search;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui.Commands;
using WxKit;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// What the user has of a search while it goes on: the number so far, the moving bar and Stop on the page, and what the
/// screen reader says. The tests give the time themselves (<see cref="SearchProgress.Show"/>), but for one.
/// </summary>
public sealed class SearchProgressTests {
    private const string Hint = "Press Stop to end the search.";

    private static void ShowAfter(SearchWindow search, double seconds) => search.Controller.Progress.Show(TimeSpan.FromSeconds(seconds));

    /// <summary>A search that found a file with two matches, and goes on, the focus in the field.</summary>
    private static async Task<SearchRun> StartSearch(SearchWindow search) {
        search.Open();
        var run = await search.PressEnter();
        run.Find("a.cs", 2);
        await search.WaitForFiles(1);
        return run;
    }

    [Fact]
    public Task AQuickSearchShowsItsNumberAndSaysNothingButItsEnd() => SearchWindow.Run(async search => {
        var run = await StartSearch(search);

        ShowAfter(search, 0.5);

        search.Status.Should().Be("Searching... 2 results in 1 file so far.");
        search.Pane.Bar!.IsShown.Should().BeFalse();
        search.Pane.SearchButton!.Label.Should().Be("Sea&rch");
        run.End(2, 1);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("2 results in 1 file.");
        search.Status.Should().Be("2 results in 1 file.");
    });

    [Fact]
    public Task ALongOneShowsABarAndHowToStopIt() => SearchWindow.Run(async search => {
        var run = await StartSearch(search);
        var (pane, button) = (search.Pane, search.Pane.SearchButton!);
        button.SetFocus();

        ShowAfter(search, 1);

        search.Status.Should().Be($"Searching... 2 results in 1 file so far. {Hint}");
        pane.Bar!.IsShown.Should().BeTrue();
        MsaaChecker.ShouldBe(pane.Bar, MsaaReader.RoleProgressBar, "Search progress");
        MsaaChecker.ShouldBe(button, MsaaReader.RolePushButton, "Stop");
        button.HasFocus.Should().BeTrue();
        // The bar isn't in Tab's order.
        await KeyPresser.Post(button.NativeHandle, KeyPresser.Tab, () => search.Tree.HasFocus);

        // The number grows, each file once.
        run.Find("a.cs", 1_232, line: 10);
        run.Find("b.cs", 1);
        await search.WaitForFiles(2);
        ShowAfter(search, 1.5);
        search.Status.Should().Be($"Searching... 1,235 results in 2 files so far. {Hint}");
        search.Announcer.Messages.Should().BeEmpty();

        run.End(1_235, 2);
        await search.WaitForEnd();
        pane.Bar.IsShown.Should().BeFalse();
        button.Label.Should().Be("Sea&rch");
        search.Status.Should().Be("1,235 results in 2 files.");
    });

    [Fact]
    public Task TheNumberIsSaidAfterThreeSecondsThenEveryTen() => SearchWindow.Run(async search => {
        search.Open();
        var run = await search.PressEnter();

        ShowAfter(search, 2.9);
        search.Announcer.Messages.Should().BeEmpty();
        ShowAfter(search, 3);
        search.Announcer.Announced.Should().Equal(("No results so far.", AnnouncementPriority.Medium));

        search.Announcer.Clear();
        run.Find("a.cs", 2);
        await search.WaitForFiles(1);
        ShowAfter(search, 12.9);
        search.Announcer.Messages.Should().BeEmpty();
        ShowAfter(search, 13);
        search.Announcer.Messages.Should().Equal("2 results in 1 file so far.");

        // Nothing new is nothing to hear.
        ShowAfter(search, 23);
        search.Announcer.Messages.Should().ContainSingle();
        run.End(2, 1);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().HaveCount(2).And.EndWith("2 results in 1 file.");
    });

    [Fact]
    public Task WhileAnotherProgramIsInUseOnlyTheEndIsSaid() => SearchWindow.Run(async search => {
        search.Window.Notifications.IsAppActive = static () => false;
        var run = await StartSearch(search);

        ShowAfter(search, 3);
        ShowAfter(search, 13);

        search.Announcer.Messages.Should().BeEmpty();
        run.End(2, 1);
        await search.WaitForEnd();
        search.Announcer.Messages.Should().Equal("2 results in 1 file.");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task StopEndsItAndKeepsTheFocusAndTheResults(bool withEnter) => SearchWindow.Run(async search => {
        var run = await StartSearch(search);
        var button = search.Pane.SearchButton!;
        button.SetFocus();
        ShowAfter(search, 1);

        if (withEnter) {
            search.Window.HandleKey(KeyCode.Return, KeyModifiers.None).Should().BeTrue();
        } else {
            ButtonClicker.Click(search.Pane, button);
        }

        run.IsCanceled.Should().BeTrue();
        search.Controller.IsRunning.Should().BeFalse();
        search.Workspace.Runs.Should().ContainSingle("it's no search");
        search.Announcer.Messages.Should().Equal("The search was stopped.");
        search.Status.Should().Be("The search was stopped.");
        search.Pane.Bar!.IsShown.Should().BeFalse();
        button.Label.Should().Be("Sea&rch");
        button.HasFocus.Should().BeTrue();
        search.FileTexts.Should().Equal("a.cs, 2 results");

        // The same button searches again.
        await search.PressEnter();
        search.Workspace.Runs.Should().HaveCount(2);
        search.Pane.Bar.IsShown.Should().BeFalse();
    });

    // Enter there asks for what the fields say, as ever.
    [Fact]
    public Task EnterInAFieldSearchesEvenWhileTheButtonIsStop() => SearchWindow.Run(async search => {
        var first = await StartSearch(search);
        ShowAfter(search, 1);
        search.Pane.QueryField!.ChangeValue("blue");

        var second = await search.PressEnter();

        first.IsCanceled.Should().BeTrue();
        second.Query.Text.Should().Be("blue");
        search.Pane.Bar!.IsShown.Should().BeFalse("the new one has just started");
        search.Status.Should().Be("Searching...");
        search.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task HidingThePanelTakesTheBarAway() => SearchWindow.Run(async search => {
        await StartSearch(search);
        ShowAfter(search, 1);

        search.Window.Commands.Run(CommandId.Panel);

        search.Pane.Bar!.IsShown.Should().BeFalse();
        search.Pane.SearchButton!.Label.Should().Be("Sea&rch");
        search.Status.Should().Be("The search was stopped.");
    });

    // The real timer. On a busy computer the bar may come as soon as the number.
    [Fact]
    public Task ItComesByItselfAsTimePasses() => SearchWindow.Run(async search => {
        search.Controller.Progress.Timer = new DelayTimer();
        var run = await StartSearch(search);

        await Gui.WaitUntil(() => search.Status.StartsWith("Searching... 2 results in 1 file so far.", StringComparison.Ordinal));
        await Gui.WaitUntil(() => search.Pane.Bar!.IsShown);
        run.End(2, 1);
        await search.WaitForEnd();
        await Task.Delay(600);
        search.Status.Should().Be("2 results in 1 file.", "nothing goes on after the end");
    });
}
