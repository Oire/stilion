using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Documents;

/// <summary>
/// Opening and saving files through the main window: byte for byte in every format, what the
/// decoder found said or asked about, large files, the largest file that opens, Save As after
/// access denied, encodings and line endings chosen by hand, Save All and its chord.
/// </summary>
public sealed class DocumentServiceTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>A megabyte, in bytes.</summary>
    private const int Megabyte = 1024 * 1024;

    /// <summary>A Russian sentence, long enough for its encoding to be guessed from its bytes.</summary>
    private const string Russian = "Съешь же ещё этих мягких французских булок, да выпей чаю.\n"
        + "В чащах юга жил бы цитрус? Да, но фальшивый экземпляр!\n";

    /// <summary>A folder of this test class's own, for files to open and save.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "DocumentServiceTests",
        Guid.NewGuid().ToString("N")
    );

    public DocumentServiceTests() {
        Directory.CreateDirectory(folder);
        // The search for .editorconfig files stops here, rather than finding the repository's.
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n");
    }

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>
    /// Shows a main window at a fixed size, announcing into <paramref name="announcer"/>, whose
    /// questions, file dialogs and error messages fail the test unless the test answers them (an
    /// error message with what was logged with it), runs <paramref name="body"/>, and destroys the
    /// window.
    /// </summary>
    private static Task WithWindow(
        Func<MainWindow, Task> body,
        CapturingAnnouncer? announcer = null,
        SettingsService? settings = null
    ) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build(announcer, settings: settings);
        try {
            window.Size = window.FromDip(WindowSize);
            var (logger, logged) = CollectingSink.CreateLogger();
            window.Documents.Logger = logger;
            window.Documents.Ask = question => throw new InvalidOperationException($"Asked: {question.Text}");
            window.Documents.ChooseSavePath =
                (_, name) => throw new InvalidOperationException($"Asked where to save {name}.");
            window.Documents.ChooseEncoding =
                (title, _, _) => throw new InvalidOperationException($"Asked: {title}");
            window.ShowError = message => throw new InvalidOperationException(
                $"Told: {message} Logged: {logged.Events.LastOrDefault(e => e.Exception is not null)?.Exception}"
            );
            MainWindowBuilder.ShowInBackground(window);
            await body(window);
        } finally {
            if (!window.IsDisposed) {
                window.Destroy();
            }
        }
    });

    /// <summary>Writes <paramref name="bytes"/> to <paramref name="name"/> in the test's folder; returns its path.</summary>
    private string WriteFile(string name, byte[] bytes) {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Records each question asked, answering <paramref name="answer"/>.</summary>
    private static List<string> AnswerQuestions(MainWindow window, bool answer) {
        List<string> asked = [];
        window.Documents.Ask = question => {
            asked.Add(question.Text);
            return answer;
        };
        return asked;
    }

    /// <summary>Records each error message shown.</summary>
    private static List<string> CollectErrors(MainWindow window) {
        List<string> errors = [];
        window.ShowError = errors.Add;
        return errors;
    }

    /// <summary>Answers the encoding dialog with the code page <paramref name="codePage"/>, recording each title asked with.</summary>
    private static List<string> ChooseEncoding(MainWindow window, int codePage, bool hasByteOrderMark = false) {
        List<string> titles = [];
        window.Documents.ChooseEncoding = (title, withByteOrderMarks, current) => {
            titles.Add(title);
            return EncodingDialog.ChoicesFor(withByteOrderMarks)
                .First(choice => choice.CodePage == codePage && choice.HasByteOrderMark == hasByteOrderMark);
        };
        return titles;
    }

    /// <summary>The bytes of <paramref name="text"/> in a legacy code page.</summary>
    private static byte[] Legacy(string text, int codePage) =>
        CodePagesEncodingProvider.Instance.GetEncoding(codePage)!.GetBytes(text);

    public static TheoryData<string, byte[]> Formats() => new() {
        { "UTF-8, LF", "first\nsecond\n"u8.ToArray() },
        { "UTF-8 with BOM, CRLF", [0xEF, 0xBB, 0xBF, .. "first\r\nвторая\r\n"u8] },
        { "UTF-8, CR", "first\rsecond\r"u8.ToArray() },
        { "UTF-16 LE, CRLF", [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("first\r\nвторая\r\n")] },
        {
            "UTF-16 BE, LF",
            [.. Encoding.BigEndianUnicode.Preamble, .. Encoding.BigEndianUnicode.GetBytes("first\nвторая\n")]
        },
        { "no final line break", "first\r\nsecond"u8.ToArray() },
        { "empty", [] },
        // Neither is a line break of the file's: each stays a character, as VT does.
        { "form feed and NEL", Encoding.UTF8.GetBytes(FormFeedAndNextLine) },
    };

    /// <summary>A source with a form feed as a page break and NEL, its lines ending in CRLF.</summary>
    private const string FormFeedAndNextLine = "int a;\r\n\f\r\nvar b = \"x\u0085y\";\r\nend\r\n";

    [Theory]
    [MemberData(nameof(Formats))]
    public Task AFileOpenedAndSavedUnchangedIsTheSameByteForByte(string format, byte[] bytes) =>
        WithWindow(async window => {
            var path = WriteFile("file.txt", bytes);
            await window.OpenAsync(path);

            (await window.Documents.SaveAsync(window.Page)).Should().BeTrue(format);

            File.ReadAllBytes(path).Should().Equal(bytes, format);
            window.Page.Document.IsModified.Should().BeFalse();
        });

    [Fact]
    public Task FormFeedsAndNextLinesStayCharactersThroughAnEditAndASave() => WithWindow(async window => {
        var path = WriteFile("page.c", Encoding.UTF8.GetBytes(FormFeedAndNextLine));
        await window.OpenAsync(path);

        window.Page.Text.Should().Be("int a;\n\f\nvar b = \"x\u0085y\";\nend\n");
        window.Page.Document.IsModified.Should().BeFalse();
        window.Page.Document.IsLossy.Should().BeFalse();
        window.Editor.Select(0..0);
        window.Editor.WriteText("// top\n");

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal(Encoding.UTF8.GetBytes("// top\r\n" + FormFeedAndNextLine));
    });

    // RichEdit turns LINE SEPARATOR into VT and PARAGRAPH SEPARATOR into a line break as it takes
    // them: opening says so, and Save asks before writing what it shows.
    [Fact]
    public Task LineAndParagraphSeparatorsAreSaidAndSaveAsksBeforeChangingThem() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            byte[] bytes = Encoding.UTF8.GetBytes("var b = \"x\u2028y\";\u2029end\n");
            var path = WriteFile("separators.js", bytes);
            var asked = AnswerQuestions(window, answer: false);

            await window.OpenAsync(path);

            window.Page.Document.IsModified.Should().BeFalse();
            window.Page.Document.IsLossy.Should().BeTrue();
            announcer.Messages.Should().Contain(
                "separators.js has characters the editor can't keep as they are, such as line separators. Saving will change them."
            );

            (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();
            asked.Should().ContainSingle().Which.Should().StartWith("Saving separators.js as ");
            File.ReadAllBytes(path).Should().Equal(bytes);
        }, announcer);
    }

    [Fact]
    public Task SavesAnEditInTheFilesEncodingAndLineEndings() => WithWindow(async window => {
        var path = WriteFile(
            "file.txt",
            [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("first\r\nsecond\r\n")]
        );
        await window.OpenAsync(path);
        window.Editor.Select(0..0);
        window.Editor.WriteText("new\n");
        window.Page.Document.IsModified.Should().BeTrue();

        window.Commands.Run(CommandId.Save).Should().BeTrue();
        await Gui.WaitUntil(() => !window.Page.Document.IsModified);

        File.ReadAllBytes(path).Should().Equal(
            [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("new\r\nfirst\r\nsecond\r\n")]
        );
        window.Title.Should().Be($"file.txt - {App.Name}");
    });

    [Fact]
    public Task AsksBeforeOpeningABinaryFileAndNoLeavesItClosed() => WithWindow(async window => {
        var asked = AnswerQuestions(window, false);
        var untitled = window.Page;

        await window.OpenAsync(WriteFile("image.bin", [0x47, 0x49, 0x46, 0x00, 0x01, 0x00, 0x0A]));

        asked.Should().Equal("image.bin looks like a binary file. Open it anyway?");
        window.Tabs.Pages.Should().Equal(untitled);
        window.Page.Document.IsUntitled.Should().BeTrue();
    });

    [Fact]
    public Task OpensABinaryFileReadOnlyWithItsNulsShownAndNeverSavesIt() => WithWindow(async window => {
        AnswerQuestions(window, true);
        byte[] bytes = [0x47, 0x49, 0x46, 0x00, 0x01, 0x00, 0x0A];
        var path = WriteFile("image.cs", bytes);

        await window.OpenAsync(path);

        window.Editor.Value.Should().Be("GIF\u2400\u0001\u2400\n");
        window.Page.Document.IsBinary.Should().BeTrue();
        window.Page.Document.IsReadOnly.Should().BeTrue();
        window.Editor.IsEditable.Should().BeFalse();
        window.Page.IsColored.Should().BeFalse("a binary file isn't colored, whatever its extension");
        window.GetStatusText(StatusBarField.Language).Should().Be("Plain Text");
        window.Commands.Find(CommandId.Save)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.SaveAs)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.SaveWithEncoding)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.LineEndingCrLf)!.CanRun.Should().BeFalse();
        (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();
        File.ReadAllBytes(path).Should().Equal(bytes);
    });

    [Fact]
    public Task OpensAFileOverTheLargeFileLimitWithoutColoring() {
        SettingsService settings = new(TestFolders.ForRun());
        settings.Current.Editor.LargeFileLimitMegabytes = 1;
        return WithWindow(async window => {
            StringBuilder text = new();
            while (text.Length <= Megabyte) {
                text.Append("int x = 1; // a comment\n");
            }

            var path = WriteFile("large.cs", Encoding.UTF8.GetBytes(text.ToString()));
            await window.OpenAsync(path);

            window.Page.Document.IsLargeFile.Should().BeTrue();
            window.Page.IsColored.Should().BeFalse();
            window.Page.HasGrammar.Should().BeFalse();
            window.GetStatusText(StatusBarField.Language).Should().Be("Plain Text, large file");
            window.Editor.LastPosition.Should().Be(text.Length);

            // Saved under another name, it stays uncolored.
            var copy = Path.Combine(folder, "copy.cs");
            window.ChooseSavePath = (_, _) => copy;
            (await window.Documents.SaveAsAsync(window.Page)).Should().BeTrue();
            window.Page.IsColored.Should().BeFalse();
            window.GetStatusText(StatusBarField.Language).Should().Be("Plain Text, large file");
        }, settings: settings);
    }

    [Fact]
    public Task OpensAFileUnderTheLargeFileLimitColored() => WithWindow(async window => {
        await window.OpenAsync(WriteFile("small.cs", "int x = 1;\n"u8.ToArray()));

        window.Page.Document.IsLargeFile.Should().BeFalse();
        window.Page.IsColored.Should().BeTrue();
        window.GetStatusText(StatusBarField.Language).Should().Be("C#");
    });

    [Fact]
    public Task SaysWhyAFileOverTheLargestSizeDoesNotOpen() => WithWindow(async window => {
        var errors = CollectErrors(window);
        window.Documents.MaximumFileBytes = Megabyte;
        var path = WriteFile("huge.log", new byte[Megabyte + 1]);
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();

        (await window.Documents.OpenAsync(workspace, path)).Should().BeNull();

        errors.Should().Equal("huge.log is 2 MB. Stilion opens files up to 1 MB.");
        workspace.ReadCount.Should().Be(0, "the size is checked before the file is read");
        window.Tabs.Count.Should().Be(1);
        window.Page.Document.IsUntitled.Should().BeTrue();
    });

    [Fact]
    public Task OpensAFileOfTheLargestSize() => WithWindow(async window => {
        window.Documents.MaximumFileBytes = 16;

        (await window.Documents.OpenAsync(new LocalWorkspace(folder), WriteFile("edge.txt", "0123456789abcdef"u8.ToArray())))
            .Should().NotBeNull();
    });

    [Fact]
    public Task SaysOnceThatAFileIsNotUtf8() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            var bytes = Legacy(Russian, 1251);
            var guessed = FormatNames.OfEncoding(TextFileDecoder.Decode(bytes).Format);

            await window.OpenAsync(WriteFile("russian.txt", bytes));

            var message = $"russian.txt isn't UTF-8, so Stilion opened it as {guessed}. "
                + "To choose another encoding, use Reopen with Encoding on the File menu.";
            announcer.Messages.Should().Equal(message);
            window.GetStatusText(StatusBarField.Message).Should().Be(message);
            window.GetStatusText(StatusBarField.Encoding).Should().Be(guessed);
            window.Page.Document.IsModified.Should().BeFalse();
        }, announcer);
    }

    [Fact]
    public Task SaysOnceThatLineEndingsWereMixedAndSavesThemAsLf() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            var path = WriteFile("mixed.txt", "a\r\nb\nc\rd"u8.ToArray());

            await window.OpenAsync(path);

            announcer.Messages.Should().Equal("mixed.txt had mixed line endings. They're all LF now.");
            window.GetStatusText(StatusBarField.LineEnding).Should().Be("LF");
            window.Editor.Value.Should().Be("a\nb\nc\nd");
            (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
            File.ReadAllBytes(path).Should().Equal("a\nb\nc\nd"u8.ToArray());
        }, announcer);
    }

    [Fact]
    public Task SaysNothingOfAFileWithNothingWrong() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            await window.OpenAsync(WriteFile("plain.txt", "plain\n"u8.ToArray()));

            announcer.Messages.Should().BeEmpty();
            window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
        }, announcer);
    }

    // The user went on to something else before the file was read.
    [Fact]
    public Task SaysNothingOfAFileNoLongerWanted() {
        CapturingAnnouncer announcer = new();
        // An error would throw.
        return WithWindow(async window => {
            window.Documents.Openings.Delay = TimeSpan.FromMilliseconds(1);
            window.Documents.MaximumFileBytes = 16;
            await using GatedWorkspace workspace = new(folder);
            var asked = 0;
            bool IsWanted() {
                asked++;
                return false;
            }

            var opening = window.Documents.OpenAsync(workspace, WriteFile("slow.txt", "slow\n"u8.ToArray()), IsWanted);
            await Gui.WaitUntil(() => asked == 1);
            workspace.Release();
            (await opening).Should().BeNull();

            asked = 0;
            (await window.Documents.OpenAsync(workspace, WriteFile("huge.txt", new byte[17]), IsWanted)).Should().BeNull();
            asked.Should().BePositive();

            announcer.Messages.Should().BeEmpty();
            window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
            window.Tabs.Count.Should().Be(1);
            window.Page.Document.IsUntitled.Should().BeTrue();
        }, announcer);
    }

    // Reading the .editorconfig files gives nothing then, rather than an end: nobody may touch the tabs after.
    [Fact]
    public Task AFileReadAsTheWindowClosesDoesNotOpen() => WithWindow(async window => {
        var editorConfig = WriteFile(".editorconfig", "root = true\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        workspace.HoldReadsOf(editorConfig);

        var opening = window.Documents.OpenAsync(workspace, WriteFile("late.txt", "late\n"u8.ToArray()), () => {
            window.IsDisposed.Should().BeFalse("only a window that is there can be asked");
            return true;
        });
        await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
        window.Destroy();

        (await opening).Should().BeNull();
        window.IsDisposed.Should().BeTrue();
    });

    [Fact]
    public Task SaysAFileAnotherProgramHoldsIsInUse() => WithWindow(async window => {
        var errors = CollectErrors(window);
        var path = WriteFile("held.txt", "on disk\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder) { WriteError = WorkspaceError.InUse };
        workspace.Release();
        await window.Documents.OpenAsync(workspace, path);
        window.Editor.WriteText("changed ");

        (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();

        errors.Should().Equal("held.txt is open in another program. Close it there and try again.");
        window.Page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task SaysAFileAnotherProgramHoldsAgainstReadingIsInUseWhenItOpens() => WithWindow(async window => {
        var errors = CollectErrors(window);
        var path = WriteFile("locked.txt", "on disk\n"u8.ToArray());

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) {
            await window.OpenAsync(path);
        }

        errors.Should().Equal("locked.txt is open in another program. Close it there and try again.");
        window.Tabs.Current!.Document.IsUntitled.Should().BeTrue();
    });

    [Fact]
    public void SaysEveryFailureInOneSentence() {
        foreach (var error in Enum.GetValues<WorkspaceError>()) {
            DocumentService.SaveFailureMessage("a.txt", error).Should().EndWith(".");
            DocumentService.OpenFailureMessage("a.txt", error).Should().EndWith(".");
        }

        DocumentService.OpenFailureMessage("a.txt", WorkspaceError.InUse)
            .Should().Be("a.txt is open in another program. Close it there and try again.");
    }

    [Fact]
    public Task KeepsTheModifiedFlagAndTheTextWhenAWriteFails() => WithWindow(async window => {
        var errors = CollectErrors(window);
        var path = WriteFile("notes.txt", "on disk\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder) { WriteError = WorkspaceError.Other };
        workspace.Release();
        await window.Documents.OpenAsync(workspace, path);
        window.Editor.WriteText("changed ");

        (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();

        errors.Should().Equal("Stilion couldn't save notes.txt. The log has the details.");
        window.Page.Document.IsModified.Should().BeTrue();
        window.Editor.Value.Should().Be("changed on disk\n");
        window.Title.Should().Be($"*notes.txt - {App.Name}");
        File.ReadAllBytes(path).Should().Equal("on disk\n"u8.ToArray());
    });

    [Fact]
    public Task SavesAFileAnotherProcessHoldsForAMoment() => WithWindow(async window => {
        var path = WriteFile("held.txt", "on disk\n"u8.ToArray());
        await window.OpenAsync(path);
        window.Editor.WriteText("changed ");
        // As a scanner does: reading, sharing all but deleting, so the replace must wait.
        var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        await using System.Threading.Timer letGo = new(
            _ => holder.Dispose(),
            state: null,
            TimeSpan.FromMilliseconds(150),
            Timeout.InfiniteTimeSpan
        );
        try {
            (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
        } finally {
            await holder.DisposeAsync();
        }

        File.ReadAllBytes(path).Should().Equal("changed on disk\n"u8.ToArray());
        window.Page.Document.IsModified.Should().BeFalse();
    });

    /// <summary>What a save by hand asks before writing over <paramref name="name"/>, which it couldn't read.</summary>
    private static string UncheckedQuestion(string name) =>
        $"Stilion couldn't check whether {name} changed on disk. Save over it?";

    // The write would succeed: only the question keeps what is on the disk.
    [Theory]
    [InlineData(WorkspaceError.InUse, false)]
    [InlineData(WorkspaceError.InUse, true)]
    [InlineData(WorkspaceError.Other, false)]
    [InlineData(WorkspaceError.Other, true)]
    public Task ASaveAsksBeforeWritingOverAFileItCannotCheck(WorkspaceError error, bool answer) => WithWindow(async window => {
        List<Question> asked = [];
        window.Documents.Ask = question => {
            asked.Add(question);
            return answer;
        };
        var path = WriteFile("notes.txt", "on disk\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.Editor.WriteText("changed ");
        // Only the test looks at the file.
        window.DiskWatcher.Dispose();
        (workspace.FailingFile, workspace.ReadFailure) = ("notes.txt", new WorkspaceException(error, path, "In this test."));

        (await window.Documents.SaveAsync(page)).Should().Be(answer);

        asked.Should().ContainSingle();
        asked[0].Text.Should().Be(UncheckedQuestion("notes.txt"));
        asked[0].IsNoDefault.Should().BeTrue();
        workspace.FailedReadCount.Should().Be(
            error == WorkspaceError.InUse ? LocalWorkspace.HeldFileRetryDelays.Count + 1 : 1,
            "only a file in use is worth waiting for"
        );
        workspace.WriteCount.Should().Be(answer ? 1 : 0);
        File.ReadAllText(path).Should().Be(answer ? "changed on disk\n" : "on disk\n");
        page.Text.Should().Be("changed on disk\n");
        page.Document.IsModified.Should().Be(!answer);
    });

    [Fact]
    public Task ASaveOfAFileInUseForAMomentAsksNothing() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "on disk\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.Editor.WriteText("changed ");
        window.DiskWatcher.Dispose();
        workspace.FailingFile = "notes.txt";
        workspace.ReadFailure = new WorkspaceException(WorkspaceError.InUse, path, "In this test.");

        var saving = window.Documents.SaveAsync(page);
        await Gui.WaitUntil(() => workspace.FailedReadCount == 2);
        workspace.ReadFailure = null;

        (await saving).Should().BeTrue();
        File.ReadAllText(path).Should().Be("changed on disk\n");
        page.Document.IsModified.Should().BeFalse();
    });

    // Its size says nothing, and it can't be read until the other program is done.
    [Fact]
    public Task ASaveWaitsForAnotherProgramThatWritesTheFileAndAsksAboutWhatItWrote() => WithWindow(async window => {
        var asked = AnswerQuestions(window, false);
        var path = WriteFile("notes.txt", "on disk\n"u8.ToArray());
        var page = (await window.OpenAsync(path))!;
        page.Editor.WriteText("changed ");
        window.DiskWatcher.Dispose();
        var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        try {
            var saving = window.Documents.SaveAsync(page);
            // Off the GUI thread: held up, it would let the save give up first.
            var writing = Task.Run(async () => {
                await Task.Delay(50);
                writer.Write("theirs!\n"u8);
                await writer.DisposeAsync();
            });

            (await saving).Should().BeFalse();
            await writing;
        } finally {
            await writer.DisposeAsync();
        }

        asked.Should().Equal("notes.txt changed on disk since Stilion read it. Save over it?");
        File.ReadAllText(path).Should().Be("theirs!\n");
        page.Document.IsModified.Should().BeTrue();
    });

    // There is no file to write over, so the write's own failure says enough.
    [Fact]
    public Task ASaveWhereAFolderIsNowAsksNothingAboutTheFile() => WithWindow(async window => {
        var asked = AnswerQuestions(window, false);
        var errors = CollectErrors(window);
        var path = WriteFile("notes.txt", "on disk\n"u8.ToArray());
        var page = (await window.OpenAsync(path))!;
        page.Editor.WriteText("changed ");
        window.DiskWatcher.Dispose();
        File.Delete(path);
        Directory.CreateDirectory(path);

        (await window.Documents.SaveAsync(page)).Should().BeFalse();

        asked.Concat(errors).Should().ContainSingle().Which.Should().StartWith("Stilion couldn't save notes.txt");
        page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task LogsTheStepAndTheHResultWhenAFileStaysHeld() => WithWindow(async window => {
        var errors = CollectErrors(window);
        var (logger, logged) = CollectingSink.CreateLogger();
        window.Documents.Logger = logger;
        var path = WriteFile("held.txt", "on disk\n"u8.ToArray());
        await window.OpenAsync(path);
        window.Editor.WriteText("changed ");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();
        }

        errors.Should().Equal("held.txt is open in another program. Close it there and try again.");
        var failure = logged.Events.Should().ContainSingle(e => e.Exception != null).Which.Exception;
        failure.Should().BeOfType<WorkspaceException>().Which.Message.Should().StartWith(
            $"Writing {path}: replacing it with the temporary file failed with HRESULT 0x80070020, tried "
        );
        window.Page.Document.IsModified.Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal("on disk\n"u8.ToArray());
        Directory.GetFiles(folder).Should().BeEquivalentTo(
            [Path.Combine(folder, ".editorconfig"), path],
            "the temporary file is removed"
        );
    });

    [Fact]
    public Task SaveAsOverAFileOpenInAnotherTabClosesThatTabWhenItHasNoChanges() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            var taken = WriteFile("taken.txt", "taken\n"u8.ToArray());
            await window.OpenAsync(taken);
            var other = window.Page;
            window.Tabs.AddUntitled();
            var page = window.Page;
            page.Editor.WriteText("mine\n");
            window.ChooseSavePath = (_, _) => taken;
            announcer.Clear();

            (await window.Documents.SaveAsAsync(page)).Should().BeTrue();

            window.Tabs.Pages.Should().Contain(page).And.NotContain(other);
            other.IsDisposed.Should().BeTrue();
            window.Tabs.Find(WorkspaceKind.Local, taken).Should().BeSameAs(page, "one tab holds a file");
            File.ReadAllBytes(taken).Should().Equal("mine\n"u8.ToArray());
            announcer.Messages.Should().Contain("taken.txt is in this tab now. Its other tab was closed.");
        }, announcer);
    }

    [Fact]
    public Task SaveAsOverAFileOpenInAnotherTabWithChangesSavesNothing() => WithWindow(async window => {
        var taken = WriteFile("taken.txt", "taken\n"u8.ToArray());
        await window.OpenAsync(taken);
        var other = window.Page;
        other.Editor.WriteText("theirs ");
        window.Tabs.AddUntitled();
        var page = window.Page;
        page.Editor.WriteText("mine\n");
        window.ChooseSavePath = (_, _) => taken;
        List<string> errors = [];
        window.ShowError = errors.Add;

        (await window.Documents.SaveAsAsync(page)).Should().BeFalse();

        errors.Should().Equal("taken.txt is open in another tab, with unsaved changes. Save or close it first.");
        window.Tabs.Pages.Should().Contain([other, page]);
        File.ReadAllBytes(taken).Should().Equal("taken\n"u8.ToArray());
        page.Document.IsUntitled.Should().BeTrue();
        other.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task OffersSaveAsWhenWritingIsDenied() => WithWindow(async window => {
        var asked = AnswerQuestions(window, true);
        var path = WriteFile("locked.txt", "on disk\n"u8.ToArray());
        await window.OpenAsync(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        window.Editor.WriteText("changed ");
        var elsewhere = Path.Combine(folder, "elsewhere.cs");
        List<(string? Folder, string Name)> chooser = [];
        window.ChooseSavePath = (start, name) => {
            chooser.Add((start, name));
            return elsewhere;
        };

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        asked.Should().Equal("Stilion couldn't save locked.txt: you don't have permission to write there. Save it somewhere else?");
        chooser.Should().Equal((folder, "locked.txt"));
        File.ReadAllBytes(path).Should().Equal("on disk\n"u8.ToArray());
        File.ReadAllBytes(elsewhere).Should().Equal("changed on disk\n"u8.ToArray());
        window.Page.Document.Path.Should().Be(elsewhere);
        window.Page.Document.IsModified.Should().BeFalse();
        window.Page.LanguageName.Should().Be("C#", "the language follows the new file's extension");
        window.Title.Should().Be($"elsewhere.cs - {App.Name}");
    });

    [Fact]
    public Task KeepsTheTextWhenSaveAsIsDeclinedAfterWritingIsDenied() => WithWindow(async window => {
        var asked = AnswerQuestions(window, false);
        var path = WriteFile("locked.txt", "on disk\n"u8.ToArray());
        await window.OpenAsync(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        window.Editor.WriteText("changed ");

        (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();

        asked.Should().ContainSingle();
        window.Page.Document.IsModified.Should().BeTrue();
        window.Page.Document.Path.Should().Be(path);
    });

    [Fact]
    public Task SaveAsStartsInTheFilesFolderAndCancelingKeepsTheDocument() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "notes\n"u8.ToArray());
        await window.OpenAsync(path);
        List<(string? Folder, string Name)> chooser = [];
        window.ChooseSavePath = (start, name) => {
            chooser.Add((start, name));
            return null;
        };

        window.Commands.Run(CommandId.SaveAs).Should().BeTrue();
        await Gui.WaitUntil(() => chooser.Count == 1);

        chooser.Should().Equal((folder, "notes.txt"));
        window.Page.Document.Path.Should().Be(path);
    });

    [Fact]
    public Task AsksBeforeSavingALossyDocumentAndNoLeavesTheFileAsItWas() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            byte[] bytes = [(byte)'o', (byte)'k', 0xFF, 0xFE, 0x81, (byte)'\n'];
            var path = WriteFile("lossy.txt", bytes);
            AnswerQuestions(window, true);
            await window.OpenAsync(path);
            announcer.Clear();
            var titles = ChooseEncoding(window, 65001);

            (await window.Documents.ReopenWithEncodingAsync(window.Page)).Should().BeTrue();

            titles.Should().Equal("Reopen with Encoding");
            window.Page.Document.IsLossy.Should().BeTrue();
            announcer.Messages.Should().Equal("lossy.txt has bytes that aren't valid in UTF-8. Saving will change them.");
            var asked = AnswerQuestions(window, false);

            (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();

            asked.Should().Equal(
                "Saving lossy.txt as UTF-8 will change characters that couldn't be read. Save anyway?"
            );
            File.ReadAllBytes(path).Should().Equal(bytes);
        }, announcer);
    }

    [Fact]
    public Task AsksBeforeSavingCharactersTheEncodingCannotHold() => WithWindow(async window => {
        var path = WriteFile("latin.txt", "x\n"u8.ToArray());
        await window.OpenAsync(path);
        ChooseEncoding(window, 1252);
        (await window.Documents.ReopenWithEncodingAsync(window.Page)).Should().BeTrue();
        window.GetStatusText(StatusBarField.Encoding).Should().Be("Windows-1252");
        window.Editor.Select(0..0);
        window.Editor.WriteText("Ж");
        var asked = AnswerQuestions(window, false);

        (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();

        asked.Should().Equal("latin.txt has characters that Windows-1252 can't store. Saving will change them. Save anyway?");
        File.ReadAllBytes(path).Should().Equal("x\n"u8.ToArray());

        AnswerQuestions(window, true);
        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(Legacy("Жx\n", 1252));
    });

    [Fact]
    public Task ReopensWithTheEncodingChosen() => WithWindow(async window => {
        var bytes = Legacy("Привет, мир!\n", 1251);
        var path = WriteFile("short.txt", bytes);
        AnswerQuestions(window, true);
        await window.OpenAsync(path);
        ChooseEncoding(window, 1251);

        window.Commands.Run(CommandId.ReopenWithEncoding).Should().BeTrue();
        await Gui.WaitUntil(() => window.Editor.Value == "Привет, мир!\n");

        window.GetStatusText(StatusBarField.Encoding).Should().Be("Windows-1251");
        window.Page.Document.IsModified.Should().BeFalse();
        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(bytes);
    });

    [Fact]
    public Task AsksBeforeReopeningAModifiedDocument() => WithWindow(async window => {
        await window.OpenAsync(WriteFile("notes.txt", "notes\n"u8.ToArray()));
        window.Editor.WriteText("changed ");
        ChooseEncoding(window, 1252);
        var asked = AnswerQuestions(window, false);

        (await window.Documents.ReopenWithEncodingAsync(window.Page)).Should().BeFalse();

        asked.Should().Equal("Reopen notes.txt and lose your changes?");
        window.Editor.Value.Should().Be("changed notes\n");
        window.GetStatusText(StatusBarField.Encoding).Should().Be("UTF-8");
    });

    [Fact]
    public Task ReopenCanBeCanceledAndNeedsAFile() => WithWindow(async window => {
        window.Commands.Find(CommandId.ReopenWithEncoding)!.CanRun.Should().BeFalse("an untitled document has no file");
        await window.OpenAsync(WriteFile("notes.txt", "notes\n"u8.ToArray()));
        window.Documents.ChooseEncoding = (_, _, _) => null;

        (await window.Documents.ReopenWithEncodingAsync(window.Page)).Should().BeFalse();

        window.GetStatusText(StatusBarField.Encoding).Should().Be("UTF-8");
    });

    [Fact]
    public Task SavesWithTheEncodingChosen() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "a\r\nb\r\n"u8.ToArray());
        await window.OpenAsync(path);
        List<(bool WithByteOrderMarks, TextFileFormat Current)> asked = [];
        window.Documents.ChooseEncoding = (title, withByteOrderMarks, current) => {
            title.Should().Be("Save with Encoding");
            asked.Add((withByteOrderMarks, current));
            return EncodingDialog.ChoicesFor(withByteOrderMarks).Single(choice => choice.Name == "UTF-16 LE");
        };

        (await window.Documents.SaveWithEncodingAsync(window.Page)).Should().BeTrue();

        asked.Should().Equal((true, new TextFileFormat(65001, false, LineEnding.CrLf)));
        File.ReadAllBytes(path).Should().Equal([.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("a\r\nb\r\n")]);
        window.GetStatusText(StatusBarField.Encoding).Should().Be("UTF-16 LE");
    });

    [Fact]
    public Task SavesAnUntitledDocumentWithTheEncodingChosenWhereTheUserSays() => WithWindow(async window => {
        window.Editor.WriteText("x\n");
        ChooseEncoding(window, 65001, hasByteOrderMark: true);
        var path = Path.Combine(folder, "new.txt");
        window.ChooseSavePath = (start, _) => {
            start.Should().BeNull("an untitled document has no folder");
            return path;
        };

        (await window.Documents.SaveWithEncodingAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal([0xEF, 0xBB, 0xBF, (byte)'x', (byte)'\n']);
        window.GetStatusText(StatusBarField.Encoding).Should().Be("UTF-8 with BOM");
    });

    [Fact]
    public Task ChangesTheLineEndingsFromTheFileMenu() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "a\nb\n"u8.ToArray());
        await window.OpenAsync(path);
        MenuBarOpener.WithMenuOpen(window, 0, _ => {
            ItemOf(window, CommandId.LineEndingLf).IsChecked.Should().BeTrue();
            ItemOf(window, CommandId.LineEndingCrLf).IsChecked.Should().BeFalse();
        });

        window.ProcessCommand((int)CommandId.LineEndingCrLf).Should().BeTrue();

        window.GetStatusText(StatusBarField.LineEnding).Should().Be("CRLF");
        window.Page.Document.IsModified.Should().BeTrue("the file would change");
        window.Title.Should().Be($"*notes.txt - {App.Name}");
        window.Tabs.Book.GetPageText(0).Should().Be("*notes.txt");
        MenuBarOpener.WithMenuOpen(window, 0, _ => {
            ItemOf(window, CommandId.LineEndingCrLf).IsChecked.Should().BeTrue();
            ItemOf(window, CommandId.LineEndingLf).IsChecked.Should().BeFalse();
        });

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal("a\r\nb\r\n"u8.ToArray());

        window.Documents.SetLineEnding(window.Page, LineEnding.CrLf);
        window.Page.Document.IsModified.Should().BeFalse("it has that line ending already");
    });

    [Fact]
    public Task SaveAllSavesEveryModifiedDocument() => WithWindow(async window => {
        var first = WriteFile("first.txt", "first\n"u8.ToArray());
        var second = WriteFile("second.txt", "second\n"u8.ToArray());
        var untouched = WriteFile("untouched.txt", "untouched\n"u8.ToArray());
        await window.OpenAsync(first);
        window.Editor.WriteText("1");
        await window.OpenAsync(untouched);
        await window.OpenAsync(second);
        window.Editor.WriteText("2");
        window.Commands.Run(CommandId.New);
        window.Editor.WriteText("3");
        var created = Path.Combine(folder, "third.txt");
        window.ChooseSavePath = (_, name) => name == "Untitled 1" ? created : null;
        var untouchedTime = File.GetLastWriteTimeUtc(untouched);

        (await window.Documents.SaveAllAsync()).Should().BeTrue();

        File.ReadAllText(first).Should().Be("1first\n");
        File.ReadAllText(second).Should().Be("2second\n");
        File.ReadAllText(created).Should().Be("3");
        File.GetLastWriteTimeUtc(untouched).Should().Be(untouchedTime);
        window.Tabs.Pages.Should().OnlyContain(page => !page.Document.IsModified);
        window.Commands.Find(CommandId.SaveAll)!.CanRun.Should().BeFalse("nothing is left to save");
    });

    [Fact]
    public Task SaveAllRunsFromItsChord() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "notes\n"u8.ToArray());
        await window.OpenAsync(path);
        window.Editor.WriteText("x");

        window.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
        window.GetStatusText(StatusBarField.Message).Should().Be("Ctrl+K was pressed. Waiting for the second key.");
        window.HandleKey((KeyCode)'S', KeyModifiers.None).Should().BeTrue();
        await Gui.WaitUntil(() => !window.Page.Document.IsModified);

        File.ReadAllText(path).Should().Be("xnotes\n");
        window.GetStatusText(StatusBarField.Message).Should().BeEmpty();
    });

    [Fact]
    public Task SaysWhenAChordIsNoCommand() {
        CapturingAnnouncer announcer = new();
        return WithWindow(window => {
            window.HandleKey((KeyCode)'K', KeyModifiers.Control).Should().BeTrue();
            window.HandleKey((KeyCode)'X', KeyModifiers.None).Should().BeTrue();

            announcer.Messages.Should().Equal("Ctrl+K was pressed. Waiting for the second key.", "Ctrl+K X isn't a command.");
            window.GetStatusText(StatusBarField.Message).Should().Be("Ctrl+K X isn't a command.");
            window.Chords.Pending.Should().BeNull();
            return Task.CompletedTask;
        }, announcer);
    }

    [Fact]
    public Task RaisesTheEditorsTextLimitBeforeAnyTextGoesIn() => WithWindow(window => {
        var limit = InteropMethods.SendMessage(window.Editor.NativeHandle, Win32Messages.EmGetLimitText, 0, 0);

        limit.Should().Be(0x7FFFFFFF, "RichEdit holds 32,767 characters unless told otherwise");
        return Task.CompletedTask;
    });

    /// <summary>Writes the test folder's <c>.editorconfig</c>, a root, with <paramref name="sections"/> after its preamble.</summary>
    private void WriteEditorConfig(string sections) =>
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n" + sections);

    [Fact]
    public Task OpensAFileIndentedAsItsEditorConfigSays() => WithWindow(async window => {
        WriteEditorConfig("[*.cs]\nindent_style = tab\ntab_width = 8\n");
        var path = WriteFile("Main.cs", "class A {}\n"u8.ToArray());

        await window.OpenAsync(path);

        window.Page.Indentation.Should().Be(new Engine.EditorConfig.Indentation(IndentStyle.Tab, 8, 8));
        window.Page.Document.EditorConfig.TabWidth.Should().Be(8);
        window.Page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task OpensAFileTheEditorConfigSaysNothingAboutWithFourSpaces() => WithWindow(async window => {
        WriteEditorConfig("[*.cs]\nindent_style = tab\n");

        await window.OpenAsync(WriteFile("notes.txt", "notes\n"u8.ToArray()));

        window.Page.Indentation.Should().Be(Engine.EditorConfig.Indentation.Default);
    });

    [Fact]
    public Task SavingTrimsTrailingWhitespaceAndAddsAFinalLineBreakInOneUndoableEdit() => WithWindow(async window => {
        WriteEditorConfig("[*]\ntrim_trailing_whitespace = true\ninsert_final_newline = true\n");
        var path = WriteFile("notes.txt", "first  \nsecond\t\nlast"u8.ToArray());
        await window.OpenAsync(path);
        window.Editor.Select(6..6);

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal("first\nsecond\nlast\n"u8.ToArray());
        window.Editor.Value.Should().Be("first\nsecond\nlast\n");
        window.Page.Document.IsModified.Should().BeFalse();
        window.Editor.InsertionPoint.Should().Be(5, "the insertion point stays at the end of first");

        window.Commands.Run(CommandId.Undo).Should().BeTrue();
        window.Editor.Value.Should().Be("first  \nsecond\t\nlast", "one undo takes back all of the tidying");
        window.Page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task ATextTidiedThatThePageCantReadStaysModified() => WithWindow(async window => {
        WriteEditorConfig("[*]\ntrim_trailing_whitespace = true\ninsert_final_newline = true\n");
        var path = WriteFile("notes.txt", "first  \nlast"u8.ToArray());
        var page = (await window.OpenAsync(path))!;
        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();

        (await window.Documents.SaveAsync(page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal("first\nlast\n"u8.ToArray());
        page.Editor.Value.Should().Be("first\nlast\n");
        page.Document.IsModified.Should().BeTrue();

        page.BeforeReadingWhole = null;
        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        page.Document.IsModified.Should().BeFalse();
        page.Text.Should().Be("first\nlast\n");
    });

    [Fact]
    public Task ASaveBegunWhileAnotherWritesWaitsForIt() => WithWindow(async window => {
        var path = WriteFile("twice.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        page.Editor.WriteText("a");
        workspace.HoldWrites();
        var first = window.Documents.SaveAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);

        page.Editor.WriteText("b");
        var second = window.Documents.SaveAsync(page);
        // Typed as soon as the second Save began: it takes the text once the first write is done.
        page.Editor.WriteText("c");
        workspace.ReleaseWrites();

        (await first.WaitAsync(Gui.Timeout)).Should().BeTrue();
        (await second.WaitAsync(Gui.Timeout)).Should().BeTrue();
        workspace.WriteCount.Should().Be(2);
        File.ReadAllText(path).Should().Be("first\nabc", "the newer text is written last");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task ClosingATabAsksAgainWhenTypingDuringItsSaveLeftChanges() => WithWindow(async window => {
        var path = WriteFile("close.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        page.Editor.WriteText("a");
        List<string> asked = [];
        var answer = SaveChangesAnswer.Save;
        window.Tabs.AskToSave = name => {
            asked.Add(name);
            return answer;
        };
        workspace.HoldWrites();

        var closing = window.Tabs.CloseAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);
        page.Editor.WriteText("b");
        answer = SaveChangesAnswer.Cancel;
        workspace.ReleaseWrites();

        (await closing.WaitAsync(Gui.Timeout)).Should().BeFalse("b came while the file was written, and Cancel keeps it");
        asked.Should().Equal("close.txt", "close.txt");
        window.Tabs.Pages.Should().Contain(page);
        page.Editor.Value.Should().Be("first\nab");
        page.Document.IsModified.Should().BeTrue();
        File.ReadAllText(path).Should().Be("first\na");
    });

    [Fact]
    public Task ClosingTheWindowAsksAgainWhenTypingDuringSaveAllLeftChanges() => WithWindow(async window => {
        var path = WriteFile("close.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        page.Editor.WriteText("a");
        List<string> asked = [];
        var answer = SaveChangesAnswer.Save;
        window.AskToSaveWindow = names => {
            asked.AddRange(names);
            return answer;
        };
        workspace.HoldWrites();

        var closing = window.ConfirmCloseAsync();
        await Gui.WaitUntil(() => workspace.WriteCount == 1);
        page.Editor.WriteText("b");
        answer = SaveChangesAnswer.Cancel;
        workspace.ReleaseWrites();

        (await closing.WaitAsync(Gui.Timeout)).Should().BeFalse("b came while the file was written, and Cancel keeps it");
        asked.Should().Equal("close.txt", "close.txt");
        window.IsDisposed.Should().BeFalse();
        page.Editor.Value.Should().Be("first\nab");
        page.Document.IsModified.Should().BeTrue();
        File.ReadAllText(path).Should().Be("first\na");
    });

    [Fact]
    public Task ASaveWaitingForASaveAsWritesTheFileSaveAsGaveIt() => WithWindow(async window => {
        var path = WriteFile("first.txt", "first\n"u8.ToArray());
        var elsewhere = Path.Combine(folder, "elsewhere.txt");
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        page.Editor.WriteText("a");
        workspace.HoldWrites();
        var saving = window.Documents.SaveAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);

        window.Documents.ChooseSavePath = (_, _) => elsewhere;
        var savingAs = window.Documents.SaveAsAsync(page);
        await Gui.WaitUntil(() => window.Documents.WritesWaiting == 1);
        page.Editor.WriteText("b");
        // Pressed while Save As waits its turn: it saves where Save As puts the document.
        var savingAgain = window.Documents.SaveAsync(page);
        window.Documents.WritesWaiting.Should().Be(2);
        workspace.ReleaseWrites();

        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        (await savingAs.WaitAsync(Gui.Timeout)).Should().BeTrue();
        (await savingAgain.WaitAsync(Gui.Timeout)).Should().BeTrue();
        page.Document.Path.Should().Be(elsewhere);
        File.ReadAllText(elsewhere).Should().Be("first\nab");
        File.ReadAllText(path).Should().Be("first\na", "the first file isn't the document's any more");
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task ASaveWaitingItsTurnWritesTheLineEndingChosenMeanwhile() => WithWindow(async window => {
        var path = WriteFile("endings.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        page.Editor.WriteText("a");
        workspace.HoldWrites();
        var saving = window.Documents.SaveAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);

        var savingAgain = window.Documents.SaveAsync(page);
        window.Documents.SetLineEnding(page, LineEnding.CrLf);
        workspace.ReleaseWrites();

        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        (await savingAgain.WaitAsync(Gui.Timeout)).Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal("first\r\na"u8.ToArray());
        page.Document.Format.LineEnding.Should().Be(LineEnding.CrLf);
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task ASaveWhoseFileMovesWhileItIsWrittenLeavesTheDocumentModified() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            var path = WriteFile("moving.txt", "first\n"u8.ToArray());
            var moved = Path.Combine(folder, "moved.txt");
            await using GatedWorkspace workspace = new(folder);
            workspace.Release();
            var page = (await window.Documents.OpenAsync(workspace, path))!;
            page.GoToPosition(page.Editor.LastPosition);
            page.Editor.WriteText("a");
            announcer.Clear();
            workspace.HoldWrites();
            var saving = window.Documents.SaveAsync(page);
            await Gui.WaitUntil(() => workspace.WriteCount == 1);

            // As the explorer renaming it would.
            File.Move(path, moved);
            window.Documents.FollowRename(workspace, path, moved);
            workspace.ReleaseWrites();

            (await saving.WaitAsync(Gui.Timeout)).Should().BeFalse();
            page.Document.Path.Should().Be(moved);
            page.Document.IsModified.Should().BeTrue("moved.txt still holds the text from before");
            File.ReadAllText(moved).Should().Be("first\n");
            announcer.Messages.Should().Equal("moving.txt was moved or renamed while it was saved. Save it again.");
        }, announcer);
    }

    [Fact]
    public Task ReopeningAsksAgainWhenTheDocumentIsTypedIntoWhileItsFileIsRead() => WithWindow(async window => {
        var path = WriteFile("reopen.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        ChooseEncoding(window, 65001);
        var asked = AnswerQuestions(window, false);
        workspace.HoldReadsOf(path);

        var reopening = window.Documents.ReopenWithEncodingAsync(page);
        await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
        page.ReplaceRange(0, 0, "mine ");
        workspace.ReleaseReads();

        (await reopening.WaitAsync(Gui.Timeout)).Should().BeFalse("the user said no");
        asked.Should().Equal("Reopen reopen.txt and lose your changes?");
        page.Text.Should().Be("mine first\n");
        page.Document.IsModified.Should().BeTrue();
        page.Editor.CanUndo.Should().BeTrue();
    });

    [Fact]
    public Task ASaveBegunWhileReopeningReadsTheFileWaitsForIt() => WithWindow(async window => {
        var path = WriteFile("reopen.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        ChooseEncoding(window, 65001);
        workspace.HoldReadsOf(path);

        var reopening = window.Documents.ReopenWithEncodingAsync(page);
        await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
        page.ReplaceRange(0, 0, "mine ");
        var saving = window.Documents.SaveAsync(page);
        window.Documents.WritesWaiting.Should().Be(1, "the save waits until the file is read and shown");
        workspace.WriteCount.Should().Be(0);
        var asked = AnswerQuestions(window, false);
        workspace.ReleaseReads();

        (await reopening.WaitAsync(Gui.Timeout)).Should().BeFalse("the user kept the changes");
        asked.Should().Equal("Reopen reopen.txt and lose your changes?");
        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        page.Text.Should().Be("mine first\n");
        page.Document.IsModified.Should().BeFalse();
        File.ReadAllText(path).Should().Be("mine first\n");
    });

    [Fact]
    public Task ReopeningWaitsForASaveWritingTheDocument() => WithWindow(async window => {
        var path = WriteFile("reopen.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.ReplaceRange(0, 0, "mine ");
        workspace.HoldWrites();
        var saving = window.Documents.SaveAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);

        ChooseEncoding(window, 1252);
        var asked = AnswerQuestions(window, true);
        var readsBefore = workspace.ReadCount;
        var reopening = window.Documents.ReopenWithEncodingAsync(page);
        await Gui.WaitUntil(() => window.Documents.WritesWaiting == 1);
        workspace.ReadCount.Should().Be(readsBefore, "the file isn't read before the save ends");
        workspace.ReleaseWrites();

        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        (await reopening.WaitAsync(Gui.Timeout)).Should().BeTrue();
        asked.Should().Equal("Reopen reopen.txt and lose your changes?");
        File.ReadAllText(path).Should().Be("mine first\n");
        page.Text.Should().Be("mine first\n", "the file is read once the save wrote it");
        page.Document.IsModified.Should().BeFalse();
        page.Document.Format.CodePage.Should().Be(1252);
        page.Document.DiskContent.Should().Be(ContentFingerprint.Of(File.ReadAllBytes(path)));
    });

    [Fact]
    public Task SaveWithEncodingKeepsTheEncodingWrittenAndALineEndingChosenWhileItWrites() => WithWindow(async window => {
        var path = WriteFile("encoding.txt", "first\n"u8.ToArray());
        await using GatedWorkspace workspace = new(folder);
        workspace.Release();
        var page = (await window.Documents.OpenAsync(workspace, path))!;
        page.GoToPosition(page.Editor.LastPosition);
        page.Editor.WriteText("a");
        ChooseEncoding(window, 1200, hasByteOrderMark: true);
        workspace.HoldWrites();
        var saving = window.Documents.SaveWithEncodingAsync(page);
        await Gui.WaitUntil(() => workspace.WriteCount == 1);

        window.Documents.SetLineEnding(page, LineEnding.CrLf);
        workspace.ReleaseWrites();

        (await saving.WaitAsync(Gui.Timeout)).Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal([.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("first\na")]);
        page.Document.Format.Should().Be(new TextFileFormat(1200, true, LineEnding.CrLf));
        page.Document.IsModified.Should().BeTrue("the line ending chosen isn't written yet");

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        File.ReadAllBytes(path).Should().Equal(
            [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("first\r\na")],
            "the next save keeps the encoding"
        );
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task ReopeningReadsNothingWhenASaveEndsWhileItsQuestionWaits() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            var path = WriteFile("reopen.txt", "first\n"u8.ToArray());
            await using GatedWorkspace workspace = new(folder);
            workspace.Release();
            var page = (await window.Documents.OpenAsync(workspace, path))!;
            ChooseEncoding(window, 65001);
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
            announcer.Clear();
            workspace.HoldReadsOf(path);

            var reopening = window.Documents.ReopenWithEncodingAsync(page);
            await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
            page.ReplaceRange(0, 0, "mine ");
            workspace.ReleaseReads();

            (await reopening.WaitAsync(Gui.Timeout)).Should().BeFalse();
            asked.Should().Equal("Reopen reopen.txt and lose your changes?");
            announcer.Messages.Should().Equal("reopen.txt changed while it was read, so it wasn't reopened. Try again.");
            page.Text.Should().Be("mine first\n", "what was read is older than the save");
            page.Editor.CanUndo.Should().BeTrue();
        }, announcer);
    }

    [Fact]
    public Task ReopeningReadsNothingWhenTheFileIsRenamedWhileItsQuestionWaits() {
        CapturingAnnouncer announcer = new();
        return WithWindow(async window => {
            var path = WriteFile("reopen.txt", "first\n"u8.ToArray());
            var moved = Path.Combine(folder, "moved.txt");
            await using GatedWorkspace workspace = new(folder);
            workspace.Release();
            var page = (await window.Documents.OpenAsync(workspace, path))!;
            ChooseEncoding(window, 65001);
            window.Documents.Ask = _ => {
                // As the explorer renaming it would.
                File.Move(path, moved);
                window.Documents.FollowRename(workspace, path, moved);
                return true;
            };
            announcer.Clear();
            workspace.HoldReadsOf(path);

            var reopening = window.Documents.ReopenWithEncodingAsync(page);
            await Gui.WaitUntil(() => workspace.HeldReadCount == 1);
            page.ReplaceRange(0, 0, "mine ");
            workspace.ReleaseReads();

            (await reopening.WaitAsync(Gui.Timeout)).Should().BeFalse();
            announcer.Messages.Should().Equal("reopen.txt changed while it was read, so it wasn't reopened. Try again.");
            page.Document.Path.Should().Be(moved);
            page.Text.Should().Be("mine first\n");
            page.Document.IsModified.Should().BeTrue();
        }, announcer);
    }

    [Fact]
    public Task ASaveThatFailsLeavesTheTextUntidied() => WithWindow(async window => {
        WriteEditorConfig("[*]\ntrim_trailing_whitespace = true\ninsert_final_newline = true\n");
        var errors = CollectErrors(window);
        var path = WriteFile("notes.txt", "on disk  "u8.ToArray());
        await using GatedWorkspace workspace = new(folder) { WriteError = WorkspaceError.Other };
        workspace.Release();
        await window.Documents.OpenAsync(workspace, path);

        (await window.Documents.SaveAsync(window.Page)).Should().BeFalse();

        errors.Should().ContainSingle();
        window.Editor.Value.Should().Be("on disk  ");
        window.Editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task SavingLeavesTheTextAloneWhenTheEditorConfigSaysFalse() => WithWindow(async window => {
        WriteEditorConfig("[*]\ntrim_trailing_whitespace = false\ninsert_final_newline = false\n");
        var path = WriteFile("notes.txt", "first  \nlast\n\n"u8.ToArray());
        await window.OpenAsync(path);

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal("first  \nlast\n\n"u8.ToArray());
        window.Editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task AnUntitledDocumentsFirstSaveTakesTheEditorConfigsLineEndingAndCharset() => WithWindow(async window => {
        WriteEditorConfig("[*.txt]\nend_of_line = crlf\ncharset = utf-8-bom\ninsert_final_newline = true\n");
        window.Editor.WriteText("x\ny");
        var path = Path.Combine(folder, "new.txt");
        window.ChooseSavePath = (_, _) => path;

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal([0xEF, 0xBB, 0xBF, .. "x\r\ny\r\n"u8]);
        window.GetStatusText(StatusBarField.Encoding).Should().Be("UTF-8 with BOM");
        window.GetStatusText(StatusBarField.LineEnding).Should().Be("CRLF");
    });

    [Fact]
    public Task AnEmptyFileTakesTheEditorConfigsLineEndingAndCharset() => WithWindow(async window => {
        WriteEditorConfig("[*]\nend_of_line = crlf\ncharset = utf-16le\n");
        var path = WriteFile("empty.txt", []);

        await window.OpenAsync(path);
        window.Editor.WriteText("a\nb");
        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal([.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("a\r\nb")]);
    });

    [Fact]
    public Task AFileWithTextKeepsItsOwnFormatWhateverTheEditorConfigSays() => WithWindow(async window => {
        WriteEditorConfig("[*]\nend_of_line = crlf\ncharset = utf-16le\n");
        var path = WriteFile("old.txt", "a\nb\n"u8.ToArray());

        await window.OpenAsync(path);
        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        File.ReadAllBytes(path).Should().Equal("a\nb\n"u8.ToArray());
    });

    private static MenuItem ItemOf(MainWindow window, CommandId id) => window.MenuBar!.FindItem((int)id)!;

    // A file still being read comes in the place of an empty page, whatever dialog is open for it.
    [Theory]
    [InlineData(nameof(CommandId.SaveAs))]
    [InlineData(nameof(CommandId.SaveWithEncoding))]
    [InlineData(nameof(CommandId.ReopenWithEncoding))]
    public Task APageThatWentWhileItsDialogWasOpenIsLeftAtThat(string command) => WithWindow(async window => {
        var path = WriteFile("notes.txt", "notes\n"u8.ToArray());
        var opened = (await window.OpenAsync(path))!;
        var page = command == nameof(CommandId.ReopenWithEncoding) ? opened : window.Tabs.AddUntitled();
        var tabs = window.Tabs.Count;
        void Replace() => window.Tabs.Replace(page, window.Tabs.CreatePage());
        window.ChooseSavePath = (_, _) => {
            Replace();
            return path;
        };
        window.Documents.ChooseEncoding = (_, withByteOrderMarks, _) => {
            Replace();
            return EncodingDialog.ChoicesFor(withByteOrderMarks)[0];
        };

        var isDone = command switch {
            nameof(CommandId.SaveAs) => await window.Documents.SaveAsAsync(page),
            nameof(CommandId.SaveWithEncoding) => await window.Documents.SaveWithEncodingAsync(page),
            _ => await window.Documents.ReopenWithEncodingAsync(page),
        };

        isDone.Should().BeFalse();
        page.IsDisposed.Should().BeTrue();
        window.Tabs.Count.Should().Be(tabs, "the tab with the file chosen stays too");
        window.Page.Document.IsUntitled.Should().BeTrue();
        File.ReadAllText(path).Should().Be("notes\n");
    });

    /// <summary>
    /// Checks that <paramref name="page"/>'s document isn't saved over its file, <paramref name="path"/>, which holds what the
    /// user hasn't seen: a save asks, and is told no, and an automatic one leaves it.
    /// </summary>
    private static async Task ShouldAskBeforeSaving(MainWindow window, EditorPage page, string path) {
        var held = File.ReadAllBytes(path);
        var asked = AnswerQuestions(window, false);

        (await window.Documents.SaveAsync(page)).Should().BeFalse();
        asked.Should().Equal($"{Path.GetFileName(path)} changed on disk since Stilion read it. Save over it?");
        page.Editor.IsModified = true;
        var checks = window.DiskWatcher.ChecksDone;
        (await window.Documents.SaveAutomaticallyAsync(page, tidies: false)).IsSaved.Should().BeFalse();
        // It has the file checked, which reads it: left to itself, the read may outlive the window.
        await Gui.WaitUntil(() => window.DiskWatcher.ChecksDone > checks);

        File.ReadAllBytes(path).Should().Equal(held);
    }

    /// <summary>
    /// Checks that nothing has the file <paramref name="path"/> open, once another program, such as an antivirus one, that may
    /// look at a new file for a moment is done.
    /// </summary>
    private static Task ShouldBeClosed(string path) => Gui.WaitUntil(
        () => {
            try {
                using FileStream alone = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return true;
            } catch (IOException) {
                return false;
            }
        },
        TimeSpan.FromSeconds(5),
        () => $"{path} is still open."
    );

    // The text on the disk now went in not at all, or in part, as RichEdit might leave it.
    [Theory]
    [InlineData("two\r\n", false, false)]
    [InlineData("two\r\n", true, false)]
    [InlineData("two\r\n", false, true)]
    [InlineData("a\0b", false, false)]
    [InlineData("a\0b", true, false)]
    public Task AReloadThatFailsLeavesTheDocumentAsItWasAndASaveAsks(string onDisk, bool isModified, bool isInPart) =>
        WithWindow(async window => {
            var path = WriteFile("notes.txt", "one\n"u8.ToArray());
            var page = (await window.OpenAsync(path))!;
            if (isModified) {
                page.Editor.WriteText("mine ");
            }

            var document = page.Document;
            var (text, format, known) = (page.Text, document.Format, document.DiskContent);
            // Only the test loads it again.
            window.DiskWatcher.Dispose();
            var bytes = Encoding.UTF8.GetBytes(onDisk);
            File.WriteAllBytes(path, bytes);
            window.Tabs.BeforePiece = () => {
                if (isInPart) {
                    page.ReplaceRange(0, 2, String.Empty);
                }

                throw new OutOfMemoryException();
            };
            void Reload() => window.Documents.Reload(page, TextFileDecoder.Decode(bytes), ContentFingerprint.Of(bytes));

            FluentActions.Invoking(Reload).Should().Throw<OutOfMemoryException>();

            page.Text.Should().Be(isInPart ? "e\n" : text);
            page.Editor.Value.Should().Be(page.Text);
            document.IsModified.Should().Be(isModified || isInPart);
            document.Format.Should().Be(format);
            document.DiskContent.Should().Be(known);
            document.IsBinary.Should().BeFalse();
            await ShouldAskBeforeSaving(window, page, path);
            page.Text.Should().Be(isInPart ? "e\n" : text, "what the user has isn't lost either");

            window.Tabs.BeforePiece = null;
            Reload();
            document.IsModified.Should().BeFalse();
            document.DiskContent.Should().Be(ContentFingerprint.Of(bytes));
            page.Text.Should().Be(onDisk == "a\0b" ? "a\u2400b" : "two\n");
        }, new CapturingAnnouncer());

    // Its tab has the file's name by then, and its text isn't there yet.
    [Theory]
    [InlineData("open", "")]
    [InlineData("restore", "")]
    [InlineData("restore a backup", "")]
    [InlineData("reopen", "one\n")]
    public Task AFileThatFailsToShowBeforeItsTextIsInIsNotSavedOver(string how, string shown) => WithWindow(async window => {
        var path = WriteFile("notes.txt", "one\n"u8.ToArray());
        LocalWorkspace workspace = new(folder);
        if (how == "reopen") {
            await window.OpenAsync(path);
        }

        if (how != "open") {
            window.Tabs.AddUntitled().Editor.WriteText("x");
        }

        ChooseEncoding(window, 1252);
        var isFailing = true;
        void Fail(object? sender, EventArgs e) {
            if (isFailing && window.Tabs.Current?.Document.Path is not null) {
                isFailing = false;
                throw new InvalidOperationException("Fails in this test.");
            }
        }

        // The label of the page current already, or the page becoming current.
        window.Tabs.PagesChanged += Fail;
        window.Tabs.CurrentChanged += Fail;
        TabState tab = new() { Path = path, DiskContent = ContentFingerprint.Of("one\n"u8.ToArray()) };

        Func<Task> showing = how switch {
            "open" => () => window.Documents.OpenAsync(workspace, path),
            "reopen" => () => window.Documents.ReopenWithEncodingAsync(window.Tabs.Find(WorkspaceKind.Local, path)!),
            _ => () => window.Documents.RestoreAsync(null, workspace, tab, how == "restore" ? null : "unsaved"),
        };
        await showing.Should().ThrowAsync<InvalidOperationException>();
        await ShouldBeClosed(path);

        var page = window.Tabs.Find(WorkspaceKind.Local, path)!;
        page.Text.Should().Be(shown);
        await ShouldAskBeforeSaving(window, page, path);
    });
}
