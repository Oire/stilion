using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Notifications;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Documents;

/// <summary>
/// Files that save themselves: after a delay, which each edit starts again, untidied; when the focus
/// leaves the editor, tidied; never when it's off. Untitled, read-only, <c>Lossy</c> documents and
/// text the encoding can't hold are skipped without a question; nothing saves while closing asks,
/// Save As asks, a question about the file changed on disk waits, or an input method composes;
/// typing during the write keeps the document modified; a failure is said once and the text kept.
/// </summary>
/// <remarks>
/// The delay is a <see cref="ManualDelayTimer"/> the test fires, never a clock; the settings are the
/// test's own, under its folder, never the user's.
/// </remarks>
public sealed class AutoSaverTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>The test's own folder: its files, and under <c>settings</c> its settings.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(AutoSaverTests),
        Guid.NewGuid().ToString("N")
    );

    public AutoSaverTests() {
        Directory.CreateDirectory(folder);
        // The search for .editorconfig files stops here, and nothing is tidied unless a test says so.
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n");
    }

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>
    /// Shows a main window at a fixed size in the background, saving files by themselves in
    /// <paramref name="mode"/> on a timer the test fires, whose questions, file dialogs and error
    /// messages fail the test unless the test answers them, runs <paramref name="body"/>, and destroys it.
    /// </summary>
    private Task WithWindow(AutoSaveMode mode, Func<AutoSaverContext, Task> body) => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        var settingsFolder = Path.Combine(folder, "settings");
        SettingsService settings = new(new AppFolders(Path.Combine(settingsFolder, "Roaming"), Path.Combine(settingsFolder, "Local")));
        var window = MainWindowBuilder.Build(announcer, settings: settings);
        try {
            window.Size = window.FromDip(WindowSize);
            window.Documents.Ask = question => throw new InvalidOperationException($"Asked: {question.Text}");
            window.ChooseSavePath = (_, name) => throw new InvalidOperationException($"Asked where to save {name}.");
            window.ShowError = message => throw new InvalidOperationException($"Told: {message}");
            window.Tabs.AskToSave = name => throw new InvalidOperationException($"Asked to save {name}.");
            // A test's window never takes the foreground, so it's never active.
            window.DiskWatcher.CanTellNow = static () => true;
            ManualDelayTimer timer = new();
            window.AutoSaver.Timer = timer;
            var current = settings.Current;
            settings.Update(current with { Files = current.Files with { AutoSave = mode } });
            MainWindowBuilder.ShowInBackground(window);
            await body(new AutoSaverContext(window, timer, announcer));
        } finally {
            window.Destroy();
        }
    });

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> in the test's folder, as UTF-8; returns its path.</summary>
    private string Write(string name, string text) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private void WriteEditorConfig(string sections) =>
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n" + sections);

    /// <summary>Opens <paramref name="path"/> in <paramref name="window"/>, with the caret at the end of its text.</summary>
    private static async Task<EditorPage> OpenAsync(MainWindow window, string path) {
        await window.OpenAsync(path);
        var page = window.Tabs.Current!;
        page.GoToPosition(page.Editor.LastPosition);
        return page;
    }

    /// <summary>Types <paramref name="text"/> at the caret of <paramref name="page"/>.</summary>
    private static void Type(EditorPage page, string text) => page.Editor.WriteText(text);

    /// <summary>Lets every message posted before it run, the focus events' saves among them.</summary>
    private static async Task FlushPosted() {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(() => done.SetResult());
        await done.Task.WaitAsync(Gui.Timeout);
    }

    /// <summary>
    /// What a dialog the test only pretends to show does to <paramref name="page"/>: it takes the focus, which has the document
    /// saved while it's open, and gives it back.
    /// </summary>
    private static void TakeFocusForADialog(AutoSaverContext context, EditorPage page) {
        context.Window.Splitter.ShowPane();
        context.Window.Explorer.Tree.SetFocus();
        // As its own event loop would, with what the lost focus posted.
        context.Saver.SaveOnFocusChangeAsync(page);
        page.Editor.SetFocus();
    }

    /// <summary>Fires the delay, and waits for the saves it began.</summary>
    private static async Task FireAsync(AutoSaverContext context) {
        context.Timer.Fire().Should().BeTrue("an edit started the delay");
        await context.Saver.Saving.WaitAsync(Gui.Timeout);
    }

    /// <summary>Waits until a save begun by the focus leaving an editor is done.</summary>
    private static async Task WaitForSaveAsync(AutoSaverContext context, int triedBefore) {
        await Gui.WaitUntil(() => context.Saver.SavesTried > triedBefore);
        await context.Saver.Saving.WaitAsync(Gui.Timeout);
    }

    [Fact]
    public Task SavesOnceTheDelayPassesAfterTheLastEditAndSaysNothing() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        context.Timer.IsRunning.Should().BeFalse("nothing was edited");

        Type(page, "a");
        context.Timer.IsRunning.Should().BeTrue();
        context.Timer.LastDelay.Should().Be(TimeSpan.FromMilliseconds(FilesSettings.DefaultAutoSaveDelayMilliseconds));
        Type(page, "b");
        context.Timer.Starts.Should().Be(2, "each edit waits the whole delay again");
        File.ReadAllText(path).Should().Be("first\n", "nothing is saved before the delay passes");
        context.Saver.Due.Should().Equal(page);

        await FireAsync(context);

        File.ReadAllText(path).Should().Be("first\nab");
        page.Document.IsModified.Should().BeFalse();
        EditorTabs.LabelOf(page).Should().Be("notes.txt");
        context.Window.Title.Should().Be($"notes.txt - {App.Name}");
        context.Announcer.Messages.Should().BeEmpty("a save that works says nothing");
        context.Message.Should().BeEmpty();
        context.Saver.Due.Should().BeEmpty();
    });

    [Fact]
    public Task ASaveAfterADelayLeavesTheCaretsLineUntidied() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        WriteEditorConfig("[*]\ntrim_trailing_whitespace = true\ninsert_final_newline = true\n");
        var path = Write("notes.txt", "first\nsecond");
        var page = await OpenAsync(context.Window, path);

        Type(page, "  ");
        var caret = page.Editor.InsertionPoint;
        await FireAsync(context);

        File.ReadAllText(path).Should().Be("first\nsecond  ", "neither trimmed nor given a final line break");
        page.Editor.Value.Should().Be("first\nsecond  ");
        page.Editor.InsertionPoint.Should().Be(caret, "the text doesn't change under the caret");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task SavesTidiedWhenTheFocusLeavesTheEditorForAnotherTab() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        WriteEditorConfig("[*]\ntrim_trailing_whitespace = true\ninsert_final_newline = true\n");
        var path = Write("notes.txt", "first\nsecond");
        var page = await OpenAsync(context.Window, path);
        Type(page, "  ");
        context.Timer.IsRunning.Should().BeFalse("an edit alone saves nothing on focus change");
        await FlushPosted();
        File.ReadAllText(path).Should().Be("first\nsecond");

        var tried = context.Saver.SavesTried;
        context.Window.Tabs.AddUntitled();
        await WaitForSaveAsync(context, tried);

        File.ReadAllText(path).Should().Be("first\nsecond\n", "a save on focus change tidies, as Save does");
        page.Editor.Value.Should().Be("first\nsecond\n");
        page.Document.IsModified.Should().BeFalse();
        EditorTabs.LabelOf(page).Should().Be("notes.txt");
        context.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task SavesWhenTheFocusLeavesTheEditorForTheExplorer() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        var path = Write("notes.txt", "first\n");
        (await context.Window.OpenFolderAsync(folder)).Should().BeTrue();
        var page = await OpenAsync(context.Window, path);
        page.Editor.SetFocus();
        Type(page, "more\n");

        var tried = context.Saver.SavesTried;
        context.Window.Explorer.Tree.SetFocus();
        await WaitForSaveAsync(context, tried);

        File.ReadAllText(path).Should().Be("first\nmore\n");
        page.Document.IsModified.Should().BeFalse();
    });

    // As when a dialog closes: what the loss asks for runs once the focus is back.
    [Fact]
    public Task SavesNothingWhenTheFocusIsBackAtOnce() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more\n");
        context.Window.Splitter.ShowPane();

        context.Window.Explorer.Tree.SetFocus();
        page.Editor.SetFocus();
        await FlushPosted();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        context.Saver.SavesTried.Should().Be(0, "the user hasn't left it");
        File.ReadAllText(path).Should().Be("first\n");
    });

    // The save of another tab, slow as on a network, is still being written as the second tab's turn is waited for.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ASaveWaitingItsTurnLeavesADocumentTheUserIsBackIn(bool isBack) =>
        WithWindow(AutoSaveMode.OnFocusChange, async context => {
            WriteEditorConfig("[*]\ntrim_trailing_whitespace = true\n");
            var firstPath = Write("first.txt", "first\n");
            var secondPath = Write("second.txt", "second\n");
            await using GatedWorkspace workspace = new(folder);
            workspace.Release();
            var window = context.Window;
            window.Splitter.ShowPane();
            var first = (await window.Documents.OpenAsync(workspace, firstPath))!;
            Type(first, "a");
            workspace.HoldWrites();
            var second = (await window.Documents.OpenAsync(workspace, secondPath))!;
            await Gui.WaitUntil(() => workspace.WriteCount == 1);
            Type(second, "b  \n");

            window.Explorer.Tree.SetFocus();
            await FlushPosted();
            if (isBack) {
                window.Tabs.Select(second);
            }

            workspace.ReleaseWrites();
            await context.Saver.Saving.WaitAsync(Gui.Timeout);

            File.ReadAllText(firstPath).Should().Be("afirst\n");
            context.Saver.SavesTried.Should().Be(isBack ? 1 : 2);
            File.ReadAllText(secondPath).Should().Be(isBack ? "second\n" : "b\nsecond\n");
            second.Text.Should().Be(isBack ? "b  \nsecond\n" : "b\nsecond\n");
            second.Document.IsModified.Should().Be(isBack);
            if (!isBack) {
                return;
            }

            // Nothing is forgotten: closing the tab asks, and the next time the user leaves it, it's saved.
            List<string> asked = [];
            window.Tabs.AskToSave = name => {
                asked.Add(name);
                return SaveChangesAnswer.Cancel;
            };
            (await window.Tabs.CloseAsync(second)).Should().BeFalse();
            asked.Should().Equal("second.txt");
            context.Saver.SavesTried.Should().Be(1);

            window.Explorer.Tree.SetFocus();
            await WaitForSaveAsync(context, 1);
            File.ReadAllText(secondPath).Should().Be("b\nsecond\n");
            second.Document.IsModified.Should().BeFalse();
        });

    // One dialog may come over another: only once the last is gone is it known whether the user left the document.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task SavesAfterTheDialogsThatCameByThemselvesOnlyWhatTheUserLeft(bool isBack) =>
        WithWindow(AutoSaveMode.OnFocusChange, async context => {
            var path = Write("notes.txt", "first\n");
            var page = await OpenAsync(context.Window, path);
            Type(page, "more\n");
            context.Window.Splitter.ShowPane();

            context.Saver.BeginInterruption();
            context.Window.Explorer.Tree.SetFocus();
            await FlushPosted();
            context.Saver.BeginInterruption();
            context.Saver.EndInterruption();
            await context.Saver.Saving.WaitAsync(Gui.Timeout);
            context.Saver.SavesTried.Should().Be(0);
            if (isBack) {
                page.Editor.SetFocus();
            }

            context.Saver.EndInterruption();
            await FlushPosted();
            await context.Saver.Saving.WaitAsync(Gui.Timeout);

            context.Saver.SavesTried.Should().Be(isBack ? 0 : 1);
            File.ReadAllText(path).Should().Be(isBack ? "first\n" : "first\nmore\n");
        });

    [Fact]
    public Task SavesNothingWhenItsOff() => WithWindow(AutoSaveMode.Off, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);

        Type(page, "more");
        context.Window.Tabs.AddUntitled();
        await FlushPosted();

        context.Timer.IsRunning.Should().BeFalse();
        context.Saver.Due.Should().BeEmpty();
        context.Saver.SavesTried.Should().Be(0);
        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task SavingAfterADelayIgnoresTheFocusLeaving() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");

        context.Window.Tabs.AddUntitled();
        await FlushPosted();

        File.ReadAllText(path).Should().Be("first\n", "only the delay saves");
        page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task TurningItOffForgetsWhatWasDue() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");

        var settings = context.Window.Settings;
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.Off } });

        context.Timer.IsRunning.Should().BeFalse();
        context.Saver.Due.Should().BeEmpty();
        await context.Saver.SaveDueAsync();
        File.ReadAllText(path).Should().Be("first\n");
    });

    [Fact]
    public Task ANewDelayIsWaitedFromNow() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var page = await OpenAsync(context.Window, Write("notes.txt", "first\n"));
        Type(page, "more");

        var settings = context.Window.Settings;
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSaveDelayMilliseconds = 2500 } });

        context.Timer.LastDelay.Should().Be(TimeSpan.FromMilliseconds(2500));
        context.Timer.IsRunning.Should().BeTrue();
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSaveDelayMilliseconds = 5 } });
        context.Timer.LastDelay.Should().Be(
            TimeSpan.FromMilliseconds(FilesSettings.MinimumAutoSaveDelayMilliseconds),
            "a delay shorter than the shortest is taken as the shortest"
        );
    });

    [Fact]
    public Task SkipsAnUntitledDocumentAfterADelay() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var page = context.Page;
        page.Document.IsUntitled.Should().BeTrue();

        Type(page, "unsaved");
        await FireAsync(context);

        page.Document.IsModified.Should().BeTrue("an untitled document is left to hot exit");
        context.Saver.SavesTried.Should().Be(0);
    });

    [Fact]
    public Task SkipsAnUntitledDocumentWhenTheFocusLeaves() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        var page = context.Page;
        Type(page, "unsaved");

        context.Window.Tabs.AddUntitled();
        await FlushPosted();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        page.Document.IsModified.Should().BeTrue();
        context.Saver.SavesTried.Should().Be(0);
    });

    [Fact]
    public Task SkipsAReadOnlyDocument() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        page.Document.IsReadOnly = true;

        await FireAsync(context);

        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue();
        context.Saver.SavesTried.Should().Be(0);
    });

    [Fact]
    public Task SkipsALossyDocumentWithoutAsking() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        page.Document.IsLossy = true;

        context.Window.Splitter.ShowPane();
        context.Window.Explorer.Tree.SetFocus();
        await context.Saver.SaveOnFocusChangeAsync(page);

        File.ReadAllText(path).Should().Be("first\n", "only Save, which asks, saves a lossy document");
        page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task SkipsTextTheEncodingCannotHoldWithoutAsking() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("latin.txt", "x\n");
        var page = await OpenAsync(context.Window, path);
        context.Window.Documents.ChooseEncoding = (_, withByteOrderMarks, _) =>
            EncodingDialog.ChoicesFor(withByteOrderMarks).First(choice => choice.CodePage == 1252);
        (await context.Window.Documents.ReopenWithEncodingAsync(page)).Should().BeTrue();
        page.GoToPosition(0);

        Type(page, "Ж");
        await FireAsync(context);

        File.ReadAllText(path).Should().Be("x\n");
        page.Document.IsModified.Should().BeTrue();
        context.Announcer.Messages.Should().BeEmpty("Save will ask; the save of its own says nothing");
    });

    [Fact]
    public Task SkipsADocumentWhoseFileWasDeleted() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        page.Document.IsDeletedFromDisk = true;

        await FireAsync(context);

        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue();
    });

    // A change the watch hasn't reported yet, or never will, as in a folder it couldn't watch: what
    // the app read isn't what the file holds.
    [Fact]
    public Task NeverWritesOverAFileChangedOnDiskSinceItWasRead() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "mine");
        page.Document.DiskContent = new ContentFingerprint(6, "NOT WHAT THE FILE HOLDS");
        List<string> asked = [];
        context.Window.Documents.Ask = question => {
            asked.Add(question.Text);
            return false;
        };

        await FireAsync(context);

        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue();
        await Gui.WaitUntil(() => asked.Count == 1);
        asked[0].Should().Be("notes.txt changed on disk. Reload it and lose your changes?", "the user is asked, as for any change on disk");

        // Kept: the next save writes the user's text over it.
        Type(page, "!");
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nmine!");
    });

    [Fact]
    public Task NeverWritesAFileGoneFromDiskBack() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "mine");
        File.Delete(path);

        await FireAsync(context);

        File.Exists(path).Should().BeFalse();
        await Gui.WaitUntil(() => page.Document.IsDeletedFromDisk);
        page.Editor.Value.Should().Be("first\nmine");
    });

    [Fact]
    public Task TypingDuringTheWriteKeepsTheDocumentModified() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await context.Window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        Type(page, "a");
        workspace.HoldWrites();

        context.Timer.Fire().Should().BeTrue();
        await Gui.WaitUntil(() => workspace.WriteCount == 1);
        Type(page, "b");
        workspace.ReleaseWrites();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        File.ReadAllText(path).Should().Be("first\na", "the text as it was when the write began");
        page.Document.IsModified.Should().BeTrue("b came while the file was written");
        EditorTabs.LabelOf(page).Should().Be("*notes.txt");
        context.Saver.Due.Should().Equal(page);

        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nab");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task AFailureIsSaidOnceUntilASaveWorksAndTheTextStays() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        await using GatedWorkspace workspace = new(folder) { WriteError = WorkspaceError.InUse };
        workspace.Release();
        var page = (await context.Window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        var failure = "notes.txt is open in another program. Close it there and try again.";

        Type(page, "a");
        await FireAsync(context);

        context.Announcer.Messages.Should().Equal([failure], "the status bar and the notification say it, and it's announced once");
        context.Message.Should().Be(failure);
        var posted = context.Window.Notifications.For(context.Window).Should().ContainSingle().Which;
        posted.Message.Should().Be(failure);
        posted.Severity.Should().Be(NotificationSeverity.Error);
        posted.Window.Should().BeSameAs(context.Window, "the file is open there");
        page.Editor.Value.Should().Be("first\na");
        page.Document.IsModified.Should().BeTrue();
        File.ReadAllText(path).Should().Be("first\n");

        Type(page, "b");
        await FireAsync(context);
        workspace.WriteCount.Should().Be(2, "each delay tries again");
        context.Announcer.Messages.Should().Equal([failure], "the failure is said once");

        workspace.WriteError = null;
        Type(page, "c");
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nabc");
        page.Document.IsModified.Should().BeFalse();
        context.Message.Should().BeEmpty("what the status bar said is no longer so");
        context.Window.Notifications.For(context.Window).Should().BeEmpty("nor is the notification");

        workspace.WriteError = WorkspaceError.AccessDenied;
        Type(page, "d");
        await FireAsync(context);
        context.Announcer.Messages.Should().Equal(
            [failure, "Stilion couldn't save notes.txt: you don't have permission to write there."],
            "a save that worked lets the next failure be said, without asking about Save As"
        );
    });

    // It isn't taken for deleted, so nothing else would tell the user that it isn't saved.
    [Fact]
    public Task AFileThatCantBeLookedAtIsSaidNotToBeSaved() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        Directory.CreateDirectory(Path.Combine(folder, "barred"));
        var path = Write(Path.Combine("barred", "notes.txt"), "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more ");

        using (new DeniedFolder(Path.GetDirectoryName(path)!)) {
            await FireAsync(context);
            Type(page, "and ");
            await FireAsync(context);
        }

        var failure = "Stilion couldn't save notes.txt: you don't have permission to write there.";
        context.Announcer.Messages.Should().Equal(failure);
        context.Window.Notifications.For(context.Window).Should().ContainSingle().Which.Message.Should().Be(failure);
        page.Document.IsDeletedFromDisk.Should().BeFalse();
        page.Text.Should().Be("first\nmore and ");
        File.ReadAllText(path).Should().Be("first\n");

        Type(page, "still ");
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nmore and still ");
        context.Window.Notifications.For(context.Window).Should().BeEmpty();
    });

    // As the .editorconfig files are read, as the file is compared with what the document knows, and as it's written.
    [Theory]
    [InlineData(".editorconfig")]
    [InlineData("notes.txt")]
    [InlineData(null)]
    public Task ASaveOfItsOwnWithTooLittleMemoryIsToldAndTheTextStays(string? failingRead) => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await context.Window.Documents.OpenAsync(workspace, path))!;
        Type(page, "more ");
        (workspace.FailingFile, workspace.ReadFailure) = (failingRead, failingRead is null ? null : new OutOfMemoryException());
        workspace.WriteFailure = new OutOfMemoryException();

        await FireAsync(context);

        var failure = "Stilion couldn't save notes.txt: there isn't enough memory free.";
        context.Announcer.Messages.Should().Equal(failure);
        context.Message.Should().Be(failure);
        context.Window.Notifications.For(context.Window).Should().ContainSingle().Which.Message.Should().Be(failure);
        page.Document.IsModified.Should().BeTrue();
        page.Text.Should().Be("more first\n");
        File.ReadAllText(path).Should().Be("first\n");

        (workspace.ReadFailure, workspace.WriteFailure) = (null, null);
        Type(page, "and ");
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("more and first\n");
        context.Window.Notifications.For(context.Window).Should().BeEmpty();
    });

    // The user chose to lose the text while its file, on a slow folder, was still being written.
    [Fact]
    public Task AFailureOfATabClosedMeanwhileIsntTold() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await context.Window.Documents.OpenAsync(workspace, Write("notes.txt", "first\n")))!;
        Type(page, "more");
        workspace.HoldWrites();
        context.Timer.Fire().Should().BeTrue();
        await Gui.WaitUntil(() => workspace.WriteCount == 1);
        context.Window.Tabs.AskToSave = static _ => SaveChangesAnswer.DontSave;
        (await context.Window.Tabs.CloseAsync(page)).Should().BeTrue();
        context.Announcer.Clear();

        workspace.WriteError = WorkspaceError.InUse;
        workspace.ReleaseWrites();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        context.Announcer.Messages.Should().BeEmpty();
        context.Message.Should().BeEmpty();
        context.Window.Notifications.For(context.Window).Should().BeEmpty();
    });

    // The focus went to another application: the toast says it there, and the page keeps it for later.
    [Fact]
    public Task AFailureAsTheFocusLeavesStilionComesAsAToastAndGoesWithItsTab() => Gui.Run(async () => {
        CapturingAnnouncer announcer = new();
        FakeToastPresenter toasts = new();
        SettingsService settings = new(new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local")));
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        NotificationCenter center = new(toasts) { IsAppActive = static () => false };
        var window = MainWindowBuilder.Build(announcer, settings: settings, notifications: center);
        try {
            MainWindowBuilder.ShowInBackground(window);
            var path = Write("notes.txt", "first\n");
            await using GatedWorkspace workspace = new(folder) { WriteError = WorkspaceError.InUse };
            workspace.Release();
            var page = (await window.Documents.OpenAsync(workspace, path))!;
            Type(page, "more");
            announcer.Clear();

            // A test's window can't lose the focus to another application.
            window.Splitter.ShowPane();
            window.Explorer.Tree.SetFocus();
            await window.AutoSaver.SaveOnFocusChangeAsync(page);

            toasts.Messages.Should().Equal("notes.txt is open in another program. Close it there and try again.");
            announcer.Messages.Should().BeEmpty();
            center.For(window).Should().ContainSingle();

            window.Tabs.AskToSave = static _ => SaveChangesAnswer.DontSave;
            (await window.Tabs.CloseAsync(page)).Should().BeTrue();
            center.For(window).Should().BeEmpty("the file isn't open any more");
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task SavesNothingWhileClosingTheTabAsks() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        context.Window.Tabs.AskToSave = _ => {
            TakeFocusForADialog(context, page);
            return SaveChangesAnswer.DontSave;
        };

        (await context.Window.Tabs.CloseAsync(page)).Should().BeTrue();
        await FlushPosted();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        File.ReadAllText(path).Should().Be("first\n", "Don't Save means the changes go");
        context.Saver.SavesTried.Should().Be(0);
    });

    [Fact]
    public Task SavesNothingWhileClosingTheWindowAsks() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        context.Window.AskToSaveWindow = _ => {
            // As the delay passing while the question is shown would.
            context.Timer.Fire().Should().BeTrue();
            return SaveChangesAnswer.Cancel;
        };

        (await context.Window.ConfirmCloseAsync()).Should().BeFalse();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        File.ReadAllText(path).Should().Be("first\n", "the user hadn't answered yet, and Don't Save would mean it");
        context.Saver.SavesTried.Should().Be(0);
        context.Saver.Due.Should().Equal(page);

        // Kept open: it saves itself after the next delay.
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nmore");
    });

    [Fact]
    public Task SavesNothingWhileSaveAsAsks() => WithWindow(AutoSaveMode.OnFocusChange, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        context.Window.ChooseSavePath = (_, _) => {
            TakeFocusForADialog(context, page);
            return null;
        };

        (await context.Window.Documents.SaveAsAsync(page)).Should().BeFalse();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        File.ReadAllText(path).Should().Be("first\n");
        page.Document.IsModified.Should().BeTrue();
        context.Saver.SavesTried.Should().Be(0);
    });

    [Fact]
    public Task SavesNothingWhileAQuestionAboutTheFileChangedOnDiskWaits() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        // The question waits until the window is active.
        context.Window.DiskWatcher.CanTellNow = static () => false;
        Type(page, "mine");
        File.WriteAllText(path, "theirs\n");
        await Gui.WaitUntil(() => context.Window.DiskWatcher.HasNotice(page));

        await FireAsync(context);

        File.ReadAllText(path).Should().Be("theirs\n", "the user hasn't answered yet");
        context.Saver.Due.Should().Equal(page);
        context.Timer.IsRunning.Should().BeTrue("a save held is tried again after another delay");

        List<string> asked = [];
        context.Window.Documents.Ask = question => {
            asked.Add(question.Text);
            // As the delay passing while the question is shown would.
            context.Saver.SaveDueAsync();
            context.Saver.SaveOnFocusChangeAsync(page);
            return false;
        };
        context.Window.DiskWatcher.CanTellNow = static () => true;
        context.Window.DiskWatcher.ShowNotice();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        asked.Should().Equal("notes.txt changed on disk. Reload it and lose your changes?");
        File.ReadAllText(path).Should().Be("theirs\n");
        context.Saver.SavesTried.Should().Be(0);

        // Kept: the next save writes the user's text over it.
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nmine");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task ASaveWaitingItsTurnChecksTheHoldsAgainWhenItRuns() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var firstPath = Write("first.txt", "first\n");
        var secondPath = Write("second.txt", "second\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var first = (await context.Window.Documents.OpenAsync(workspace, firstPath))!;
        var second = (await context.Window.Documents.OpenAsync(workspace, secondPath))!;
        first.GoToPosition(first.Editor.LastPosition);
        second.GoToPosition(second.Editor.LastPosition);
        Type(first, "a");
        Type(second, "b");
        var isComposing = false;
        context.Saver.IsComposing = page => isComposing && ReferenceEquals(page, second);
        workspace.HoldWrites();

        context.Timer.Fire().Should().BeTrue();
        await Gui.WaitUntil(() => workspace.WriteCount == 1);
        // Held while the save before it is written: as a question about its file would hold it.
        isComposing = true;
        workspace.ReleaseWrites();
        await context.Saver.Saving.WaitAsync(Gui.Timeout);

        File.ReadAllText(firstPath).Should().Be("first\na");
        File.ReadAllText(secondPath).Should().Be("second\n", "it was held by the time its turn came");
        context.Saver.Due.Should().Equal(second);
        context.Timer.IsRunning.Should().BeTrue("tried again after another delay");

        isComposing = false;
        await FireAsync(context);
        File.ReadAllText(secondPath).Should().Be("second\nb");
    });

    [Fact]
    public Task SavesNothingWhileAnInputMethodComposes() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        var isComposing = true;
        context.Saver.IsComposing = _ => isComposing;
        Type(page, "か");

        await FireAsync(context);

        File.ReadAllText(path).Should().Be("first\n");
        context.Timer.IsRunning.Should().BeTrue("tried again after another delay");

        isComposing = false;
        await FireAsync(context);
        File.ReadAllText(path).Should().Be("first\nか");
    });

    [Fact]
    public Task NoInputMethodComposesInATestsEditor() => WithWindow(AutoSaveMode.Off, context => {
        context.Page.IsComposing.Should().BeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public Task SaveWaitsForASaveOfItsOwnToEnd() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await context.Window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        Type(page, "a");
        workspace.HoldWrites();
        context.Timer.Fire().Should().BeTrue();
        await Gui.WaitUntil(() => workspace.WriteCount == 1);

        context.Window.Documents.IsSaving(page).Should().BeTrue();
        var saving = context.Window.Documents.SaveAsync(page);
        await FlushPosted();
        workspace.WriteCount.Should().Be(1, "Save waits for the save of its own");
        workspace.ReleaseWrites();

        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        workspace.WriteCount.Should().Be(2);
        File.ReadAllText(path).Should().Be("first\na");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task OurOwnSaveIsNoChangeOnDisk() => WithWindow(AutoSaveMode.AfterDelay, async context => {
        var path = Write("notes.txt", "first\n");
        var page = await OpenAsync(context.Window, path);
        Type(page, "more");
        var checks = context.Window.DiskWatcher.ChecksDone;

        await FireAsync(context);
        await Gui.WaitUntil(() => context.Window.DiskWatcher.ChecksDone > checks);

        page.Editor.Value.Should().Be("first\nmore");
        page.Document.IsModified.Should().BeFalse();
        context.Window.DiskWatcher.HasNotice(page).Should().BeFalse("the change on disk is the save's own");
    });

    [Fact]
    public Task TheTimerWaitsOnceForTheDelayFromItsLastStart() => Gui.Run(async () => {
        using DelayTimer timer = new();
        var elapsed = 0;
        timer.Elapsed += (_, _) => elapsed++;

        timer.Start(TimeSpan.FromMinutes(1)).Should().BeTrue();
        timer.IsRunning.Should().BeTrue();
        timer.Start(TimeSpan.FromMilliseconds(20)).Should().BeTrue("started again, it waits the new delay from now");
        await Gui.WaitUntil(() => elapsed > 0);
        await FlushPosted();

        elapsed.Should().Be(1);
        timer.IsRunning.Should().BeFalse("it elapses once");
        timer.Start(TimeSpan.FromMinutes(1));
        timer.Stop();
        timer.IsRunning.Should().BeFalse();
    });

    [Fact]
    public Task TheWindowDisposesTheTimer() => Gui.Run(() => {
        var window = MainWindowBuilder.Build();
        ManualDelayTimer timer = new();
        window.AutoSaver.Timer = timer;

        window.Destroy();

        return Gui.WaitUntil(() => timer.IsDisposed);
    });
}
