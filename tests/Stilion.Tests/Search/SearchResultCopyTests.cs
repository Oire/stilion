using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using WxKit;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// Edit, Copy with the focus in the tree of a search's results: what goes on the clipboard, what is said, and when there's
/// nothing to copy, or the line can't be read.
/// </summary>
public sealed class SearchResultCopyTests: IDisposable {
    private const string Held = "held";
    private const string Name = "a.cs";
    private const string InUse = "Another program is using the clipboard. Try again.";

    /// <summary>A line the tree cuts at both ends, its indentation and the spaces at its end being its own.</summary>
    private static readonly string LongLine = "\t " + new string('a', 400) + " red " + new string('b', 400) + "  ";

    /// <summary>What a search has of it, at line 2.</summary>
    private static readonly SearchMatch LongMatch =
        new(Name, 2, 404, 3, "…" + LongLine[353..603] + "…") { IsPreviewExact = false };

    private readonly string folder = Directory.CreateTempSubdirectory("stilion-copy-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>
    /// Runs <paramref name="body"/> once a search has found <paramref name="match"/> in a.cs, with the focus in the tree, the
    /// match selected, <see cref="Held"/> on the clipboard, and the errors shown in the list.
    /// </summary>
    private Task WithMatch(SearchMatch match, Func<SearchWindow, List<string>, Task> body) => SearchWindow.Run(async search => {
        List<string> errors = [];
        search.Window.ShowError = errors.Add;
        search.Open();
        var run = await search.PressEnter();
        run.Find([new SearchFileResult(match.Path, [match])]);
        run.End(1, 1);
        await search.WaitForEnd();
        search.Tree.SetFocus();
        search.Tree.SelectItem(search.ItemOf(search.Pane.Results.Files[0].Matches[0]));
        search.Announcer.Clear();
        await TestClipboard.With(
            new ClipboardContent { Text = Held },
            search.Window.Editor,
            () => body(search, errors)
        );
    }, folder: folder);

    private string PathOf(string name) => Path.Combine(folder, name);

    private Task Write(string text, Encoding? encoding = null) =>
        File.WriteAllBytesAsync(PathOf(Name), (encoding ?? Encoding.UTF8).GetBytes(text));

    private static bool Copy(SearchWindow search) => search.Window.Commands.Run(CommandId.Copy);

    private static Task WaitForClipboard(SearchWindow search, string text) =>
        Gui.WaitUntil(() => TestClipboard.ReadText(search.Window.NativeHandle) == text, TestClipboard.Timeout);

    // The file isn't there: the line is the one the search found.
    [Fact]
    public Task CtrlCOnAMatchCopiesItsWholeLine() => WithMatch(new(Name, 12, 9, 3, "\t    var red = 1;  "), async (search, errors) => {
        await KeyPresser.PostWithControl(search.Tree.NativeHandle, 'C', () => search.Announcer.Messages.Count > 0);

        await WaitForClipboard(search, "\t    var red = 1;  ");
        search.Announcer.Messages.Should().Equal("Copied line 12.");
        search.Tree.HasFocus.Should().BeTrue();
        errors.Should().BeEmpty();
    });

    [Fact]
    public Task OnAFileItCopiesItsFullPath() => WithMatch(new(@"src\.b.cs", 1, 1, 3, "red"), async (search, _) => {
        search.Tree.SelectItem(search.Pane.Results.Files[0].Item!.Value);

        Copy(search).Should().BeTrue();

        await WaitForClipboard(search, PathOf(@"src\.b.cs"));
        search.Announcer.Messages.Should().Equal("Copied the path of .b.cs.");
    });

    // The mark that keeps a name whole in right-to-left text is for the eye alone.
    [Fact]
    public async Task NothingIsAddedToThePathInHebrew() {
        const string file = @".git-c#\a.c#";
        var scope = await Gui.Run(() => new InterfaceLanguageScope("he"));
        try {
            await WithMatch(new(file, 1, 1, 3, "#red#"), async (search, _) => {
                Copy(search).Should().BeTrue();
                await WaitForClipboard(search, "#red#");

                search.Tree.SelectItem(search.Pane.Results.Files[0].Item!.Value);
                Copy(search).Should().BeTrue();
                await WaitForClipboard(search, PathOf(file));
            });
        } finally {
            await Gui.Run(scope.Dispose);
        }
    }

    [Fact]
    public async Task ALineTheTreeCutsIsReadFromTheDisk() {
        await Write("one\r\n" + LongLine + "\r\nthree\r\n");
        await WithMatch(LongMatch, async (search, _) => {
            Copy(search).Should().BeTrue();

            await WaitForClipboard(search, LongLine);
            await Gui.WaitUntil(() => search.Announcer.Messages.Count > 0);
            search.Announcer.Messages.Should().Equal("Copied line 2.");
        });
    }

    [Fact]
    public async Task ALineRipgrepCouldNotReadIsReadInItsOwnEncoding() {
        const string line = "Привет, мир: red";
        await Write($"Это обычный текст на русском языке.\n{line}\nИ ещё одна строка.\n", CodePageEncodings.Get(1251));
        SearchMatch match = new(Name, 2, 14, 3, "\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD, \uFFFD\uFFFD\uFFFD: red") { IsPreviewExact = false };
        await WithMatch(match, async (search, errors) => {
            Copy(search).Should().BeTrue();

            await WaitForClipboard(search, line);
            errors.Should().BeEmpty();
        });
    }

    // Its tab has it, whatever the disk says; and when the tab has another line there, the disk does.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALineTheTreeCutsComesFromTheTabThatHasIt(bool isInTab) {
        var text = $"one\n{LongLine}\n";
        await Write(isInTab ? "one\n" : text);
        await WithMatch(LongMatch, async (search, errors) => {
            var page = await search.Window.OpenFileAsync(search.Workspace, PathOf(Name));
            page!.SetText(isInTab ? text : "another\nfile\n");
            search.Tree.SetFocus();

            Copy(search).Should().BeTrue();

            await WaitForClipboard(search, LongLine);
            errors.Should().BeEmpty();
            search.Tree.HasFocus.Should().BeTrue();
        });
    }

    [Theory]
    [InlineData("one\ntwo\n", "Line 2 of a.cs has changed since the search.")]
    [InlineData("one", "Line 2 of a.cs has changed since the search.")]
    [InlineData(null, "Stilion couldn't open a.cs: the file isn't there.")]
    public async Task ALineThatCannotBeReadAgainSaysWhy(string? text, string message) {
        if (text is not null) {
            await Write(text);
        }

        await WithMatch(LongMatch, async (search, errors) => {
            Copy(search).Should().BeTrue();

            await Gui.WaitUntil(() => errors.Count > 0);
            errors.Should().Equal(message);
            search.Announcer.Messages.Should().BeEmpty();
            await WaitForClipboard(search, Held);
        });
    }

    [Fact]
    public async Task ALineThatTakesItsTimeDoesNotReplaceTheOneCopiedAfterIt() {
        await Write($"one\n{LongLine}\n");
        await WithMatch(LongMatch, async (search, _) => {
            TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
            search.Workspace.BeforeRead = _ => reading.Task;
            var slow = search.Controller.CopyAsync();
            search.Tree.SelectItem(search.Pane.Results.Files[0].Item!.Value);
            Copy(search).Should().BeTrue();

            reading.SetResult();
            await slow;

            await WaitForClipboard(search, PathOf(Name));
            search.Announcer.Messages.Should().Equal("Copied the path of a.cs.");
        });
    }

    // As the user copies or cuts in the editor, or in another program, which only the clipboard itself tells of.
    [Theory]
    [InlineData(nameof(CommandId.Copy))]
    [InlineData(nameof(CommandId.Cut))]
    [InlineData(null)]
    public async Task ALineThatTakesItsTimeDoesNotReplaceWhatIsCopiedElsewhereAfterIt(string? command) {
        await Write($"one\n{LongLine}\n");
        await WithMatch(LongMatch, async (search, errors) => {
            TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
            search.Workspace.BeforeRead = _ => reading.Task;
            var slow = search.Controller.CopyAsync();
            if (command is not null) {
                search.Window.Tabs.FocusCurrent();
                search.Window.Editor.WriteText("newer");
                search.Window.Editor.Select(0..5);
                search.Window.Commands.Run(Enum.Parse<CommandId>(command)).Should().BeTrue();
            } else {
                SystemClipboard.TrySetText("newer").Should().BeTrue();
            }

            await WaitForClipboard(search, "newer");
            reading.SetResult();
            await slow;

            TestClipboard.ReadText(search.Window.NativeHandle).Should().Be("newer");
            search.Announcer.Messages.Should().BeEmpty();
            errors.Should().BeEmpty();
        });
    }

    [Fact]
    public Task AClipboardInUseIsSaidOnce() => WithMatch(new(Name, 1, 1, 3, "red"), async (search, errors) => {
        using (ClipboardHolder holder = new()) {
            Copy(search).Should().BeTrue();
        }

        errors.Should().Equal(InUse);
        search.Announcer.Messages.Should().BeEmpty();
        await WaitForClipboard(search, Held);
    });

    // An empty line, as "^$" finds.
    [Fact]
    public Task AnEmptyLineCopiesAsNothing() => WithMatch(new(Name, 7, 1, 0, ""), async (search, errors) => {
        Copy(search).Should().BeTrue();

        await Gui.WaitUntil(() => String.IsNullOrEmpty(TestClipboard.ReadText(search.Window.NativeHandle)), TestClipboard.Timeout);
        errors.Should().BeEmpty();
        search.Announcer.Messages.Should().Equal("Copied line 7.");
    });

    [Fact]
    public Task WithNothingSelectedItSaysSo() => WithMatch(new(Name, 1, 1, 3, "red"), async (search, _) => {
        search.Tree.Unselect();
        search.Window.Commands.Find(CommandId.Copy)!.CanRun.Should().BeFalse();
        await KeyPresser.PostWithControl(search.Tree.NativeHandle, 'C', () => search.Announcer.Messages.Count > 0);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        search.Announcer.Messages.Should().Equal("No result is selected.");

        search.Announcer.Clear();
        search.Pane.Results.Clear();
        Copy(search).Should().BeFalse();
        search.Announcer.Messages.Should().Equal("No search results.");
        await WaitForClipboard(search, Held);
    });

    // What shows more of a file's results is none of them.
    [Fact]
    public Task OnWhatShowsMoreResultsItSaysThatNoneIsSelected() => WithMatch(new(Name, 1, 1, 3, "red"), async (search, _) => {
        await search.Pane.Results.AppendAsync(search.Workspace, [
            new(Name, [.. Enumerable.Range(2, 1_500).Select(static line => new SearchMatch(Name, line, 1, 3, "red"))]),
        ]);
        var file = search.Pane.Results.Files[0];
        search.Tree.Expand(file.Item!.Value);
        await Gui.WaitUntil(() => search.Pane.Results.IsSettled);
        search.Tree.SelectItem(file.Rest!.Item!.Value);
        search.Window.Commands.Find(CommandId.Copy)!.CanRun.Should().BeFalse();

        await KeyPresser.PostWithControl(search.Tree.NativeHandle, 'C', () => search.Announcer.Messages.Count > 0);

        await Task.Delay(50, TestContext.Current.CancellationToken);
        search.Announcer.Messages.Should().Equal("No result is selected.");
        await WaitForClipboard(search, Held);
    });

    // F4 only highlights the match, until the tree has the focus.
    [Fact]
    public async Task AfterF4ItIsTheMatchTheUserFindsSelectedInTheTree() {
        await Write("one\nred\n");
        await WithMatch(new(Name, 2, 1, 3, "red"), async (search, _) => {
            search.Tree.SelectItem(search.Pane.Results.Files[0].Item!.Value);
            search.Window.Tabs.FocusCurrent();
            await search.Controller.GoAsync(forward: true);
            search.Announcer.Clear();

            // In the editor, Copy is the editor's own, the match highlighted in the tree or not.
            search.Window.Editor.Select(0..3);
            Copy(search).Should().BeTrue();
            await WaitForClipboard(search, "one");
            search.Announcer.Messages.Should().BeEmpty();

            search.Tree.SetFocus();
            Copy(search).Should().BeTrue();
            await WaitForClipboard(search, "red");
            search.Announcer.Messages.Should().Equal("Copied line 2.");
        });
    }
}
