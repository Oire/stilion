using System.Collections.Concurrent;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using WxKit;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Tests.Documents;

/// <summary>
/// Files changed on disk by another program: an unmodified document reloads quietly where the caret
/// was, the app's own save is no change, a document with unsaved changes asks once when its tab is
/// current, and a deleted file keeps its tab and text; through a watch of the file's own folder, or
/// the explorer's watch of the open folder.
/// </summary>
public sealed class DiskChangeWatcherTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>How long a test waits for a real question dialog to come and close.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    /// <summary>A folder of this test class's own, for the files it opens and changes.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(DiskChangeWatcherTests),
        Guid.NewGuid().ToString("N")
    );

    public DiskChangeWatcherTests() {
        Directory.CreateDirectory(folder);
        // The search for .editorconfig files stops here, and nothing is tidied on save.
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n");
    }

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Shows a main window at a fixed size in the background, whose questions are recorded in
    /// <paramref name="asked"/> and answered <paramref name="answer"/>, which may say or ask about a
    /// change on disk at once though it's never active, runs <paramref name="body"/>, and destroys it.
    /// </summary>
    private static Task WithWindow(
        Func<MainWindow, CapturingAnnouncer, List<string>, Task> body,
        bool answer = false
    ) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        List<string> asked = [];
        try {
            window.Size = window.FromDip(WindowSize);
            window.Documents.Ask = question => {
                asked.Add(question.Text);
                return answer;
            };
            window.ShowError = message => throw new InvalidOperationException($"Told: {message}");
            // A test's window never takes the foreground, so it's never active.
            window.DiskWatcher.CanTellNow = static () => true;
            MainWindowBuilder.ShowInBackground(window);
            await body(window, announcer, asked);
        } finally {
            window.Destroy();
        }
    });

    /// <summary><paramref name="count"/> numbered lines, each ending in <c>\n</c>, made by <paramref name="line"/>.</summary>
    private static string Lines(int count, Func<int, string> line) =>
        String.Concat(Enumerable.Range(1, count).Select(number => line(number) + "\n"));

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> in the test's folder, as UTF-8; returns its path.</summary>
    private string Write(string name, string text) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Opens <paramref name="path"/> in <paramref name="window"/>, and gives its page.</summary>
    private static async Task<EditorPage> OpenAsync(MainWindow window, string path) {
        await window.OpenAsync(path);
        return window.Tabs.Current!;
    }

    /// <summary>Waits until the window's watcher has checked a file on disk more times than <paramref name="before"/>.</summary>
    private static Task WaitForCheck(MainWindow window, int before) =>
        Gui.WaitUntil(() => window.DiskWatcher.ChecksDone > before);

    /// <summary>The text line of <paramref name="page"/>'s caret, from 0, and its column, from 0.</summary>
    private static (int Line, int Column) CaretOf(EditorPage page) {
        var position = page.Editor.SelectionStart;
        var line = page.Lines.GetLine(position);
        return (line, position - page.Lines.GetLineStart(line));
    }

    [Fact]
    public Task AFileThatGrowsPastTheLargeFileLimitReloadsUncoloredAndColoredAgainOnceItShrinks() => WithWindow(async (window, announcer, _) => {
        window.Settings.Current.Editor.LargeFileLimitMegabytes = 1;
        var small = "int x = 1;\n";
        var path = Write("grows.cs", small);
        var page = await OpenAsync(window, path);
        page.HasGrammar.Should().BeTrue();

        StringBuilder large = new();
        while (large.Length <= 1024 * 1024) {
            large.Append("int x = 1; // a comment\n");
        }

        File.WriteAllText(path, large.ToString());
        await Gui.WaitUntil(() => page.Document.IsLargeFile);

        page.HasGrammar.Should().BeFalse("a file over the limit goes uncolored");
        window.GetStatusText(StatusBarField.Language).Should().Be("Plain text, large file");

        File.WriteAllText(path, small);
        await Gui.WaitUntil(() => !page.Document.IsLargeFile && page.Text == small);
        page.HasGrammar.Should().BeTrue("back under the limit, it's colored again");
        announcer.Messages.Should().BeEmpty("a reload is quiet");
    });

    [Fact]
    public Task AReloadWithMixedLineEndingsSaysSo() => WithWindow(async (window, announcer, _) => {
        var path = Write("mixed.txt", "one\n");
        var page = await OpenAsync(window, path);
        announcer.Clear();

        File.WriteAllText(path, "one\r\ntwo\n");
        await Gui.WaitUntil(() => page.Text == "one\ntwo\n");

        announcer.Messages.Should().Equal("mixed.txt had mixed line endings. They're all LF now.");
    });

    [Fact]
    public Task AnUnmodifiedDocumentReloadsQuietlyKeepingTheCaretLineAndColumnAndTheFirstVisibleLine() => WithWindow(async (window, announcer, asked) => {
        var original = Lines(300, number => $"line {number}");
        var path = Write("notes.txt", original);
        var page = await OpenAsync(window, path);
        page.GoToPosition(page.Lines.GetLineStart(150) + 3);
        var firstLine = page.Viewport.FirstVisibleLine;
        firstLine.Should().BeGreaterThan(0, "the view scrolled to the caret");

        var changed = "added 1\nadded 2\n" + original.Replace("line 200\n", "line two hundred\n", StringComparison.Ordinal);
        File.WriteAllText(path, changed);
        await Gui.WaitUntil(() => page.Text == changed);

        CaretOf(page).Should().Be((150, 3), "the caret keeps its text line and column");
        page.Editor.SelectionLength.Should().Be(0);
        page.Viewport.FirstVisibleLine.Should().Be(firstLine, "the view keeps its first line");
        page.Document.IsModified.Should().BeFalse();
        EditorTabs.LabelOf(page).Should().Be("notes.txt");
        window.Title.Should().StartWith("notes.txt -");
        asked.Should().BeEmpty();
        announcer.Messages.Should().BeEmpty("a quiet reload says nothing");
        window.DiskWatcher.WatchedFolders.Should().Equal([folder], "a file outside the open folder has its folder watched");

        page.Undo().Should().BeTrue("Undo takes the reload back");
        page.Text.Should().Be(original);
    });

    [Fact]
    public Task AReloadedFileIsColoredAgain() => WithWindow(async (window, _, _) => {
        var original = Lines(40, number => $"// comment {number}");
        var path = Write("code.cs", original);
        var page = await OpenAsync(window, path);
        page.IsColored.Should().BeTrue();

        var changed = original.Replace("// comment 5\n", "// comment 5\nint x = 1;\n", StringComparison.Ordinal);
        File.WriteAllText(path, changed);
        await Gui.WaitUntil(() => page.Text == changed);

        var keyword = changed.IndexOf("int x", StringComparison.Ordinal);
        var comment = changed.IndexOf("// comment 5", StringComparison.Ordinal);
        await Gui.WaitUntil(
            () => page.Editor.GetStyle(keyword)!.ForegroundColor != page.Editor.GetStyle(comment)!.ForegroundColor,
            Gui.Timeout,
            () => "The reloaded line wasn't colored as code."
        );
    });

    [Fact]
    public Task AFileInTheOpenFolderFollowsTheExplorersWatch() => WithWindow(async (window, _, asked) => {
        var path = Write("inside.txt", "first\n");
        (await window.OpenFolderAsync(folder)).Should().BeTrue();
        var page = await OpenAsync(window, path);
        window.DiskWatcher.Folder.Should().BeSameAs(window.Workspace);
        window.DiskWatcher.WatchedFolders.Should().BeEmpty("the explorer watches the open folder already");

        File.WriteAllText(path, "second\n");
        await Gui.WaitUntil(() => page.Text == "second\n");

        page.Document.IsModified.Should().BeFalse();
        asked.Should().BeEmpty();
    });

    [Fact]
    public Task TheAppsOwnSaveIsIgnored() => WithWindow(async (window, announcer, asked) => {
        var path = Write("saved.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "a ");
        var checks = window.DiskWatcher.ChecksDone;

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        // Unsaved changes again before the watch reports the save: a change by someone else would ask.
        page.ReplaceRange(0, 0, "b ");
        await WaitForCheck(window, checks);

        asked.Should().BeEmpty("the save brought what the app wrote");
        window.DiskWatcher.HasNotice(page).Should().BeFalse();
        page.Text.Should().Be("b a first\n");
        page.Document.IsModified.Should().BeTrue();
        File.ReadAllText(path).Should().Be("a first\n");
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task AReadFromBeforeTheAppsOwnSaveIsReadAgain() => WithWindow(async (window, announcer, asked) => {
        var path = Write("stale.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        workspace.HoldReadsOf(path);
        var checking = window.DiskWatcher.CheckFilesAsync([page]);
        await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
        // The save reads the file too, before writing over it.
        workspace.StopHoldingNewReads();

        // The check has the file as it was; the save ends before the check looks at it.
        page.ReplaceRange(0, 0, "a ");
        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        workspace.ReleaseReads();
        await checking.WaitAsync(Gui.Timeout);

        page.Text.Should().Be("a first\n", "what was read before the save is older than it");
        page.Document.IsModified.Should().BeFalse();
        File.ReadAllText(path).Should().Be("a first\n");
        asked.Should().BeEmpty();
        announcer.Messages.Should().BeEmpty();
    });

    /// <summary>What a save by hand asks before writing over <paramref name="name"/> changed on disk.</summary>
    private static string SaveOverQuestion(string name) =>
        $"{name} changed on disk since Stilion read it. Save over it?";

    [Fact]
    public Task ASaveAsksBeforeWritingOverAFileWhoseQuestionWaitsAndForgetsTheQuestionOnceItWrites() => WithWindow(async (window, announcer, asked) => {
        var path = Write("waiting.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        // The question waits, as it does for a tab in the background.
        window.DiskWatcher.CanTellNow = static () => false;
        page.ReplaceRange(0, 0, "mine ");
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));
        // The check of the save's own change can't end before the tab is shown.
        workspace.HoldReadsOf(path);

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        window.DiskWatcher.CanTellNow = static () => true;
        window.DiskWatcher.ShowNotice();

        asked.Should().Equal(SaveOverQuestion("waiting.txt"));
        window.DiskWatcher.HasNotice(page).Should().BeFalse("the user chose to write their text over theirs");
        page.Text.Should().Be("mine first\n");
        page.Document.IsModified.Should().BeFalse();
        File.ReadAllText(path).Should().Be("mine first\n");
        announcer.Messages.Should().BeEmpty();
        workspace.ReleaseReads();
    }, answer: true);

    [Fact]
    public Task ASaveAnsweredNoLeavesTheFileTheDocumentModifiedAndTheQuestionWaiting() => WithWindow(async (window, announcer, asked) => {
        var path = Write("kept.txt", "first\n");
        var page = await OpenAsync(window, path);
        window.DiskWatcher.CanTellNow = static () => false;
        page.ReplaceRange(0, 0, "mine ");
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));

        (await window.Documents.SaveAsync(page)).Should().BeFalse();

        asked.Should().Equal(SaveOverQuestion("kept.txt"));
        File.ReadAllText(path).Should().Be("theirs\n");
        page.Text.Should().Be("mine first\n");
        page.Document.IsModified.Should().BeTrue();
        window.DiskWatcher.HasQuestion(page).Should().BeTrue("the change on disk is still to be answered");
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task SaveAllShowsATabInTheBackgroundAndAsksBeforeWritingOverItsFileChangedOnDisk() => WithWindow(async (window, announcer, asked) => {
        var path = Write("behind.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "mine ");
        var front = await OpenAsync(window, Write("front.txt", "front\n"));
        window.Tabs.Current.Should().BeSameAs(front);
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));
        asked.Should().BeEmpty("the question waits until its tab is shown");
        // The watcher's own question stays out of it once the tab is shown: the save's alone is checked.
        window.DiskWatcher.CanTellNow = static () => false;

        (await window.Documents.SaveAllAsync()).Should().BeTrue();

        asked.Should().Equal(SaveOverQuestion("behind.txt"));
        window.Tabs.Current.Should().BeSameAs(page, "the question is about the document shown");
        File.ReadAllText(path).Should().Be("mine first\n");
        page.Document.IsModified.Should().BeFalse();
        window.DiskWatcher.HasNotice(page).Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
    }, answer: true);

    [Fact]
    public Task ClosingTheWindowWithSaveAllAsksBeforeWritingOverAFileChangedOnDiskAndStaysOpenOnNo() => WithWindow(async (window, _, asked) => {
        var path = Write("closing.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "mine ");
        var front = await OpenAsync(window, Write("front.txt", "front\n"));
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));
        window.DiskWatcher.CanTellNow = static () => false;
        window.AskToSaveWindow = static _ => SaveChangesAnswer.Save;

        (await window.ConfirmCloseAsync()).Should().BeFalse("the file wasn't saved");

        asked.Should().Equal(SaveOverQuestion("closing.txt"));
        window.IsDisposed.Should().BeFalse();
        window.Tabs.Current.Should().BeSameAs(page);
        File.ReadAllText(path).Should().Be("theirs\n");
        page.Document.IsModified.Should().BeTrue();
        window.DiskWatcher.HasQuestion(page).Should().BeTrue();
        front.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task ASaveAsksBeforeWritingOverAFileChangedThatNoWatchReported() => WithWindow(async (window, announcer, asked) => {
        var path = Write("unheard.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "mine ");
        // As when another program wrote it and no watch said so: it holds other bytes than the app read.
        page.Document.DiskContent = ContentFingerprint.Of(Encoding.UTF8.GetBytes("older\n"));

        (await window.Documents.SaveAsync(page)).Should().BeFalse();

        asked.Should().Equal(SaveOverQuestion("unheard.txt"));
        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task TheQuestionAboutAFileWaitsWhileASaveWritesOverIt() => WithWindow(async (window, announcer, asked) => {
        var path = Write("over.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        window.DiskWatcher.CanTellNow = static () => false;
        page.ReplaceRange(0, 0, "mine ");
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));
        workspace.HoldWrites();

        var saving = window.Documents.SaveAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);
        // As when the window is active again once the save's question closes.
        window.DiskWatcher.CanTellNow = static () => true;
        window.DiskWatcher.ShowNotice();
        asked.Should().ContainSingle().Which.Should().Be(SaveOverQuestion("over.txt"), "the save's end decides what the file holds");
        window.DiskWatcher.HasNotice(page).Should().BeTrue();
        workspace.ReleaseWrites();

        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        window.DiskWatcher.ShowNotice();
        asked.Should().Equal(SaveOverQuestion("over.txt"));
        window.DiskWatcher.HasNotice(page).Should().BeFalse();
        page.Text.Should().Be("mine first\n");
        File.ReadAllText(path).Should().Be("mine first\n");
        announcer.Messages.Should().BeEmpty();
    }, answer: true);

    [Fact]
    public Task AFailedSaveOverAFileChangedOnDiskLeavesTheQuestionToAsk() => WithWindow(async (window, _, asked) => {
        var path = Write("failed.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        window.DiskWatcher.CanTellNow = static () => false;
        page.ReplaceRange(0, 0, "mine ");
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));
        List<string> told = [];
        window.ShowError = told.Add;
        workspace.WriteError = WorkspaceError.InUse;

        (await window.Documents.SaveAsync(page)).Should().BeFalse();

        asked.Should().Equal(SaveOverQuestion("failed.txt"));
        told.Should().ContainSingle();
        File.ReadAllText(path).Should().Be("theirs\n");
        page.Document.IsModified.Should().BeTrue();
        window.DiskWatcher.HasQuestion(page).Should().BeTrue("nothing was written over the change");
    }, answer: true);

    [Fact]
    public Task ASaveEndingWhileTheQuestionWaitsAnswersIt() => WithWindow(async (window, announcer, _) => {
        var path = Write("answered.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "mine ");
        List<string> asked = [];
        window.Documents.Ask = question => {
            asked.Add(question.Text);
            // As a save under way ending while the question is shown would: the file holds the
            // document's text, which is unmodified.
            File.WriteAllText(path, page.Text);
            page.Document.DiskContent = ContentFingerprint.Of(File.ReadAllBytes(path));
            page.Editor.IsModified = false;
            return true;
        };

        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => asked.Count == 1);

        asked.Should().Equal("answered.txt changed on disk. Reload it and lose your changes?");
        page.Text.Should().Be("mine first\n", "the file holds the saved text, not theirs");
        page.Document.IsModified.Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task AChangeRightAfterTheAppsOwnSaveIsNotMissed() => WithWindow(async (window, _, asked) => {
        var path = Write("raced.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "a ");

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        // Within the watch's batch: what tells the two apart is what the file holds.
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => page.Text == "theirs\n");

        page.Document.IsModified.Should().BeFalse();
        asked.Should().BeEmpty("the document had no unsaved changes");
    });

    [Fact]
    public Task AModifiedDocumentAsksOnceAndYesReloads() => WithWindow(async (window, _, asked) => {
        var path = Write("mine.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "edit ");

        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => page.Text == "theirs\n");

        asked.Should().Equal("mine.txt changed on disk. Reload it and lose your changes?");
        page.Document.IsModified.Should().BeFalse();
        EditorTabs.LabelOf(page).Should().Be("mine.txt");
        page.Undo().Should().BeTrue("the reload is one edit Undo takes back");
        page.Text.Should().Be("edit first\n");
    }, answer: true);

    [Fact]
    public Task NoKeepsTheChangesAndTheSameFileDoesntAskAgain() => WithWindow(async (window, _, asked) => {
        var path = Write("kept.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "edit ");

        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => asked.Count == 1);

        page.Text.Should().Be("edit first\n");
        page.Document.IsModified.Should().BeTrue();
        window.DiskWatcher.HasNotice(page).Should().BeFalse();

        var checks = window.DiskWatcher.ChecksDone;
        File.WriteAllText(path, "theirs\n");
        await WaitForCheck(window, checks);
        asked.Should().HaveCount(1, "the same file was asked about once");

        File.WriteAllText(path, "theirs again\n");
        await Gui.WaitUntil(() => asked.Count == 2);
        page.Text.Should().Be("edit first\n");

        (await window.Documents.SaveAsync(page)).Should().BeTrue("a save writes the document's text over the file");
        File.ReadAllText(path).Should().Be("edit first\n");
    });

    [Theory]
    [InlineData(KeyPresser.Escape)]
    [InlineData(KeyPresser.Return)]
    public Task EscapeAndEnterAnswerNoToTheQuestion(int key) => WithWindow(async (window, _, _) => {
        var path = Write("asked.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "edit ");
        window.Documents.Ask = question => QuestionDialog.Ask(window, question);
        var press = DialogCloser.PressWhenShown(key, DialogTimeout);

        File.WriteAllText(path, "theirs\n");

        (await press).Should().BeTrue("Windows' question was shown, and the key closed it");
        page.Text.Should().Be("edit first\n");
        page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task ADocumentInAnotherTabAsksWhenItsTabIsShown() => WithWindow(async (window, _, asked) => {
        var path = Write("behind.txt", "first\n");
        var behind = await OpenAsync(window, path);
        behind.ReplaceRange(0, 0, "edit ");
        var current = await OpenAsync(window, Write("front.txt", "front\n"));

        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(behind));
        asked.Should().BeEmpty("the question never comes while the user works in another tab");
        window.Tabs.Current.Should().BeSameAs(current);

        window.Tabs.Select(behind);
        await Gui.WaitUntil(() => asked.Count == 1);
        window.DiskWatcher.HasNotice(behind).Should().BeFalse();
        behind.Text.Should().Be("edit first\n");
    });

    [Fact]
    public Task NothingIsAskedUntilTheWindowIsActive() => WithWindow(async (window, _, asked) => {
        var path = Write("later.txt", "first\n");
        var page = await OpenAsync(window, path);
        page.ReplaceRange(0, 0, "edit ");
        window.DiskWatcher.CanTellNow = static () => false;

        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => window.DiskWatcher.HasNotice(page));
        asked.Should().BeEmpty();

        // As the window does when it becomes active.
        window.DiskWatcher.CanTellNow = static () => true;
        window.DiskWatcher.ShowNoticeLater();
        await Gui.WaitUntil(() => asked.Count == 1);
    });

    [Fact]
    public Task ADeletedFileKeepsItsTabAndTextMarkedModifiedAndSaysSoOnce() => WithWindow(async (window, announcer, asked) => {
        var path = Write("gone.txt", "first\n");
        var page = await OpenAsync(window, path);

        File.Delete(path);
        await Gui.WaitUntil(() => page.Document.IsDeletedFromDisk);

        window.Tabs.Pages.Should().Contain(page);
        page.Text.Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue("closing it asks to save");
        EditorTabs.LabelOf(page).Should().Be("*gone.txt (deleted)");
        announcer.Messages.Should().Equal("gone.txt was deleted on disk. Its text stays open, unsaved.");
        asked.Should().BeEmpty();

        await window.DiskWatcher.ApplyChangesAsync(
            new LocalWorkspace(folder),
            [new WorkspaceChange(WorkspaceChangeKind.Rescan, folder)]
        );
        announcer.Messages.Should().HaveCount(1, "it's said once");

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsDeletedFromDisk.Should().BeFalse();
        EditorTabs.LabelOf(page).Should().Be("gone.txt");
    });

    [Fact]
    public Task ADeletedFileInAnotherTabIsSaidWhenItsTabIsShown() => WithWindow(async (window, announcer, _) => {
        var path = Write("away.txt", "first\n");
        var behind = await OpenAsync(window, path);
        await OpenAsync(window, Write("front.txt", "front\n"));

        File.Delete(path);
        await Gui.WaitUntil(() => behind.Document.IsDeletedFromDisk);
        announcer.Messages.Should().BeEmpty();
        EditorTabs.LabelOf(behind).Should().Be("*away.txt (deleted)", "the tab says so at once");

        window.Tabs.Select(behind);
        await Gui.WaitUntil(() => announcer.Messages.Count == 1);
        announcer.Messages.Should().Equal("away.txt was deleted on disk. Its text stays open, unsaved.");
    });

    [Fact]
    public Task AFileBackAsItWasLeavesTheDocumentUnmodified() => WithWindow(async (window, _, asked) => {
        var path = Write("back.txt", "first\n");
        var page = await OpenAsync(window, path);
        File.Delete(path);
        await Gui.WaitUntil(() => page.Document.IsDeletedFromDisk);

        File.WriteAllText(path, "first\n");
        await Gui.WaitUntil(() => !page.Document.IsDeletedFromDisk);

        page.Document.IsModified.Should().BeFalse();
        EditorTabs.LabelOf(page).Should().Be("back.txt");
        asked.Should().BeEmpty();
    });

    [Fact]
    public Task AFileBackChangedReloadsWhenTheUserChangedNothing() => WithWindow(async (window, _, asked) => {
        var path = Write("returned.txt", "first\n");
        var page = await OpenAsync(window, path);
        File.Delete(path);
        await Gui.WaitUntil(() => page.Document.IsDeletedFromDisk);

        File.WriteAllText(path, "second\n");
        await Gui.WaitUntil(() => page.Text == "second\n");

        page.Document.IsDeletedFromDisk.Should().BeFalse();
        page.Document.IsModified.Should().BeFalse();
        asked.Should().BeEmpty();
    });

    [Fact]
    public Task LineEndingsChangedOnDiskChangeTheFormatAlone() => WithWindow(async (window, _, _) => {
        var path = Write("endings.txt", "first\nsecond\n");
        var page = await OpenAsync(window, path);
        page.Document.Format.LineEnding.Should().Be(LineEnding.Lf);

        File.WriteAllText(path, "first\r\nsecond\r\n");
        await Gui.WaitUntil(() => page.Document.Format.LineEnding == LineEnding.CrLf);

        page.Text.Should().Be("first\nsecond\n");
        page.Editor.CanUndo.Should().BeFalse("the text didn't change");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task FilesOutsideTheFolderShareTheirFoldersWatchUntilTheLastTabCloses() => WithWindow(async (window, _, _) => {
        var first = await OpenAsync(window, Write("one.txt", "1\n"));
        var second = await OpenAsync(window, Write("two.txt", "2\n"));
        window.DiskWatcher.WatchedFolders.Should().Equal([folder]);

        (await window.Tabs.CloseAsync(first)).Should().BeTrue();
        window.DiskWatcher.WatchedFolders.Should().Equal([folder]);

        (await window.Tabs.CloseAsync(second)).Should().BeTrue();
        window.DiskWatcher.WatchedFolders.Should().BeEmpty();
    });

    [Fact]
    public Task AFileOutsideTheOpenFolderReloadsAndItsFoldersWatchIgnoresItsSubfolders() => WithWindow(async (window, _, asked) => {
        var project = Path.Combine(folder, "project");
        Directory.CreateDirectory(project);
        var sub = Path.Combine(folder, "sub");
        Directory.CreateDirectory(sub);
        var path = Write("outside.txt", "first\n");
        (await window.OpenFolderAsync(project)).Should().BeTrue();
        var page = await OpenAsync(window, path);
        var watch = window.DiskWatcher.Watches.Should().ContainSingle().Which;
        watch.Folder.Should().Be(folder);
        watch.IncludesSubfolders.Should().BeFalse("the file's folder alone is watched, not everything under it");
        ConcurrentQueue<WorkspaceChange> heard = new();
        watch.Changed += (_, e) => {
            foreach (var change in e.Changes) {
                heard.Enqueue(change);
            }
        };

        var inside = Path.Combine(sub, "other.txt");
        File.WriteAllText(inside, "one\n");
        File.AppendAllText(inside, "two\n");
        // After them: the watch reports in order, so what it heard of them has come once this has.
        File.WriteAllText(path, "second\n");
        await Gui.WaitUntil(() => page.Text == "second\n");
        await Gui.WaitUntil(() => heard.Any(change => change.Path == path));

        heard.Should().NotContain(
            change => change.Path.StartsWith(sub + Path.DirectorySeparatorChar, StringComparison.Ordinal),
            "a change in a subfolder of the file's folder isn't watched"
        );
        page.Document.IsModified.Should().BeFalse();
        asked.Should().BeEmpty();
    });

    [Fact]
    public Task AFoldersOwnWatchChecksOnlyTheFilesDirectlyInIt() => WithWindow(async (window, _, _) => {
        var sub = Path.Combine(folder, "sub");
        Directory.CreateDirectory(sub);
        var deeper = Path.Combine(sub, "deeper.txt");
        File.WriteAllText(deeper, "deeper\n");
        await OpenAsync(window, Write("top.txt", "top\n"));
        await OpenAsync(window, deeper);
        window.DiskWatcher.WatchedFolders.Should().BeEquivalentTo([folder, sub]);

        var checks = window.DiskWatcher.ChecksDone;
        await window.DiskWatcher.ApplyFolderChangesAsync(
            new LocalWorkspace(folder),
            folder,
            [new WorkspaceChange(WorkspaceChangeKind.Rescan, folder)]
        );
        window.DiskWatcher.ChecksDone.Should().Be(checks + 1, "a rescan of the folder checks the file directly in it");

        await window.DiskWatcher.ApplyFolderChangesAsync(
            new LocalWorkspace(folder),
            folder,
            [new WorkspaceChange(WorkspaceChangeKind.Changed, sub)]
        );
        window.DiskWatcher.ChecksDone.Should().Be(checks + 1, "the subfolder's file has its own folder's watch");

        await window.DiskWatcher.ApplyFolderChangesAsync(
            new LocalWorkspace(folder),
            sub,
            [new WorkspaceChange(WorkspaceChangeKind.Changed, deeper)]
        );
        window.DiskWatcher.ChecksDone.Should().Be(checks + 2);
    });

    [Fact]
    public Task AFileInALegacyEncodingReloadsInIt() => WithWindow(async (window, _, _) => {
        var cyrillic = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;
        const string Russian = "Съешь же ещё этих мягких французских булок, да выпей чаю.\n";
        var path = Path.Combine(folder, "legacy.txt");
        File.WriteAllBytes(path, cyrillic.GetBytes(Russian));
        var page = await OpenAsync(window, path);
        page.Document.Format.CodePage.Should().Be(1251);

        File.WriteAllBytes(path, cyrillic.GetBytes("Да.\n"));
        await Gui.WaitUntil(() => page.Text == "Да.\n");

        page.Document.Format.CodePage.Should().Be(1251);
    });

    [Fact]
    public Task AFileThatTurnedBinaryReloadsReadOnlyWithoutMovingTheFocus() => WithWindow(async (window, _, asked) => {
        var path = Write("data.txt", "text\n");
        var page = await OpenAsync(window, path);
        var front = await OpenAsync(window, Write("front.txt", "front\n"));
        var focused = Window.FindFocus();
        focused.Should().BeSameAs(front.Editor);

        File.WriteAllBytes(path, [(byte)'a', 0, (byte)'b', (byte)'c', (byte)'\n']);
        await Gui.WaitUntil(() => page.Document.IsBinary);

        page.Text.Should().Be("a\u2400bc\n");
        page.Document.IsReadOnly.Should().BeTrue();
        page.Document.IsModified.Should().BeFalse();
        Window.FindFocus().Should().BeSameAs(focused, "a reload in another tab leaves the focus alone");
        window.Tabs.Current.Should().BeSameAs(front);
        asked.Should().BeEmpty();
    });

    [Fact]
    public void AReloadReadsUnicodeFilesByTheirOwnMarksAndKeepsALegacyCodePage() {
        DiskChangeWatcher.ReloadCodePage(new TextFileFormat(CodePage.Utf8, true, LineEnding.Lf)).Should().BeNull();
        DiskChangeWatcher.ReloadCodePage(new TextFileFormat(CodePage.Utf16BigEndian, true, LineEnding.Lf)).Should().BeNull();
        DiskChangeWatcher.ReloadCodePage(new TextFileFormat(CodePage.Windows1252, false, LineEnding.CrLf))
            .Should().Be(CodePage.Windows1252);
    }

    [Fact]
    public void AFingerprintTellsContentsApart() {
        ContentFingerprint.Of("same"u8).Should().Be(ContentFingerprint.Of("same"u8));
        ContentFingerprint.Of("same"u8).Should().NotBe(ContentFingerprint.Of("Same"u8));
        ContentFingerprint.Of([]).Length.Should().Be(0);
    }
}
