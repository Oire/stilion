using System.Globalization;
using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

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

    public void Dispose() => FolderDeleter.Delete(folder);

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

    /// <summary>
    /// Waits for the dialog, and for <paramref name="workspace"/> to be asked for the file: on a busy computer, the dialog may
    /// come first.
    /// </summary>
    /// <returns>The dialog, and what to tell how much of the file has come.</returns>
    private static async Task<(OpeningDialog Dialog, IProgress<long> ReadProgress)> WaitForReading(MainWindow window, GatedWorkspace workspace) {
        var dialog = await WaitForDialog(window);
        await Gui.WaitUntil(() => workspace.ReadProgress is not null);
        return (dialog, workspace.ReadProgress!);
    }

    /// <summary>Opens <paramref name="path"/> without the dialog, however long the computer takes to read it.</summary>
    private static async Task OpenAtOnce(MainWindow window, string path) {
        var delay = window.Documents.Openings.Delay;
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        await window.OpenAsync(path);
        window.Documents.Openings.Delay = delay;
    }

    /// <summary>Lets everything posted before it run, what follows from a lost focus above all, and the saves it began end.</summary>
    private static async Task FinishSaves(MainWindow window) {
        TaskCompletionSource posted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(posted.SetResult);
        await posted.Task;
        await window.AutoSaver.Saving;
    }

    /// <summary>Answers each question with <paramref name="answer"/>, keeping its words.</summary>
    private void Answer(MainWindow window, bool answer) => window.Documents.Ask = question => {
        asked.Add(question.Text);
        question.IsNoDefault.Should().BeTrue("Enter opens nothing by accident");
        return answer;
    };

    [Fact]
    public Task AFileThatOpensAtOnceShowsNoDialog() => WithWindow(async (window, workspace) => {
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        window.Documents.Openings.ShowDialog = _ => throw new InvalidOperationException("The dialog came.");
        workspace.Release();

        var page = await window.Documents.OpenAsync(workspace, WriteFile("a.txt", "a\n"));

        page!.Text.Should().Be("a\n");
        window.Documents.Openings.Shown.Should().BeNull();
        announcer.Messages.Should().BeEmpty();
        new FileOpenings(window).Delay.Should().Be(TimeSpan.FromSeconds(1));
    });

    [Fact]
    public Task ASlowFileShowsHowFarItHasComeThenGetsTheFocus() => WithWindow(async (window, workspace) => {
        var path = WriteFile("slow.txt", new string('a', 1000));

        var opening = window.Documents.OpenAsync(workspace, path);
        var (dialog, readProgress) = await WaitForReading(window, workspace);

        dialog.Title.Should().Be("Opening slow.txt");
        dialog.CancelButton.HasFocus.Should().BeTrue();
        dialog.IsIndeterminate.Should().BeTrue("nothing has come yet");
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty("the dialog says it");
        window.Tabs.Count.Should().Be(1);
        window.Page.Document.IsUntitled.Should().BeTrue("the file is still being read");

        readProgress.Report(300);
        await Gui.WaitUntil(() => dialog.Progress.Value > 0);
        dialog.IsIndeterminate.Should().BeFalse();
        dialog.Progress.Value.Should().BeInRange(29, 30);
        readProgress.Report(800);
        await Gui.WaitUntil(() => dialog.Progress.Value >= 79);
        announcer.Messages.Should().BeEmpty("the screen reader reads the title, and the bar");

        workspace.Release();
        var page = await opening;

        window.Documents.Openings.Shown.Should().BeNull();
        await Gui.WaitUntil(() => dialog.IsDisposed);
        page.Should().BeSameAs(window.Page);
        page!.Editor.HasFocus.Should().BeTrue();
        page.Document.Path.Should().Be(path);
        errors.Should().BeEmpty();
    });

    // The text goes in on the GUI thread, which the screen reader's question waits for. Too seldom free, it would leave the bar
    // standing, then closed. Each piece takes 25 ms here at least, so a turn of 100 ms has four at most, however fast the
    // computer is, and fewer on a slow one.
    [Fact]
    public async Task AScreenReaderCanFollowTheBarWhileALargeTextGoesIn() {
        using ProgressReader reader = new();
        List<int> shown = [];
        var (pieces, atOnce, mostAtOnce) = (0, 0, 0);
        await WithWindow(async (window, workspace) => {
            window.Documents.PiecewiseLength = 1000;
            window.Tabs.BeforePiece = () => {
                shown.Add(window.Documents.Openings.Shown!.Dialog!.Progress.Value);
                pieces++;
                mostAtOnce = Math.Max(mostAtOnce, ++atOnce);
                // Runs once the GUI thread is free, as what answers the screen reader does.
                Application.Post(() => atOnce = 0);
                Thread.Sleep(25);
            };
            var opening = window.Documents.OpenAsync(workspace, WriteFile("dump.sql", String.Concat(Enumerable.Repeat(LongText, 4))));
            var (dialog, readProgress) = await WaitForReading(window, workspace);
            // A quarter is read, so there's a percentage to fall back from while the text is decoded.
            readProgress.Report(LongText.Length);
            await Gui.WaitUntil(() => dialog.Progress.Value > 0);
            shown.Add(dialog.Progress.Value);

            workspace.Release();
            (await opening).Should().NotBeNull();
        });

        pieces.Should().BeGreaterThan(60, "or this test shows nothing");
        mostAtOnce.Should().BeLessThanOrEqualTo(5, "the GUI thread is free every 100 ms");
        shown.Should().BeInAscendingOrder("it never falls back");
        var read = reader.Readings.Select(static reading => Int32.Parse(reading.Value!.TrimEnd('%'), CultureInfo.InvariantCulture)).ToList();
        read.Should().BeInAscendingOrder();
        var values = shown.Distinct().ToList();
        // Most of them here; a busy computer gives the reader fewer turns, while the GUI thread is as free as above.
        read.Intersect(values).Should().HaveCountGreaterThanOrEqualTo(values.Count / 4, "the bar is followed, not read once or twice");
        read[^1].Should().BeGreaterThan(80, "it was followed to the end");
        reader.Readings.Should().OnlyContain(static reading => reading.Name == "Progress:");
        announcer.Messages.Should().BeEmpty("the bar is the screen reader's to read");
    }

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
        var path = WriteFile("dump.sql", String.Concat(Enumerable.Repeat(LongText, 5)));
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
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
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
        var opening = window.Documents.OpenAsync(workspace, WriteFile("dump.sql", String.Concat(Enumerable.Repeat(LongText, 5))));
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

    // The second one's time is over while the first one's dialog shows.
    [Fact]
    public Task OneDialogShowsAtATime() => WithWindow(async (window, workspace) => {
        await using GatedWorkspace other = new(folder);
        var first = window.Documents.OpenAsync(workspace, WriteFile("first.txt", "first\n"));
        (await WaitForDialog(window)).Title.Should().Be("Opening first.txt");
        var second = window.Documents.OpenAsync(other, WriteFile("second.txt", "second\n"));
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

    // The window has no focus to ask for then, as when the user is in another application.
    [Fact]
    public Task AQuestionThatFollowsTheDialogAnsweredNoGivesTheFocusBackWhereItWas() => WithWindow(async (window, workspace) => {
        window.Splitter.ShowPane();
        window.Explorer.Tree.SetFocus();
        Answer(window, false);

        var opening = window.Documents.OpenAsync(workspace, WriteFile("a.bin", "this is text \0 and there is more of it\n"));
        await WaitForDialog(window);
        workspace.Release();

        (await opening).Should().BeNull();
        asked.Should().ContainSingle();
        window.Explorer.Tree.HasFocus.Should().BeTrue();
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
            await OpenAtOnce(window, mine);
            var page = window.Page;
            page.Editor.WriteText("changed ");
            var opening = window.Documents.OpenAsync(workspace, WriteFile("slow.txt", "slow\n"));
            var dialog = await WaitForDialog(window);
            page.Editor.HasFocus.Should().BeFalse();

            await FinishSaves(window);
            window.AutoSaver.SavesTried.Should().Be(0);
            File.ReadAllText(mine).Should().Be("on disk\n");

            ButtonClicker.Click(dialog, dialog.CancelButton);
            await opening;
            page.Editor.HasFocus.Should().BeTrue();
            await FinishSaves(window);
            window.AutoSaver.SavesTried.Should().Be(0, "the user is back in it");

            // Leaving it does.
            window.Splitter.ShowPane();
            window.Explorer.Tree.SetFocus();
            await Gui.WaitUntil(() => window.AutoSaver.SavesTried == 1);
            await window.AutoSaver.Saving;
            File.ReadAllText(mine).Should().Be("changed on disk\n");
        }, settings);
    }

    // As its dialog closes, the focus comes back to the editor, goes and comes back again. What the last loss asks for runs
    // after that, when the user may have typed already.
    [Fact]
    public Task TheDialogDoesntSaveTheDocumentItOpened() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        return WithWindow(async (window, workspace) => {
            var path = WriteFile("slow.txt", "on disk\n");
            var opening = window.Documents.OpenAsync(workspace, path);
            await WaitForDialog(window);
            workspace.Release();
            await opening;

            window.Page.Editor.WriteText("changed ");
            window.Page.Editor.HasFocus.Should().BeTrue();
            await FinishSaves(window);

            window.AutoSaver.SavesTried.Should().Be(0);
            File.ReadAllText(path).Should().Be("on disk\n");
        }, settings);
    }

    // It comes by itself too: the file took long to read.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task WhatFollowsTheDialogDoesntSaveTheDocumentEither(bool isMessage) {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        return WithWindow(async (window, workspace) => {
            var mine = WriteFile("mine.txt", "on disk\n");
            await OpenAtOnce(window, mine);
            var page = window.Page;
            page.Editor.WriteText("changed ");
            Task<bool>? closing = null;
            if (isMessage) {
                workspace.ReadFailure = new WorkspaceException(WorkspaceError.Other, mine, "Reading fails in this test.");
                window.ShowError = message => {
                    errors.Add(message);
                    ShowUntilEscape(message);
                };
            } else {
                window.Documents.Ask = question => {
                    asked.Add(question.Text);
                    ShowUntilEscape(question.Text);
                    return false;
                };
            }

            // A real one, which runs what was posted while it's open.
            void ShowUntilEscape(string text) {
                closing = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5));
                MessageBox.Show(text, App.Name, MessageDialogStyle.Ok, window);
            }

            var opening = window.Documents.OpenAsync(workspace, WriteFile("a.bin", "this is text \0 and there is more of it\n"));
            await WaitForDialog(window);
            workspace.Release();
            (await opening).Should().BeNull();

            (isMessage ? errors : asked).Should().ContainSingle();
            (await closing!).Should().BeTrue();
            page.Editor.HasFocus.Should().BeTrue();
            await FinishSaves(window);
            window.AutoSaver.SavesTried.Should().Be(0);
            File.ReadAllText(mine).Should().Be("on disk\n");
        }, settings);
    }

    // Nothing gives the focus back then but Windows, once the dialog is deleted, after the opening has ended.
    [Fact]
    public Task AFileNoLongerWantedLeavesTheDocumentTheUserIsInUnsaved() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        return WithWindow(async (window, workspace) => {
            var mine = WriteFile("mine.txt", "on disk\n");
            await OpenAtOnce(window, mine);
            var page = window.Page;
            page.Editor.WriteText("changed ");
            var isWanted = true;
            var opening = window.Documents.OpenAsync(workspace, WriteFile("slow.txt", "slow\n"), () => isWanted);
            await WaitForDialog(window);
            // Going on at once, after the window's own, before the event loop deletes the dialog.
            TaskCompletionSource closed = new();
            window.Documents.Openings.DialogClosed += (_, _) => closed.SetResult();

            isWanted = false;
            workspace.Release();
            (await opening).Should().BeNull();
            await closed.Task;

            page.Editor.HasFocus.Should().BeTrue();
            await FinishSaves(window);
            window.AutoSaver.SavesTried.Should().Be(0);
            File.ReadAllText(mine).Should().Be("on disk\n");
        }, settings);
    }

    // The user went to the explorer just as the dialog came: what leaving the document asked for runs once it's shown.
    [Fact]
    public Task ADocumentLeftJustBeforeTheDialogIsSavedAfterIt() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        return WithWindow(async (window, workspace) => {
            var mine = WriteFile("mine.txt", "on disk\n");
            await OpenAtOnce(window, mine);
            window.Page.Editor.WriteText("changed ");
            window.Splitter.ShowPane();
            var opening = window.Documents.OpenAsync(workspace, WriteFile("slow.txt", "slow\n"), () => {
                // Asked just before the dialog is made, in the same turn.
                window.Explorer.Tree.SetFocus();
                return true;
            });
            var dialog = await WaitForDialog(window);
            await FinishSaves(window);
            window.AutoSaver.SavesTried.Should().Be(0);

            ButtonClicker.Click(dialog, dialog.CancelButton);
            await opening;
            window.Explorer.Tree.HasFocus.Should().BeTrue();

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
            await OpenAtOnce(window, mine);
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

        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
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

    // As the .editorconfig files are read, as the file is compared with what the document knows, and as it's written.
    [Theory]
    [InlineData(".editorconfig")]
    [InlineData("dump.sql")]
    [InlineData(null)]
    public Task WhenTheMemoryRunsOutAsAFileIsSavedItsSaid(string? failingRead) => WithWindow(async (window, workspace) => {
        workspace.Release();
        var path = WriteFile("dump.sql", "text");
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.Editor.WriteText("more ");
        (workspace.FailingFile, workspace.ReadFailure) = (failingRead, failingRead is null ? null : new OutOfMemoryException());
        workspace.WriteFailure = new OutOfMemoryException();

        (await window.Documents.SaveAsync(page)).Should().BeFalse();

        errors.Should().Equal("Stilion couldn't save dump.sql: there isn't enough memory free.");
        page.Document.IsModified.Should().BeTrue();
        page.Document.WritingContent.Should().BeNull();
        page.Text.Should().Be("more text");
        File.ReadAllText(path).Should().Be("text");

        (workspace.ReadFailure, workspace.WriteFailure) = (null, null);
        (await window.Documents.SaveAsync(page)).Should().BeTrue("nothing of the save before is in the way");
        File.ReadAllText(path).Should().Be("more text");
    });

    // The file has what was written, so nothing says it wasn't saved.
    [Fact]
    public Task WhenTheMemoryRunsOutOnceTheFileIsWrittenItsSaved() => WithWindow(async (window, workspace) => {
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n[*]\ninsert_final_newline = true\n");
        workspace.Release();
        var path = WriteFile("dump.sql", "text");
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.Editor.WriteText("more ");
        page.BeforePiece = static () => throw new OutOfMemoryException();

        (await window.Documents.SaveAsync(page)).Should().BeTrue();

        File.ReadAllText(path).Should().Be("more text\n");
        page.Document.IsModified.Should().BeTrue("the editor doesn't show the line break added");
        page.BeforePiece = null;
        // It knows what the file holds: neither the save nor the check on disk asks.
        await window.DiskWatcher.CheckFilesAsync([page]);
        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        page.Text.Should().Be("more text\n");
        page.Document.IsModified.Should().BeFalse();
        errors.Should().BeEmpty();
    });

    /// <summary>The one notification <paramref name="window"/> lists.</summary>
    private static Notification NotificationOf(MainWindow window) =>
        window.Notifications.For(window).Should().ContainSingle().Which;

    private const string TooLarge = "small.log changed on disk, but it's too large to load again by itself, so its tab isn't up to date.";

    // The tab would show an older text with nothing to say so.
    [Fact]
    public Task AFileGrownTooLargeToLoadByItselfIsToldOnceAndReloadLoadsIt() => WithWindow(async (window, _) => {
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        window.Documents.UnaskedFileBytes = 100;
        window.Documents.MaximumFileBytes = 1000;
        window.Documents.ReadFreeMemory = static () => Int64.MaxValue;
        var page = (await window.OpenAsync(WriteFile("small.log", "one\ntwo\n")))!;
        page.GoToPosition(5);
        var other = window.Tabs.AddUntitled();
        var grown = "one\ntwo\n" + new string('b', 150);
        WriteFile("small.log", grown);

        await window.DiskWatcher.CheckFilesAsync([page]);

        var notification = NotificationOf(window);
        notification.Message.Should().Be(TooLarge);
        notification.Window.Should().BeSameAs(window);
        announcer.Messages.Should().Equal(TooLarge);
        page.Text.Should().Be("one\ntwo\n");
        window.Tabs.Current.Should().BeSameAs(other, "nothing moves");
        other.Editor.HasFocus.Should().BeTrue();

        grown += "more\n";
        WriteFile("small.log", grown);
        await window.DiskWatcher.CheckFilesAsync([page]);
        announcer.Messages.Should().ContainSingle("a log that goes on growing is told of once");

        // Its size is asked about, as when it opens.
        Answer(window, false);
        var action = notification.Actions.Should().ContainSingle().Which;
        action.Label.Should().Be("&Reload");
        action.Run();
        await Gui.WaitUntil(() => asked.Count == 1 && !window.Documents.IsSaving(page));
        asked.Should().ContainSingle().Which.Should().StartWith("small.log is 1 MB. Opening it takes about");
        window.Notifications.Contains(notification).Should().BeTrue("the user may change their mind");
        page.Text.Should().Be("one\ntwo\n");
        window.Tabs.Current.Should().BeSameAs(other);

        Answer(window, true);
        action.Run();
        await Gui.WaitUntil(() => page.Text == grown && !window.Documents.IsSaving(page));
        page.Document.IsModified.Should().BeFalse();
        window.Tabs.Current.Should().BeSameAs(page);
        page.Editor.HasFocus.Should().BeTrue();
        page.Editor.SelectionStart.Should().Be(5, "the caret stays where it was");
        window.Notifications.For(window).Should().BeEmpty();

        // The user agreed to its size: it's loaded by itself from now on.
        grown += "and more\n";
        WriteFile("small.log", grown);
        await window.DiskWatcher.CheckFilesAsync([page]);
        page.Text.Should().Be(grown);
        errors.Should().BeEmpty();
        announcer.Messages.Should().ContainSingle();
    });

    [Theory]
    [InlineData("shrinks")]
    [InlineData("is back as it was")]
    [InlineData("is deleted")]
    [InlineData("is saved over")]
    [InlineData("is closed")]
    public Task WhatWasToldOfAFileGrownTooLargeGoesOnceItIsntSo(string how) => WithWindow(async (window, _) => {
        window.Documents.UnaskedFileBytes = 100;
        window.DiskWatcher.CanTellNow = static () => true;
        var path = WriteFile("small.log", "small\n");
        var page = (await window.OpenAsync(path))!;
        WriteFile("small.log", new string('b', 150));
        await window.DiskWatcher.CheckFilesAsync([page]);
        NotificationOf(window).Message.Should().Be(TooLarge);

        switch (how) {
            case "shrinks":
                WriteFile("small.log", "smaller\n");
                await window.DiskWatcher.CheckFilesAsync([page]);
                page.Text.Should().Be("smaller\n");
                break;
            case "is back as it was":
                WriteFile("small.log", "small\n");
                await window.DiskWatcher.CheckFilesAsync([page]);
                break;
            case "is deleted":
                File.Delete(path);
                await window.DiskWatcher.CheckFilesAsync([page]);
                page.Document.IsDeletedFromDisk.Should().BeTrue();
                break;
            case "is saved over":
                page.Editor.WriteText("my ");
                Answer(window, true);
                (await window.Documents.SaveAsync(page)).Should().BeTrue();
                asked.Should().ContainSingle();
                break;
            default:
                (await window.Tabs.CloseAsync(page)).Should().BeTrue();
                break;
        }

        window.Notifications.For(window).Should().BeEmpty();
    });

    // Saving has no limit, so what the document knows, or is writing, may be larger than what loads by itself.
    [Fact]
    public Task ASaveOverTheLimitIsNoChangeOnDisk() => WithWindow(async (window, workspace) => {
        window.Documents.UnaskedFileBytes = 100;
        window.Documents.MaximumFileBytes = 200;
        workspace.Release();
        var path = WriteFile("small.log", "small\n");
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        foreach (var length in (int[])[150, 300]) {
            page.Editor.WriteText(new string('a', length));
            // Checked while the file is there and the save hasn't ended.
            workspace.AfterWrite = () => window.DiskWatcher.CheckFilesAsync([page]);
            (await window.Documents.SaveAsync(page)).Should().BeTrue();
            await window.DiskWatcher.CheckFilesAsync([page]);
        }

        window.Notifications.For(window).Should().BeEmpty();
        announcer.Messages.Should().BeEmpty();
        page.Document.IsModified.Should().BeFalse();
    });

    // Whether the memory runs out as the file is read or as its text goes in, the files after it are loaded.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AFileThereIsTooLittleMemoryToLoadAgainIsToldAndTheOthersAreLoaded(bool isAsItIsRead) => WithWindow(async (window, workspace) => {
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        workspace.Release();
        var large = (await window.Documents.OpenAsync(workspace, WriteFile("large.log", "large\n")))!;
        var small = (await window.Documents.OpenAsync(workspace, WriteFile("small.log", "small\n")))!;
        WriteFile("large.log", "large, changed\n");
        WriteFile("small.log", "small, changed\n");
        if (isAsItIsRead) {
            (workspace.FailingFile, workspace.ReadFailure) = ("large.log", new OutOfMemoryException());
        } else {
            large.BeforePiece = static () => throw new OutOfMemoryException();
        }

        await window.DiskWatcher.CheckFilesAsync([large, small]);

        small.Text.Should().Be("small, changed\n");
        large.Text.Should().Be("large\n");
        var message = "large.log changed on disk, but there isn't enough memory to load it again, so its tab isn't up to date.";
        var notification = NotificationOf(window);
        notification.Message.Should().Be(message);
        announcer.Messages.Should().Equal(message);

        // There's too little still.
        notification.Actions[0].Run();
        await Gui.WaitUntil(() => errors.Count == 1 && !window.Documents.IsSaving(large));
        errors.Should().Equal("Stilion couldn't open large.log: there isn't enough memory free.");
        window.Notifications.Contains(notification).Should().BeTrue();

        workspace.ReadFailure = null;
        large.BeforePiece = null;
        notification.Actions[0].Run();
        await Gui.WaitUntil(() => large.Text == "large, changed\n");
        window.Notifications.For(window).Should().BeEmpty();
        large.Document.IsModified.Should().BeFalse();
    });

    // The editor has the file's new text by then, and the page couldn't read it back.
    [Fact]
    public Task AFileLoadedAgainThatThePageCantReadIsToldAndStaysModified() => WithWindow(async (window, _) => {
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        var page = (await window.OpenAsync(WriteFile("large.log", "one\ntwo\n")))!;
        var known = page.Document.DiskContent;
        WriteFile("large.log", "one\nmore\ntwo\n");
        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();

        await window.DiskWatcher.CheckFilesAsync([page]);

        var notification = NotificationOf(window);
        notification.Message.Should().StartWith("large.log changed on disk, but there isn't enough memory to load it again");
        page.Document.DiskContent.Should().Be(known, "a save asks first");
        page.Document.IsModified.Should().BeTrue();

        page.BeforeReadingWhole = null;
        Answer(window, true);
        (await window.Documents.ReloadAsync(page)).Should().BeTrue();
        page.Text.Should().Be("one\nmore\ntwo\n");
        page.Lines.LineCount.Should().Be(4);
        page.Document.IsModified.Should().BeFalse();
        page.Document.DiskContent.Should().NotBe(known);
        window.Notifications.For(window).Should().BeEmpty();
    });

    // The question is gone by then: nothing else would say that Reload did nothing.
    [Fact]
    public Task WhenTheMemoryRunsOutAfterTheUserChoseReloadItsToldAndReloadAsksAgain() => WithWindow(async (window, _) => {
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
        window.DiskWatcher.CanTellNow = static () => true;
        var page = (await window.OpenAsync(WriteFile("large.log", "large\n")))!;
        page.Editor.WriteText("my ");
        WriteFile("large.log", "large, changed\n");
        page.BeforePiece = static () => throw new OutOfMemoryException();
        Answer(window, true);

        await window.DiskWatcher.CheckFilesAsync([page]);

        var question = "large.log changed on disk. Reload it and lose your changes?";
        asked.Should().Equal(question);
        page.Text.Should().Be("my large\n");
        page.Document.IsModified.Should().BeTrue();
        var notification = NotificationOf(window);

        page.BeforePiece = null;
        Answer(window, false);
        (await window.Documents.ReloadAsync(page)).Should().BeFalse();
        page.Text.Should().Be("my large\n");
        window.Notifications.Contains(notification).Should().BeTrue();

        Answer(window, true);
        (await window.Documents.ReloadAsync(page)).Should().BeTrue();
        asked.Should().Equal(question, question, question);
        page.Text.Should().Be("large, changed\n");
        page.Document.IsModified.Should().BeFalse();
        window.Notifications.For(window).Should().BeEmpty();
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

        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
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
        window.Documents.Openings.Delay = Timeout.InfiniteTimeSpan;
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
