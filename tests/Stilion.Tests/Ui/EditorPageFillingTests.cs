using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Coloring.Tom;
using Oire.Stilion.Editing;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Editing;
using Oire.Stilion.Ui;
using TextMateSharp.Grammars;
using WxKit;
using Size = WxKit.Size;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// A text put into a page in pieces (<see cref="EditorPage.FillAsync"/>): it ends up as one put in whole, whatever the edges
/// of the pieces cut, nobody hears it, and it can be stopped.
/// </summary>
public sealed class EditorPageFillingTests {
    /// <summary>Lets the event loop run after each piece.</summary>
    private static readonly TimeSpan EachPiece = TimeSpan.FromMilliseconds(1);

    private static readonly GrammarCatalog Grammars = new();

    private static readonly ThemeColors Theme = Grammars.LoadTheme(ThemeName.LightPlus);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Runs <paramref name="body"/> with the page of a tab that has the focus, and one that isn't on a tab, as large files are
    /// opened in.
    /// </summary>
    private static Task WithPages(Func<EditorTabs, EditorPage, EditorPage, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(EditorPageFillingTests));
        try {
            frame.Size = frame.FromDip(new Size(800, 600));
            EditorTabs tabs = new(frame, Grammars, Theme);
            BoxSizer sizer = new(Orientation.Vertical);
            sizer.Add(tabs, new SizerFlags(1).Expand());
            frame.Sizer = sizer;
            frame.Layout();
            frame.ShowWithoutActivating();
            var shown = tabs.AddUntitled();
            await body(tabs, shown, tabs.CreatePage());
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>A text of <paramref name="pieces"/> pieces and a bit, with <paramref name="edge"/> over the end of the first.</summary>
    private static string TextWith(string edge, int pieces = 2) {
        const string line = "var total = count + 42; // Straße\n";
        // A tab first, whose width can be read.
        StringBuilder text = new("\t");
        while (text.Length < TextFiller.PieceLength - line.Length) {
            text.Append(line);
        }

        text.Append('x', TextFiller.PieceLength - text.Length - (edge.Length / 2)).Append(edge);
        while (text.Length < TextFiller.PieceLength * pieces) {
            text.Append(line);
        }

        return text.Append("the end").ToString();
    }

    [Theory]
    [InlineData("\n\n")]
    [InlineData("\r\n")]
    [InlineData("🎉")]
    [InlineData("é́")]
    public Task EndsUpAsATextPutInWhole(string edge) => WithPages(async (tabs, _, page) => {
        var text = TextWith(edge);
        var whole = tabs.Add();
        whole.ShowText(text, "a.cs", takeFocus: false);
        List<double> shares = [];

        (await page.FillAsync(text, "a.cs", EachPiece, shares.Add, Token)).Should().BeTrue();

        page.Text.Should().Be(whole.Text);
        page.Editor.Value.Should().Be(page.Text);
        page.Lines.LineCount.Should().Be(whole.Lines.LineCount);
        page.LanguageName.Should().Be("C#");
        page.IsColored.Should().BeTrue();
        page.Editor.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
        page.Editor.InsertionPoint.Should().Be(0);
        shares.Should().BeInAscendingOrder().And.HaveCountGreaterThan(1);
        shares[0].Should().BePositive();
        shares[^1].Should().BeLessThanOrEqualTo(1);
        int[] places = [0, TextFiller.PieceLength - 1, TextFiller.PieceLength + 1, page.Editor.LastPosition - 1];
        foreach (var place in places) {
            var (style, expected) = (page.Editor.GetStyle(place)!, whole.Editor.GetStyle(place)!);
            (style.FaceName, style.FontSize).Should().Be((expected.FaceName, expected.FontSize), $"at {place}");
        }

        TabStopReader.ReadWidth(page).Should().Be(TabStopReader.ReadWidth(whole)).And.BePositive();
    });

    [Fact]
    public Task IsEditedAsAnyOtherOnceItsOnATab() => WithPages(async (tabs, blank, page) => {
        var text = TextWith("\n\n");
        await page.FillAsync(text, "a.txt", EachPiece, filled: null, Token);
        List<string> added = [];
        tabs.PageAdded += (_, another) => added.Add(another.UntitledName);

        tabs.Replace(blank, page);

        tabs.Pages.Should().Equal(page);
        tabs.Current.Should().BeSameAs(page);
        tabs.RecentlyUsed.Should().Equal(page);
        blank.IsDisposed.Should().BeTrue();
        added.Should().ContainSingle();
        page.IsShown.Should().BeTrue();
        page.Editor.HasFocus.Should().BeTrue();
        page.Editor.Size.Should().Be(page.ClientSize);
        page.GoToPosition(TextFiller.PieceLength);
        var edits = 0;
        tabs.PageEdited += (_, _) => edits++;
        KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.X, 'x');
        edits.Should().Be(1);
        page.EditsFoundNearSelection.Should().Be(1);
        page.Text.Should().Be(text.Insert(TextFiller.PieceLength, "x"));
        page.Undo().Should().BeTrue();
        page.Text.Should().Be(text);
        page.Editor.CanUndo.Should().BeFalse("its text went in before anything the user did");
    });

    // Given its font once it was in, a megabyte of Russian took over a minute, and nobody could tell how long it would.
    [Theory]
    [InlineData("Съешь же ещё этих мягких булок, да выпей чаю\n")]
    [InlineData("var total = count + 42; // Straße\n")]
    public Task TextOfAnotherScriptTakesNoLongerThanEnglish(string line) => WithPages(async (tabs, _, page) => {
        var text = String.Concat(Enumerable.Repeat(line, (1024 * 1024) / line.Length));
        var whole = tabs.Add();
        // Far more than the 100 ms each takes, and far less than what it took.
        var limit = TimeSpan.FromSeconds(2);

        var started = Stopwatch.GetTimestamp();
        whole.ShowText(text, "a.txt", takeFocus: false);
        Stopwatch.GetElapsedTime(started).Should().BeLessThan(limit);
        started = Stopwatch.GetTimestamp();
        await page.FillAsync(text, "a.txt", TimeSpan.FromMilliseconds(200), filled: null, Token);
        Stopwatch.GetElapsedTime(started).Should().BeLessThan(limit);
        started = Stopwatch.GetTimestamp();
        whole.TextFont = whole.TextFont with { Size = whole.TextFont.Size + 1 };
        Stopwatch.GetElapsedTime(started).Should().BeLessThan(limit);

        whole.Text.Should().Be(text);
        whole.Editor.GetStyle(text.Length / 2)!.FontSize.Should().Be(whole.TextFont.Size);
        page.Editor.GetStyle(text.Length / 2)!.FontSize.Should().Be(page.TextFont.Size);
    });

    // RichEdit turns LINE SEPARATOR into a VT: the page has what the editor has, and says so.
    [Fact]
    public Task SaysThatTheEditorChangedCharacters() => WithPages(async (_, _, page) => {
        var text = TextWith("\n\n", pieces: 3).Insert(TextFiller.PieceLength + 10, "\u2028");

        (await page.FillAsync(text, "a.txt", EachPiece, filled: null, Token)).Should().BeFalse();

        page.Text.Should().Be(page.Editor.Value).And.Be(text.Replace('\u2028', '\v'));
    });

    [Fact]
    public Task TakesNoTextButAsANewPagesFirst() => WithPages(async (_, _, page) => {
        await page.FillAsync("first", "a.txt", EachPiece, filled: null, Token);
        page.Text.Should().Be("first");

        var again = () => page.FillAsync("second", "a.txt", EachPiece, filled: null, Token);

        await again.Should().ThrowAsync<InvalidOperationException>();
    });

    [Fact]
    public Task StopsBetweenTwoPieces() => WithPages(async (_, _, page) => {
        using CancellationTokenSource canceling = new();

        var filling = () => page.FillAsync(TextWith("\n\n", pieces: 4), "a.txt", EachPiece, _ => canceling.Cancel(), canceling.Token);

        await filling.Should().ThrowAsync<OperationCanceledException>();
        page.Editor.LastPosition.Should().BeInRange(1, TextFiller.PieceLength * 2);
    });

    // The user goes on in the current tab, or waits in a dialog: neither the page being filled nor the current one says a word.
    [Fact]
    public Task NothingIsHeardOfIt() => WithPages(async (_, blank, page) => {
        blank.Editor.WriteText("typed before");
        await Task.Delay(100, Token);
        using WinEventRecorder current = new(blank.Editor.NativeHandle);
        using WinEventRecorder filled = new(page.Editor.NativeHandle);

        await page.FillAsync(TextWith("\n\n"), "a.txt", EachPiece, filled: null, Token);
        await Task.Delay(200, Token);

        current.Events.Should().BeEmpty();
        filled.Events.Should().OnlyContain(static recorded => !recorded.IsAnnounced && recorded.EventType != Oire.Stilion.Utils.Constants.WinEvent.ObjectFocus);
        blank.Editor.HasFocus.Should().BeTrue();

        // They do hear.
        blank.Editor.WriteText("x");
        await Gui.WaitUntil(() => current.Announced.Count > 0);
    });

    /// <summary>What a test has go wrong as the second piece goes in.</summary>
    private static Action FailAtTheSecondPiece() {
        var pieces = 0;
        return () => {
            if (++pieces == 2) {
                throw new OutOfMemoryException();
            }
        };
    }

    /// <summary>Whether the control lays out and draws: a freeze is then the only one.</summary>
    private static bool IsLaidOut(EditorPage page) {
        using var tom = TomDocument.Attach(page.Editor);
        var count = tom.Document.Freeze();
        tom.Document.Unfreeze();
        return count == 1;
    }

    // Part of a text saved over its file, or backed up as it, would be a loss. RichEdit itself refuses text for a read-only
    // control, as it does when it has no memory.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ATextThatDoesntGoInWholeLeavesThePageEmptyAndNothingToSave(bool isRichEditsFailure) => WithPages((_, page, _) => {
        page.ShowText("before\n", "a.cs");
        page.Editor.WriteText("typed ");
        if (isRichEditsFailure) {
            page.Editor.IsEditable = false;
        } else {
            page.BeforePiece = FailAtTheSecondPiece();
        }

        var showing = () => page.ShowText(TextWith("\n"), "a.cs");

        if (isRichEditsFailure) {
            showing.Should().Throw<Exception>();
        } else {
            showing.Should().Throw<OutOfMemoryException>();
        }

        page.Editor.Value.Should().BeEmpty();
        page.Text.Should().BeEmpty("the lines and the edits are counted from what the editor holds");
        page.Lines.LineCount.Should().Be(1);
        page.Document.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
        page.Document.IsIncomplete.Should().BeTrue();
        page.Document.CanSave.Should().BeFalse();
        IsLaidOut(page).Should().BeTrue();

        page.BeforePiece = null;
        page.Editor.IsEditable = true;
        page.ShowText("whole\n", "a.cs");
        page.Document.CanSave.Should().BeTrue();
        page.Editor.WriteText("a ");
        page.Text.Should().Be("a whole\n");
        page.Editor.Value.Should().Be("a whole\n");
        return Task.CompletedTask;
    });

    [Fact]
    public Task APageFilledInPartIsNothingToSave() => WithPages(async (_, _, page) => {
        page.BeforePiece = FailAtTheSecondPiece();

        var filling = () => page.FillAsync(TextWith("\n"), "a.cs", EachPiece, null, Token);

        await filling.Should().ThrowAsync<OutOfMemoryException>();
        page.Document.CanSave.Should().BeFalse();
        IsLaidOut(page).Should().BeTrue();
    });
}
