using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using WxKit;

namespace Oire.Stilion.Tests.Documents;

/// <summary>
/// Opening a file that takes long, or is so large that the user is asked first: when the dialog shows, what it says, where the
/// focus is, canceling at each stage, what goes wrong while it shows; the question's words and answers; and what else takes a
/// file's size into account.
/// </summary>
/// <remarks>The dialog runs its own event loop, as for the user: what a test awaits goes on inside it.</remarks>
public sealed class LargeFileOpeningTests: IDisposable {
    private const int Megabyte = 1024 * 1024;

    /// <summary>A text long enough to go in in several pieces.</summary>
    private static readonly string LongText = String.Concat(Enumerable.Repeat("INSERT INTO users VALUES (1);\n", 20_000));

    private readonly string folder = Directory.CreateTempSubdirectory("stilion-large-").FullName;
    private readonly CapturingAnnouncer announcer = new();
    private readonly List<string> asked = [];
    private readonly List<string> errors = [];

    public LargeFileOpeningTests() => File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>
    /// Runs <paramref name="body"/> with a window shown in the background, whose dialog shows at once, and whose workspace's
    /// reads wait to be let go.
    /// </summary>
    private Task WithWindow(Func<MainWindow, GatedWorkspace, Task> body, SettingsService? settings = null) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build(announcer, settings: settings);
        await using GatedWorkspace workspace = new(folder);
        try {
            window.Size = window.FromDip(new Size(800, 600));
            window.Documents.Openings.Delay = TimeSpan.FromMilliseconds(20);
            window.Documents.Ask = question => throw new InvalidOperationException($"Asked: {question.Text}");
            window.ShowError = errors.Add;
            MainWindowBuilder.ShowInBackground(window);
            await body(window, workspace);
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }
        }
    });

    private string WriteFile(string name, string text) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Waits for the dialog.</summary>
    private static async Task<OpeningDialog> WaitForDialog(MainWindow window) {
        await Gui.WaitUntil(() => window.Documents.Openings.Shown?.Dialog is { IsModal: true });
        return window.Documents.Openings.Shown!.Dialog!;
    }

    /// <summary>Answers each question with <paramref name="answer"/>, keeping its words.</summary>
    private void Answer(MainWindow window, bool answer) => window.Documents.Ask = question => {
        asked.Add(question.Text);
        question.IsNoDefault.Should().BeTrue("Enter opens nothing by accident");
        return answer;
    };

    [Fact]
    public Task AFileThatOpensAtOnceShowsNoDialog() => WithWindow(async (window, workspace) => {
        window.Documents.Openings.Delay = TimeSpan.FromSeconds(30);
        window.Documents.Openings.ShowDialog = _ => throw new InvalidOperationException("The dialog came.");
        workspace.Release();

        var page = await window.Documents.OpenAsync(workspace, WriteFile("a.txt", "a\n"));

        page!.Text.Should().Be("a\n");
        window.Documents.Openings.Shown.Should().BeNull();
        announcer.Messages.Should().BeEmpty();
        FileOpenings.DefaultDelay.Should().Be(TimeSpan.FromSeconds(1));
    });

    [Fact]
    public Task ASlowFileShowsHowFarItHasComeThenGetsTheFocus() => WithWindow(async (window, workspace) => {
        var path = WriteFile("slow.txt", new string('a', 1000));

        var opening = window.Documents.OpenAsync(workspace, path);
        var dialog = await WaitForDialog(window);

        dialog.Title.Should().Be("Opening slow.txt");
        dialog.CancelButton.HasFocus.Should().BeTrue();
        dialog.IsIndeterminate.Should().BeTrue("nothing has come yet");
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty("the dialog says it");
        window.Tabs.Count.Should().Be(1);
        window.Page.Document.IsUntitled.Should().BeTrue("the file is still being read");

        workspace.ReadProgress!.Report(300);
        await Gui.WaitUntil(() => dialog.Progress.Value > 0);
        dialog.IsIndeterminate.Should().BeFalse();
        dialog.Progress.Value.Should().BeInRange(29, 30);
        workspace.ReadProgress.Report(800);
        await Gui.WaitUntil(() => dialog.Progress.Value >= 79);
        announcer.Messages.Should().HaveCount(2).And.OnlyContain(static message => message.EndsWith("% done.", StringComparison.Ordinal));

        workspace.Release();
        var page = await opening;

        window.Documents.Openings.Shown.Should().BeNull();
        await Gui.WaitUntil(() => dialog.IsDisposed);
        page.Should().BeSameAs(window.Page);
        page!.Editor.HasFocus.Should().BeTrue();
        page.Document.Path.Should().Be(path);
        errors.Should().BeEmpty();
    });

    // A large text goes into a page of its own, which nobody sees before it's whole.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ALargeTextShowsOnceItsWhole(bool isBlank) => WithWindow(async (window, workspace) => {
        window.Documents.PiecewiseLength = 1000;
        window.Documents.WaitingTurn = TimeSpan.FromMilliseconds(1);
        var before = window.Page;
        if (!isBlank) {
            before.Editor.WriteText("mine");
        }

        var tabs = window.Tabs.Count;
        List<int> percentages = [];
        var changes = 0;
        window.Tabs.PagesChanged += (_, _) => changes++;
        workspace.Release();
        var shown = window.Documents.Openings.ShowDialog;
        window.Documents.Openings.ShowDialog = dialog => {
            changes.Should().Be(0);
            window.Tabs.Current.Should().BeSameAs(before);
            dialog.Idle += (_, e) => {
                e.Skip();
                percentages.Add(dialog.Progress.Value);
            };
            return shown(dialog);
        };
        var path = WriteFile("dump.sql", LongText);

        var page = await window.Documents.OpenAsync(workspace, path);

        percentages.Should().BeInAscendingOrder();
        page!.Text.Should().Be(LongText);
        page.Editor.Value.Should().Be(LongText);
        page.Should().BeSameAs(window.Tabs.Current);
        page.Editor.HasFocus.Should().BeTrue();
        page.Editor.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
        page.Document.DiskContent.Should().Be(ContentFingerprint.Of(File.ReadAllBytes(path)));
        before.IsDisposed.Should().Be(isBlank, "it takes the place of a blank tab alone");
        window.Tabs.Count.Should().Be(isBlank ? tabs : tabs + 1);
        window.Tabs.Book.GetPageText(window.Tabs.Pages.ToList().IndexOf(page)).Should().Be("dump.sql");

        // Saved, it's the same file.
        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        File.ReadAllText(path).Should().Be(LongText);
    });

    [Theory]
    [InlineData("reading")]
    [InlineData("the .editorconfig file")]
    [InlineData("filling")]
    public Task CancelStopsItAtAnyStageAndLeavesNoTab(string stage) => WithWindow(async (window, workspace) => {
        window.Documents.PiecewiseLength = 1000;
        window.Documents.WaitingTurn = TimeSpan.FromMilliseconds(1);
        var before = window.Page;
        window.Splitter.ShowPane();
        window.Explorer.Tree.SetFocus();
        var children = window.Tabs.Book.Children.Count;
        var path = WriteFile("dump.sql", String.Concat(Enumerable.Repeat(LongText, 20)));
        if (stage != "reading") {
            workspace.Release();
        }

        if (stage == "the .editorconfig file") {
            workspace.HoldReadsOf(Path.Combine(folder, ".editorconfig"));
        }

        var opening = window.Documents.OpenAsync(workspace, path);
        var dialog = await WaitForDialog(window);
        if (stage == "filling") {
            await Gui.WaitUntil(() => window.Tabs.Book.Children.Count > children && !dialog.IsIndeterminate);
        }

        ButtonClicker.Click(dialog, dialog.CancelButton);

        (await opening.WaitAsync(Gui.Timeout)).Should().BeNull();
        window.Documents.Openings.Shown.Should().BeNull();
        window.Tabs.Pages.Should().Equal(before);
        window.Tabs.Book.Children.Count.Should().Be(children, "what was filled is gone");
        window.Explorer.Tree.HasFocus.Should().BeTrue("the focus goes back where it was");
        errors.Should().BeEmpty("the user knows");
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
        workspace.ReleaseReads();

        // It can be opened again.
        workspace.Release();
        window.Documents.Openings.Delay = TimeSpan.FromSeconds(30);
        (await window.Documents.OpenAsync(workspace, path)).Should().NotBeNull();
    });

    [Fact]
    public Task AFailureWhileTheDialogShowsIsSaidOnceItsGone() => WithWindow(async (window, workspace) => {
        var path = WriteFile("gone.txt", "soon gone\n");
        var isShown = true;
        window.ShowError = message => {
            isShown = window.Documents.Openings.Shown is not null || !window.IsEnabled;
            errors.Add(message);
        };

        var opening = window.Documents.OpenAsync(workspace, path);
        await WaitForDialog(window);
        File.Delete(path);
        workspace.Release();

        (await opening).Should().BeNull();
        errors.Should().Equal("Stilion couldn't open gone.txt: the file isn't there.");
        isShown.Should().BeFalse("the message box is over the window alone");
        window.Page.Editor.HasFocus.Should().BeTrue();
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
    });

    [Fact]
    public Task AFileTheUserWentOnFromShowsNoDialogAndLeavesNoPage() => WithWindow(async (window, workspace) => {
        window.Documents.PiecewiseLength = 1000;
        window.Documents.Openings.ShowDialog = _ => throw new InvalidOperationException("The dialog came.");
        var children = window.Tabs.Book.Children.Count;
        var isWanted = false;
        var isAsked = false;

        var opening = window.Documents.OpenAsync(workspace, WriteFile("dump.sql", LongText), () => {
            isAsked = true;
            return isWanted;
        });
        await Gui.WaitUntil(() => isAsked);
        workspace.Release();

        (await opening).Should().BeNull();
        window.Tabs.Book.Children.Count.Should().Be(children);
        window.Tabs.Count.Should().Be(1);
    });

    // As when Windows ends the session, or another window's File, Exit closes them all.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheWindowGoingEndsTheOpening(bool isFilling) => WithWindow(async (window, workspace) => {
        window.Documents.PiecewiseLength = 1000;
        window.Documents.WaitingTurn = TimeSpan.FromMilliseconds(1);
        var opening = window.Documents.OpenAsync(workspace, WriteFile("dump.sql", String.Concat(Enumerable.Repeat(LongText, 20))));
        var dialog = await WaitForDialog(window);
        if (isFilling) {
            workspace.Release();
            await Gui.WaitUntil(() => dialog.Progress.Value > 10);
        }

        window.Destroy();

        (await opening.WaitAsync(Gui.Timeout)).Should().BeNull();
        await Gui.WaitUntil(() => window.IsDisposed);
        errors.Should().BeEmpty();
    });

    // The user started both before the first one's dialog came.
    [Fact]
    public Task OneDialogShowsAtATime() => WithWindow(async (window, workspace) => {
        await using GatedWorkspace other = new(folder);
        var first = window.Documents.OpenAsync(workspace, WriteFile("first.txt", "first\n"));
        window.Documents.Openings.Delay = TimeSpan.FromMilliseconds(100);
        var second = window.Documents.OpenAsync(other, WriteFile("second.txt", "second\n"));
        (await WaitForDialog(window)).Title.Should().Be("Opening first.txt");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        window.Documents.Openings.Shown!.Name.Should().Be("first.txt");

        workspace.Release();
        (await first).Should().NotBeNull();
        (await WaitForDialog(window)).Title.Should().Be("Opening second.txt");
        other.Release();
        (await second).Should().NotBeNull();

        window.Tabs.Pages.Select(static page => page.DocumentName).Should().Equal("first.txt", "second.txt");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AVeryLargeFileAsksFirst(bool answer) => WithWindow(async (window, workspace) => {
        window.Documents.UnaskedFileBytes = Megabyte;
        window.Documents.ReadFreeMemory = static () => Int64.MaxValue;
        window.Splitter.ShowPane();
        window.Explorer.Tree.SetFocus();
        var path = WriteFile("dump.sql", new string('a', Megabyte + 1));
        Answer(window, answer);
        workspace.Release();

        var page = await window.Documents.OpenAsync(workspace, path);

        asked.Should().Equal("dump.sql is 2 MB. Opening it takes about 1 second and 0.0 GB of memory. Open it?");
        (page is not null).Should().Be(answer);
        window.Tabs.Count.Should().Be(1);
        window.Explorer.Tree.HasFocus.Should().Be(!answer, "the focus goes back where it was, or to the file");
        workspace.ReadCount.Should().Be(answer ? 2 : 0, "nothing is read before the user agreed: the file, and .editorconfig");
        errors.Should().BeEmpty();
    });

    [Theory]
    [InlineData(150, 2048, "dump.sql is 150 MB. Opening it takes about 15 seconds and 1.2 GB of memory. Open it?")]
    [InlineData(150, 700, "dump.sql is 150 MB. Opening it takes about 15 seconds and 1.2 GB of memory. Only 0.7 GB is free, so the computer may run out of memory. Open it anyway?")]
    [InlineData(101, null, "dump.sql is 101 MB. Opening it takes about 10 seconds and 0.8 GB of memory. Open it?")]
    public Task TheQuestionSaysWhatItCosts(int megabytes, int? freeMegabytes, string expected) => WithWindow(async (window, _) => {
        // Only its size: none of it is written or read.
        var path = Path.Combine(folder, "dump.sql");
        await using (var file = File.Create(path)) {
            file.SetLength((long)megabytes * Megabyte);
        }

        window.Documents.MaximumFileBytes = 1024L * Megabyte;
        window.Documents.ReadFreeMemory = () => freeMegabytes * (long)Megabyte;
        Answer(window, false);

        (await window.OpenAsync(path)).Should().BeNull();

        asked.Should().Equal(expected);
    });

    [Fact]
    public Task AFileOverTheLargestSizeIsRefusedWithoutAQuestion() => WithWindow(async (window, _) => {
        var path = Path.Combine(folder, "dump.sql");
        await using (var file = File.Create(path)) {
            file.SetLength(((long)DocumentService.MaximumFileMegabytes * Megabyte) + 1);
        }

        (await window.OpenAsync(path)).Should().BeNull();

        errors.Should().Equal(String.Create(
            CultureInfo.InvariantCulture,
            $"dump.sql is {DocumentService.MaximumFileMegabytes + 1} MB. Stilion opens files up to {DocumentService.MaximumFileMegabytes} MB."
        ));
    });

    // The question comes once the size is known, with nothing over the window; the wait starts anew after it.
    [Fact]
    public Task TheDialogComesAfterTheQuestion() => WithWindow(async (window, workspace) => {
        window.Documents.UnaskedFileBytes = 10;
        window.Documents.Ask = _ => {
            window.Documents.Openings.Shown.Should().BeNull();
            return true;
        };

        var opening = window.Documents.OpenAsync(workspace, WriteFile("a.bin", "this is text \0 and there is more of it\n"));
        await WaitForDialog(window);
        // Binary: it's asked about again, once it's read, and the dialog goes first.
        workspace.Release();

        (await opening)!.Document.IsBinary.Should().BeTrue();
        window.Page.Editor.IsEditable.Should().BeFalse();
    });

    [Fact]
    public void AStatusOfTheComputersMemoryIsReal() {
        Oire.Stilion.Interop.MemoryStatus.ReadFree().Should().BePositive().And.BeLessThan(1L << 45);
    }

    [Theory]
    [InlineData(10, 0.5, 0, 50)]
    [InlineData(10, 1, 0, 100)]
    [InlineData(10, 0.5, 20, 25)]
    [InlineData(1, 1, 9, 10)]
    [InlineData(5, 0, 9, 0)]
    [InlineData(0, 0.5, 9, 0)]
    public void ReadingTakesItsShareOfTheTime(int elapsed, double share, int rest, int percent) =>
        FileOpening.PercentOf(TimeSpan.FromSeconds(elapsed), share, TimeSpan.FromSeconds(rest)).Should().Be(percent);

    // It came by itself: the user hasn't left the document, so it isn't saved yet.
    [Fact]
    public Task TheDialogDoesntSaveTheDocumentTheFocusLeavesForIt() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        return WithWindow(async (window, workspace) => {
            var mine = WriteFile("mine.txt", "on disk\n");
            await window.OpenAsync(mine);
            var page = window.Page;
            page.Editor.WriteText("changed ");
            var opening = window.Documents.OpenAsync(workspace, WriteFile("slow.txt", "slow\n"));
            var dialog = await WaitForDialog(window);
            page.Editor.HasFocus.Should().BeFalse();
            await Task.Delay(100, TestContext.Current.CancellationToken);

            await window.AutoSaver.Saving;
            window.AutoSaver.SavesTried.Should().Be(0);
            File.ReadAllText(mine).Should().Be("on disk\n");

            ButtonClicker.Click(dialog, dialog.CancelButton);
            await opening;
            page.Editor.HasFocus.Should().BeTrue();
            window.AutoSaver.SavesTried.Should().Be(0, "the user is back in it");

            // Leaving it does.
            window.Splitter.ShowPane();
            window.Explorer.Tree.SetFocus();
            await Gui.WaitUntil(() => window.AutoSaver.SavesTried == 1);
            await window.AutoSaver.Saving;
            File.ReadAllText(mine).Should().Be("changed on disk\n");
        }, settings);
    }

    // Leaving a document for the file that opened saves it, whether the dialog came in between or not.
    [Fact]
    public Task TheDocumentLeftForTheFileIsSavedOnceItIsOpen() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        return WithWindow(async (window, workspace) => {
            var mine = WriteFile("mine.txt", "on disk\n");
            await window.OpenAsync(mine);
            window.Page.Editor.WriteText("changed ");
            var opening = window.Documents.OpenAsync(workspace, WriteFile("slow.txt", "slow\n"));
            await WaitForDialog(window);

            workspace.Release();
            await opening;

            await Gui.WaitUntil(() => window.AutoSaver.SavesTried == 1);
            await window.AutoSaver.Saving;
            File.ReadAllText(mine).Should().Be("changed on disk\n");
        }, settings);
    }

    [Fact]
    public Task ReopeningALargeFileShowsTheDialogAndCanBeCanceled() => WithWindow(async (window, workspace) => {
        window.Documents.PiecewiseLength = 1000;
        window.Documents.UnaskedFileBytes = 2000;
        Answer(window, true);
        workspace.Release();
        var path = WriteFile("dump.sql", LongText);
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        asked.Should().ContainSingle();
        window.Documents.ChooseEncoding = (_, _, _) => EncodingDialog.ChoicesFor(false).First(static choice => choice.CodePage == 1251);
        workspace.HoldReadsOf(path);

        var reopening = window.Documents.ReopenWithEncodingAsync(page);
        var dialog = await WaitForDialog(window);
        ButtonClicker.Click(dialog, dialog.CancelButton);
        (await reopening).Should().BeFalse();
        workspace.ReleaseReads();
        page.Document.Format.CodePage.Should().Be(65001);
        window.Page.Should().BeSameAs(page);
        page.Editor.HasFocus.Should().BeTrue();

        window.Documents.Openings.Delay = TimeSpan.FromSeconds(30);
        page.IsWordWrapped = true;
        (await window.Documents.ReopenWithEncodingAsync(page)).Should().BeTrue();

        asked.Should().ContainSingle("the user agreed to its size as it opened");
        window.Tabs.Count.Should().Be(1);
        window.Page.Document.Format.CodePage.Should().Be(1251);
        window.Page.Document.Path.Should().Be(path);
        window.Page.Text.Should().Be(LongText);
        window.Page.IsWordWrapped.Should().BeTrue();
        window.Page.Editor.HasFocus.Should().BeTrue();
        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
        File.ReadAllText(path).Should().Be(LongText);
    });

    // A log that grows past what opens unasked would take the memory while nobody asked for it.
    [Fact]
    public Task AFileThatGrowsPastWhatOpensUnaskedIsReadAgainOnlyIfTheUserAgreedToMore() => WithWindow(async (window, _) => {
        Answer(window, true);
        window.Documents.UnaskedFileBytes = 100;
        window.Documents.MaximumFileBytes = 1000;
        var small = (await window.OpenAsync(WriteFile("small.log", "small")))!;
        var large = (await window.OpenAsync(WriteFile("large.log", new string('a', 200))))!;

        window.Documents.ReloadLimitOf(small.Document).Should().Be(100);
        window.Documents.ReloadLimitOf(large.Document).Should().Be(1000);
        WriteFile("small.log", new string('b', 150));
        WriteFile("large.log", new string('b', 250));
        await window.DiskWatcher.CheckFilesAsync([small, large]);

        small.Text.Should().Be("small");
        large.Text.Should().Be(new string('b', 250));

        // Saving over the one that wasn't read asks, whatever its size.
        Answer(window, false);
        asked.Clear();
        (await window.Documents.SaveAsync(small)).Should().BeFalse();
        asked.Should().Equal("small.log changed on disk since Stilion read it. Save over it?");
    });

    // Nothing watches a file until its tab is there, many seconds after it was read.
    [Fact]
    public Task AFileChangedWhileItsTextGoesInIsReadAgain() => WithWindow(async (window, workspace) => {
        window.Documents.PiecewiseLength = 1000;
        window.Documents.WaitingTurn = TimeSpan.FromMilliseconds(1);
        workspace.Release();
        var path = WriteFile("dump.sql", String.Concat(Enumerable.Repeat(LongText, 5)));

        var opening = window.Documents.OpenAsync(workspace, path);
        var dialog = await WaitForDialog(window);
        await Gui.WaitUntil(() => dialog.Progress.Value > 10);
        File.WriteAllText(path, "written meanwhile\n");
        var page = await opening;

        await Gui.WaitUntil(() => page!.Text == "written meanwhile\n");
        page!.Document.IsModified.Should().BeFalse();
        errors.Should().BeEmpty();
    });

    [Fact]
    public Task WhenTheMemoryRunsOutItsSaid() => WithWindow(async (window, workspace) => {
        workspace.ReadFailure = new OutOfMemoryException();
        workspace.Release();

        (await window.Documents.OpenAsync(workspace, WriteFile("dump.sql", "text"))).Should().BeNull();

        errors.Should().Equal("Stilion couldn't open dump.sql: there isn't enough memory free.");
        window.Tabs.Count.Should().Be(1);
    });

    /// <summary>Has the memory run out as the second piece of any text goes in.</summary>
    private static void RunOutOfMemory(MainWindow window) {
        var pieces = 0;
        window.Tabs.BeforePiece = () => {
            if (++pieces == 2) {
                throw new OutOfMemoryException();
            }
        };
    }

    // Whether the text goes in at once, on the tab, or into a page of its own.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public Task WhenTheMemoryRunsOutAsTheTextGoesInNoTabHasPartOfIt(bool isInPieces, bool isBlank) => WithWindow(async (window, workspace) => {
        if (isInPieces) {
            window.Documents.PiecewiseLength = 1000;
        }

        window.Documents.Openings.Delay = TimeSpan.FromSeconds(30);
        workspace.Release();
        var before = window.Page;
        if (!isBlank) {
            before.Editor.WriteText("mine");
        }

        var children = window.Tabs.Book.Children.Count;
        var path = WriteFile("dump.sql", LongText);
        RunOutOfMemory(window);

        (await window.Documents.OpenAsync(workspace, path)).Should().BeNull();

        errors.Should().Equal("Stilion couldn't open dump.sql: there isn't enough memory free.");
        window.Tabs.Find(workspace.Kind, path).Should().BeNull();
        if (isInPieces || !isBlank) {
            window.Tabs.Pages.Should().Equal(before);
            window.Tabs.Book.Children.Count.Should().Be(children);
            before.Text.Should().Be(isBlank ? "" : "mine");
            before.Editor.HasFocus.Should().BeTrue();
        } else {
            // The blank tab had taken the file's name by then.
            window.Tabs.Count.Should().Be(0);
            window.Tabs.EmptyArea.HasFocus.Should().BeTrue();
        }

        File.ReadAllText(path).Should().Be(LongText);

        // It can be opened again.
        window.Tabs.BeforePiece = null;
        (await window.Documents.OpenAsync(workspace, path))!.Text.Should().Be(LongText);
    });

    // A save asked for meanwhile waits until the file is read again, and then has nothing to write.
    [Fact]
    public Task WhenTheMemoryRunsOutAsAFileIsReopenedItsTabGoesAndTheFileStays() => WithWindow(async (window, workspace) => {
        window.Documents.Openings.Delay = TimeSpan.FromSeconds(30);
        workspace.Release();
        var path = WriteFile("dump.sql", LongText);
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        window.Documents.ChooseEncoding = (_, _, _) => EncodingDialog.ChoicesFor(false).First(static choice => choice.CodePage == 1251);
        workspace.HoldReadsOf(path);
        RunOutOfMemory(window);

        var reopening = window.Documents.ReopenWithEncodingAsync(page);
        await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
        var saving = window.Documents.SaveAsync(page);
        window.Documents.WritesWaiting.Should().Be(1);
        workspace.ReleaseReads();

        (await reopening.WaitAsync(Gui.Timeout)).Should().BeFalse();
        (await saving.WaitAsync(Gui.Timeout)).Should().BeFalse();
        errors.Should().Equal("Stilion couldn't open dump.sql: there isn't enough memory free.");
        page.IsDisposed.Should().BeTrue();
        window.Tabs.Count.Should().Be(0);
        workspace.WriteCount.Should().Be(0);
        File.ReadAllText(path).Should().Be(LongText);
    });
}
