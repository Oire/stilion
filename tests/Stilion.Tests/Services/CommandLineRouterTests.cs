using System.Diagnostics;
using AwesomeAssertions;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Serilog;
using Serilog.Events;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;
using ExitCode = Oire.Stilion.Utils.Constants.ExitCode;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// The command line in the running copy: folders and files routed among several windows, at their line
/// and column, new files, paths that can't be opened, the order of requests and the restore before
/// them, and a copy started later handing its command line to the first, in this process and from a
/// second one.
/// </summary>
/// <remarks>
/// Every window is shown in the background and none is ever brought forward: the router's
/// <see cref="CommandLineRouter.BringForward"/> only records it here. Every single instance has a name
/// of the test's own, never the app's, so a test never reaches a Stilion the user is running.
/// </remarks>
public sealed class CommandLineRouterTests: IDisposable {
    /// <summary>The size the windows are shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>A wait shorter than <see cref="Gui.Timeout"/>, for what must not happen meanwhile.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    /// <summary>The test's own folder: its files, folders, settings and session.</summary>
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(CommandLineRouterTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly AppFolders folders;
    private readonly ILogger logger;
    private readonly CollectingSink sink;
    private readonly List<MainWindow> windows = [];
    private readonly List<MainWindow> broughtForward = [];
    private readonly List<(MainWindow Window, string Message)> errors = [];
    private readonly Dictionary<MainWindow, CapturingAnnouncer> announcers = [];

    /// <summary>The window the test calls active; none is, really.</summary>
    private MainWindow? active;

    public CommandLineRouterTests() {
        Directory.CreateDirectory(Path.Combine(folder, "files", "one", "deeper"));
        Directory.CreateDirectory(Path.Combine(folder, "files", "two"));
        Directory.CreateDirectory(Path.Combine(folder, "files", "loose"));
        // The search for .editorconfig files stops here.
        File.WriteAllText(Path.Combine(folder, "files", ".editorconfig"), "root = true\n");
        folders = new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        (logger, sink) = CollectingSink.CreateLogger();
    }

    private string Files => Path.Combine(folder, "files");

    public void Dispose() => FolderDeleter.Delete(folder);

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> under the files folder; returns its path.</summary>
    private string WriteFile(string name, string text) {
        var path = Path.Combine(Files, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>
    /// A main window shown at a fixed size in the background, whose questions fail the test and whose
    /// errors the test collects.
    /// </summary>
    private MainWindow CreateWindow() {
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, folders);
        announcers[window] = announcer;
        windows.Add(window);
        window.Size = window.FromDip(WindowSize);
        window.Documents.Ask = question => throw new InvalidOperationException($"Asked: {question.Text}");
        window.ChooseSavePath = (_, name) => throw new InvalidOperationException($"Asked where to save {name}.");
        window.Tabs.AskToSave = name => throw new InvalidOperationException($"Asked to save {name}.");
        window.ShowError = message => errors.Add((window, message));
        MainWindowBuilder.ShowInBackground(window);
        return window;
    }

    /// <summary>
    /// A router among <paramref name="existing"/>, the last of them active last, which opens new windows
    /// as the test's, records the windows it brings forward, and routes nothing before
    /// <paramref name="ready"/> (at once when null).
    /// </summary>
    private CommandLineRouter CreateRouter(IEnumerable<MainWindow> existing, Task? ready = null) {
        CommandLineRouter router = new(CreateWindow, ready ?? Task.CompletedTask, logger) {
            BringForward = broughtForward.Add,
            IsActive = window => ReferenceEquals(window, active),
        };
        foreach (var window in existing) {
            router.Add(window);
        }

        return router;
    }

    /// <summary>Runs <paramref name="body"/> on the GUI thread, then destroys every window the test made.</summary>
    private Task Run(Func<Task> body) => Gui.Run(async () => {
        try {
            await body();
        } finally {
            foreach (var window in windows.Where(window => !window.IsDisposed)) {
                window.Destroy();
            }
        }
    });

    /// <summary>A command line typed in <paramref name="currentFolder"/> (the files folder when null).</summary>
    private IReadOnlyList<string> Message(string? currentFolder, params string[] paths) =>
        CommandLineRouter.CreateMessage(currentFolder ?? Files, paths);

    /// <summary>Where the caret of <paramref name="page"/> is, as the file counts its lines and columns.</summary>
    private static (int Line, int Column) CaretOf(EditorPage page) {
        var position = page.Editor.InsertionPoint;
        return (page.Lines.GetLine(position) + 1, page.Lines.GetColumn(position));
    }

    [Fact]
    public Task AFolderOpensInTheEmptyWindow() => Run(async () => {
        var window = CreateWindow();
        var router = CreateRouter([window]);

        await router.RouteAsync(Message(null, "one"));

        window.Workspace!.Root.Should().Be(Path.Combine(Files, "one"));
        windows.Should().ContainSingle("the empty window took the folder rather than stay empty");
        broughtForward.Should().Equal(window);
        errors.Should().BeEmpty();
    });

    [Fact]
    public Task AFolderOpenAlreadyBringsItsWindowForward() => Run(async () => {
        var holder = CreateWindow();
        (await holder.OpenFolderAsync(Path.Combine(Files, "one"))).Should().BeTrue();
        var empty = CreateWindow();
        var router = CreateRouter([holder, empty]);
        announcers[holder].Clear();

        await router.RouteAsync(Message(Files, Path.Combine(Files, "ONE") + Path.DirectorySeparatorChar));

        broughtForward.Should().Equal(holder);
        empty.Workspace.Should().BeNull();
        windows.Should().HaveCount(2);
        announcers[holder].Messages.Should().BeEmpty("the window coming forward says its title itself");
    });

    [Fact]
    public Task AFolderOpenInTheActiveWindowSaysSo() => Run(async () => {
        var holder = CreateWindow();
        (await holder.OpenFolderAsync(Path.Combine(Files, "one"))).Should().BeTrue();
        var router = CreateRouter([holder]);
        active = holder;
        announcers[holder].Clear();

        await router.RouteAsync(Message(null, "one"));

        announcers[holder].Messages.Should().Equal("one is open.");
    });

    [Fact]
    public Task AFolderOpensInANewWindowWhenNoneIsEmpty() => Run(async () => {
        var busy = CreateWindow();
        busy.Page.Editor.WriteText("draft");
        var router = CreateRouter([busy]);

        await router.RouteAsync(Message(null, "two"));

        windows.Should().HaveCount(2);
        var opened = windows[1];
        opened.Workspace!.Root.Should().Be(Path.Combine(Files, "two"));
        busy.Workspace.Should().BeNull();
        busy.Page.Text.Should().Be("draft");
        router.Windows.Should().Contain(opened);
        router.LastActive.Should().BeSameAs(opened, "the window opened last is the one in front");
        broughtForward.Should().Equal(opened);
    });

    [Fact]
    public Task AFileOpensInTheWindowWhoseFolderHoldsItAtItsLineAndColumn() => Run(async () => {
        // A long first line, which wraps, and CRLF line endings: the line is the file's, not the display's.
        var path = WriteFile(Path.Combine("one", "a.cs"), new string('x', 400) + "\r\nint b;\r\n  int c;\r\n");
        var one = CreateWindow();
        (await one.OpenFolderAsync(Path.Combine(Files, "one"))).Should().BeTrue();
        var two = CreateWindow();
        (await two.OpenFolderAsync(Path.Combine(Files, "two"))).Should().BeTrue();
        var router = CreateRouter([one, two]);
        announcers[one].Clear();

        await router.RouteAsync(Message(Path.Combine(Files, "two"), Path.Combine("..", "one", "a.cs") + ":3:4"));

        var page = one.Tabs.Current!;
        page.Document.Path.Should().Be(path);
        CaretOf(page).Should().Be((3, 4));
        page.Editor.SelectionLength.Should().Be(0, "nothing is selected");
        two.Tabs.Pages.Should().OnlyContain(other => other.Document.IsUntitled);
        broughtForward.Should().Equal(one);
        announcers[one].Messages.Should().BeEmpty("the editor taking the focus reads its line");

        // Again, with lines wrapped: still the file's third line, and past the end of it its end.
        page.IsWordWrapped = true;
        await router.RouteAsync(Message(null, Path.Combine("one", "a.cs") + ":3:99"));

        one.Tabs.Count.Should().Be(1);
        CaretOf(page).Should().Be((3, 9));
    });

    [Fact]
    public Task AFileInADeeperFolderGoesToItsWindow() => Run(async () => {
        var path = WriteFile(Path.Combine("one", "deeper", "c.cs"), "int c;\n");
        var outer = CreateWindow();
        (await outer.OpenFolderAsync(Path.Combine(Files, "one"))).Should().BeTrue();
        var inner = CreateWindow();
        (await inner.OpenFolderAsync(Path.Combine(Files, "one", "deeper"))).Should().BeTrue();
        var router = CreateRouter([inner, outer]);

        await router.RouteAsync(Message(null, path));

        inner.Tabs.Find(WorkspaceKind.Local, path).Should().NotBeNull();
        outer.Tabs.Find(WorkspaceKind.Local, path).Should().BeNull();
    });

    [Fact]
    public Task AFileOutsideEveryFolderOpensInTheLastActiveWindow() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "d.txt"), "one\ntwo\n");
        var first = CreateWindow();
        var second = CreateWindow();
        var router = CreateRouter([first, second]);
        router.NoteActive(first);

        await router.RouteAsync(Message(null, path + ":2"));

        first.Tabs.Current!.Document.Path.Should().Be(path);
        CaretOf(first.Tabs.Current).Should().Be((2, 1));
        second.Tabs.Pages.Should().OnlyContain(page => page.Document.IsUntitled);
        broughtForward.Should().Equal(first);
    });

    [Fact]
    public Task AFileOpenAlreadyGoesToTheWindowThatHasIt() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "e.txt"), "one\ntwo\nthree\n");
        var holder = CreateWindow();
        (await holder.OpenAsync(path)).Should().NotBeNull();
        holder.Tabs.AddUntitled();
        var other = CreateWindow();
        var router = CreateRouter([holder, other]);

        await router.RouteAsync(Message(null, path + ":3"));

        holder.Tabs.Current!.Document.Path.Should().Be(path);
        CaretOf(holder.Tabs.Current).Should().Be((3, 1));
        other.Tabs.Pages.Should().OnlyContain(page => page.Document.IsUntitled);
    });

    [Fact]
    public Task TheCurrentFileOfTheActiveWindowSaysWhereTheCaretWent() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "f.txt"), "one\ntwo\nthree\n");
        var window = CreateWindow();
        (await window.OpenAsync(path)).Should().NotBeNull();
        var router = CreateRouter([window]);
        active = window;
        announcers[window].Clear();

        await router.RouteAsync(Message(null, path + ":2:3"));

        CaretOf(window.Page).Should().Be((2, 3));
        announcers[window].Messages.Should().Equal("Line 2, column 3.");
    });

    [Fact]
    public Task AMissingFileOpensAsANewUnsavedDocument() => Run(async () => {
        var path = Path.Combine(Files, "loose", "new.cs");
        var window = CreateWindow();
        var router = CreateRouter([window]);

        await router.RouteAsync(Message(Path.Combine(Files, "loose"), "new.cs:5"));

        var page = window.Page;
        window.Tabs.Count.Should().Be(1, "the empty untitled tab made way");
        page.Document.Path.Should().Be(path);
        page.Document.IsModified.Should().BeFalse();
        page.Text.Should().BeEmpty();
        page.Language!.Id.Should().Be("csharp");
        File.Exists(path).Should().BeFalse("nothing is written until the user saves");
        errors.Should().BeEmpty();

        (await window.Documents.SaveAsync(page)).Should().BeTrue();
        File.Exists(path).Should().BeTrue();
    });

    [Fact]
    public Task APathWhoseFolderIsMissingSaysSoAndOpensNothing() => Run(async () => {
        var window = CreateWindow();
        var router = CreateRouter([window]);
        var missing = Path.Combine(Files, "nowhere", "g.cs");

        await router.RouteAsync(Message(null, Path.Combine("nowhere", "g.cs") + ":2"));

        errors.Should().Equal((window, $"Stilion couldn't find {missing}."));
        window.Tabs.Pages.Should().OnlyContain(page => page.Document.IsUntitled);
        windows.Should().ContainSingle();
        broughtForward.Should().Equal(window);
        sink.Events.Should().Contain(e => e.Level == LogEventLevel.Warning);
    });

    [Fact]
    public Task AnEmptyCommandLineBringsTheLastActiveWindowForward() => Run(async () => {
        var first = CreateWindow();
        var second = CreateWindow();
        var router = CreateRouter([first, second]);

        await router.RouteAsync(Message(null));
        router.NoteActive(first);
        await router.RouteAsync(Message(null));

        broughtForward.Should().Equal(second, first);
        windows.Should().HaveCount(2);
    });

    [Fact]
    public Task AMessageFromAnotherVersionOpensNothing() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "h.txt"), "h\n");
        var window = CreateWindow();
        var router = CreateRouter([window]);

        await router.RouteAsync(["stilion-open-0", Files, path]);
        await router.RouteAsync([]);

        window.Tabs.Pages.Should().OnlyContain(page => page.Document.IsUntitled);
        broughtForward.Should().Equal(window, window);
        sink.Events.Count(e => e.Level == LogEventLevel.Warning).Should().Be(2);
    });

    [Fact]
    public Task NothingIsRoutedBeforeTheSessionIsRestored() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "i.txt"), "i\n");
        var window = CreateWindow();
        TaskCompletionSource restored = new();
        var router = CreateRouter([window], restored.Task);

        var routing = router.RouteAsync(Message(null, path));
        await Task.Delay(Settle);

        routing.IsCompleted.Should().BeFalse();
        window.Page.Document.IsUntitled.Should().BeTrue();

        restored.SetResult();
        await routing;
        window.Page.Document.Path.Should().Be(path);
    });

    [Fact]
    public Task RequestsAreRoutedOneAfterTheOtherInOrder() => Run(async () => {
        var first = WriteFile(Path.Combine("loose", "j.txt"), "j\n");
        var second = WriteFile(Path.Combine("loose", "k.txt"), "k\n");
        var window = CreateWindow();
        var router = CreateRouter([window]);

        var one = router.RouteAsync(Message(null, first));
        var two = router.RouteAsync(Message(null, second, first + ":1"));
        await Task.WhenAll(one, two);

        window.Tabs.Pages.Select(page => page.Document.Path).Should().Equal(first, second);
        window.Page.Document.Path.Should().Be(first, "the last request was the first file again");
    });

    [Fact]
    public Task NothingIsRoutedOnceTheAppIsExiting() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "l.txt"), "l\n");
        var window = CreateWindow();
        var router = CreateRouter([window]);
        router.Close();

        await router.RouteAsync(Message(null, path));

        window.Page.Document.IsUntitled.Should().BeTrue();
        broughtForward.Should().BeEmpty();
    });

    // --- --file-associations ---

    /// <summary>Has <paramref name="window"/> note the page its Settings dialog opens on, rather than show it.</summary>
    private static List<string> NotePages(MainWindow window) {
        List<string> pages = [];
        window.ShowSettingsDialog = dialog => {
            pages.Add(dialog.PageList.GetItemText(dialog.Pages.SelectedIndex));
            return StandardId.Cancel;
        };
        return pages;
    }

    [Fact]
    public Task FileAssociationsOpenInTheLastActiveWindow() => Run(async () => {
        var first = CreateWindow();
        var second = CreateWindow();
        var pages = NotePages(first);
        NotePages(second);
        var router = CreateRouter([first, second]);
        router.NoteActive(first);

        await router.RouteAsync(CommandLineRouter.CreateMessage(Files, [], isForFileAssociations: true));
        await Gui.WaitUntil(() => pages.Count > 0);

        pages.Should().Equal("File Associations");
        broughtForward.Should().Equal(first);
        windows.Should().HaveCount(2);
        errors.Should().BeEmpty();
    });

    [Fact]
    public Task FileAssociationsOpenAfterTheFilesBesideThem() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "o.txt"), "o\n");
        var window = CreateWindow();
        string? shownWith = null;
        window.ShowSettingsDialog = _ => {
            shownWith = window.Page.Document.Path;
            return StandardId.Cancel;
        };
        var router = CreateRouter([window]);

        await router.RouteAsync(CommandLineRouter.CreateMessage(Files, [path], isForFileAssociations: true));
        await Gui.WaitUntil(() => shownWith is not null);

        shownWith.Should().Be(path);
    });

    [Fact]
    public Task FileAssociationsOpenAWindowWhenThereIsNone() => Run(async () => {
        var router = CreateRouter([]);

        var routing = router.RouteAsync(CommandLineRouter.CreateMessage(Files, [], isForFileAssociations: true));
        await Gui.WaitUntil(() => windows.Count > 0);
        var pages = NotePages(windows[0]);
        await routing;
        await Gui.WaitUntil(() => pages.Count > 0);

        pages.Should().Equal("File Associations");
        windows.Should().ContainSingle();
    });

    // As when the installer's last page starts Stilion twice, and the user runs something else before closing the dialog.
    [Fact]
    public Task WithADialogOpenFileAssociationsSayWhyTheyDontAndNothingWaitsForIt() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "p.txt"), "p\n");
        var window = CreateWindow();
        List<SettingsDialog> shown = [];
        window.ShowSettingsDialog = dialog => {
            shown.Add(dialog);
            return dialog.ShowModal();
        };
        var router = CreateRouter([window]);
        var message = CommandLineRouter.CreateMessage(Files, [], isForFileAssociations: true);
        await router.RouteAsync(message);
        await Gui.WaitUntil(() => !window.CanShowDialog);
        try {
            announcers[window].Clear();

            await router.RouteAsync(message);
            await Gui.WaitUntil(() => announcers[window].Messages.Count > 0);

            announcers[window].Messages.Should().Equal(
                "The File Associations page can't open while another dialog is open. Close it, then choose Settings on the File menu."
            );
            window.GetStatusText(StatusBarField.Message).Should().Be(announcers[window].Messages[0]);
            broughtForward.Should().Equal(window, window);
            await router.RouteAsync(Message(null, path));
            window.Page.Document.Path.Should().Be(path);
        } finally {
            shown[0].EndModal(StandardId.Cancel);
            await Gui.WaitUntil(() => window.CanShowDialog);
        }

        shown.Should().ContainSingle();
    });

    [Fact]
    public Task AWindowDestroyedLeavesTheRouter() => Run(async () => {
        var first = CreateWindow();
        var second = CreateWindow();
        var router = CreateRouter([first, second]);

        second.Destroy();
        await Gui.WaitUntil(() => second.IsDisposed);

        router.Windows.Should().Equal(first);
        router.LastActive.Should().BeSameAs(first);
    });

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(2, 1, 4)]
    [InlineData(2, 3, 6)]
    // A column past the end of its line is its end; a line past the last is the last.
    [InlineData(2, 99, 7)]
    [InlineData(99, 1, 8)]
    [InlineData(Int32.MaxValue, Int32.MaxValue, 8)]
    public void FindsThePositionOfALineAndAColumnAsTheFileCountsThem(int line, int column, int expected) {
        LineMap lines = new("abc\ndef\n");

        CommandLineRouter.PositionOf(lines, line, column).Should().Be(expected);
    }

    [Fact]
    public void ReadsBackTheMessageItMakes() {
        var message = CommandLineRouter.CreateMessage(@"C:\work", ["a.cs:3", "b"]);

        message.Should().Equal(CommandLine.HandOverFormat, @"C:\work", "a.cs:3", "b");
        CommandLineRouter.TryReadMessage(message, out var current, out var paths, out var isForFileAssociations).Should().BeTrue();
        current.Should().Be(@"C:\work");
        paths.Should().Equal("a.cs:3", "b");
        isForFileAssociations.Should().BeFalse();
        CommandLineRouter.TryReadMessage(["other", @"C:\work"], out _, out _, out _).Should().BeFalse();
        CommandLineRouter.TryReadMessage([CommandLine.HandOverFormat], out _, out _, out _).Should().BeFalse();
        CommandLineRouter.TryReadMessage([], out _, out _, out _).Should().BeFalse();
    }

    // The copy that runs may be from before the option: it must still read the command lines without it.
    [Fact]
    public void TheFileAssociationsOptionHasAFormOfItsOwn() {
        var message = CommandLineRouter.CreateMessage(@"C:\work", ["a.cs"], isForFileAssociations: true);

        CommandLine.HandOverFormat.Should().Be("stilion-open-1");
        message.Should().Equal("stilion-file-associations-1", @"C:\work", "a.cs");
        CommandLineRouter.TryReadMessage(message, out var current, out var paths, out var isForFileAssociations).Should().BeTrue();
        current.Should().Be(@"C:\work");
        paths.Should().Equal("a.cs");
        isForFileAssociations.Should().BeTrue();
        CommandLineRouter.TryReadMessage([CommandLine.HandOverFileAssociationsFormat], out _, out _, out _).Should().BeFalse();
    }

    // In one process, as the plan has it: the test claims a name of its own, then claims it again as a
    // copy started later would.
    [Fact]
    public Task ASecondStartsCommandLineReachesTheFirst() => Run(async () => {
        var path = WriteFile(Path.Combine("loose", "m.txt"), "one\ntwo\n");
        var window = CreateWindow();
        var router = CreateRouter([window]);
        var name = $"{App.InstanceName}.Tests-{Guid.NewGuid():N}";
        using var first = SingleInstance.Claim(name, []);
        first.Should().NotBeNull();
        first!.MessageReceived += (_, e) => _ = router.RouteAsync(e.Arguments);

        // Off the GUI thread, as another process is: it waits for the first to take the message.
        var second = await Task.Run(() => SingleInstance.Claim(name, Message(Path.Combine(Files, "loose"), "m.txt:2")));

        second.Should().BeNull("the first took the message");
        await Gui.WaitUntil(() => window.Page.Document.Path == path);
        await Gui.WaitUntil(() => CaretOf(window.Page) == (2, 1));
    });

    // The real program, started as a second copy: it hands over its current folder and its paths as
    // typed, and exits with success at once, opening no window.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASecondCopyHandsOverItsCommandLineAndExits(bool isForFileAssociations) => Run(async () => {
        var name = $"{App.InstanceName}.Tests-{Guid.NewGuid():N}";
        List<IReadOnlyList<string>> received = [];
        using var first = SingleInstance.Claim(name, []);
        first.Should().NotBeNull("the test's copy is the first of its own name");
        first!.MessageReceived += (_, e) => received.Add(e.Arguments);
        var current = Path.Combine(Files, "loose");
        ProcessStartInfo start = new(Path.Combine(AppContext.BaseDirectory, $"{App.CommandName}.exe")) {
            WorkingDirectory = current,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in new[] { CommandLine.Instance, name, "n.cs:3:2", Path.Combine("my files", "read me.txt") }) {
            start.ArgumentList.Add(argument);
        }

        if (isForFileAssociations) {
            start.ArgumentList.Add("--file-associations");
        }

        using var process = Process.Start(start)!;
        try {
            using CancellationTokenSource timeout = new(Gui.Timeout - TimeSpan.FromSeconds(2));
            await process.WaitForExitAsync(timeout.Token);

            process.ExitCode.Should().Be(ExitCode.Success);
            await Gui.WaitUntil(() => received.Count == 1);
            CommandLineRouter.TryReadMessage(received[0], out var folderSent, out var paths, out var isRead).Should().BeTrue();
            isRead.Should().Be(isForFileAssociations);
            Path.TrimEndingDirectorySeparator(folderSent).Should().BeEquivalentTo(current);
            paths.Should().Equal("n.cs:3:2", Path.Combine("my files", "read me.txt"));
        } finally {
            if (!process.HasExited) {
                process.Kill(entireProcessTree: true);
            }
        }
    });
}
