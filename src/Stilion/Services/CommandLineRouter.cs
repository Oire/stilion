using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using CommandLine = Oire.Stilion.Utils.Constants.CommandLine;

namespace Oire.Stilion.Services;

/// <summary>
/// Opens what the command line asks for in the running copy, as VS Code's <c>code</c> does: the
/// copy's own command line once the session is restored, and each command line a copy started later
/// hands it (<see cref="SingleInstance"/>). A folder brings forward the window that has it, or opens
/// in an empty window or a new one; a file opens in the window that has it open, or whose folder holds
/// it, or else in the last active window, at its line and column. The window that gets it comes to
/// the front: the user asked for it. <see cref="CommandLine.FileAssociations"/> opens Settings on its File
/// Associations page in the last active window, after the folders and files.
/// </summary>
/// <remarks>
/// <para>
/// A copy hands over <see cref="CreateMessage"/>: <see cref="CommandLine.HandOverFormat"/>, or
/// <see cref="CommandLine.HandOverFileAssociationsFormat"/> with that option, its current folder, which relative paths resolve against, then the paths as typed, which
/// <see cref="StartupOptions.Resolve"/> reads off the GUI thread. Requests are routed one after the
/// other, none before the session is restored (<c>ready</c>), and none once the app is exiting
/// (<see cref="Close"/>).
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class CommandLineRouter {
    private readonly Func<MainWindow> openWindow;
    private readonly ILogger logger;

    /// <summary>The open windows, the one active last at the end.</summary>
    private readonly List<MainWindow> windows = [];

    /// <summary>The request being routed, or the last one; the restore before the first.</summary>
    private readonly SerialTasks routing;

    private bool isClosed;

    /// <summary>Routes requests among the windows <see cref="Add"/> gives it.</summary>
    /// <param name="openWindow">Opens a new main window, shown, whose session is kept.</param>
    /// <param name="ready">Completes once the session is restored: nothing is routed before.</param>
    /// <param name="logger">Where what's routed is logged; Serilog's shared logger when null.</param>
    public CommandLineRouter(Func<MainWindow> openWindow, Task ready, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(openWindow);
        ArgumentNullException.ThrowIfNull(ready);

        this.openWindow = openWindow;
        routing = new SerialTasks(ready);
        this.logger = (logger ?? Log.Logger).ForContext<CommandLineRouter>();
    }

    /// <summary>The open windows, the one active last at the end.</summary>
    internal IReadOnlyList<MainWindow> Windows => windows;

    /// <summary>The window active last, or the one opened last when none was active yet; null with none open.</summary>
    internal MainWindow? LastActive => windows.LastOrDefault(static window => window.IsOpen);

    /// <summary>
    /// Brings a window to the front (<see cref="MainWindow.BringForward"/>): the copy started later let this one
    /// take the foreground (<c>AllowSetForegroundWindow</c>, which WxKit's <see cref="SingleInstance.Claim"/>
    /// calls). Tests replace it: a test never takes the foreground.
    /// </summary>
    internal Action<MainWindow> BringForward { get; set; } = static window => window.BringForward();

    /// <summary>Whether a window is the active window; tests replace it, since theirs never are.</summary>
    internal Func<MainWindow, bool> IsActive { get; set; } = static window => window.IsActive;

    /// <summary>
    /// The message a copy hands the running one: <see cref="CommandLine.HandOverFormat"/>, or
    /// <see cref="CommandLine.HandOverFileAssociationsFormat"/> when <paramref name="isForFileAssociations"/>,
    /// <paramref name="currentFolder"/>, then <paramref name="paths"/> as typed.
    /// </summary>
    public static IReadOnlyList<string> CreateMessage(
        string currentFolder,
        IEnumerable<string> paths,
        bool isForFileAssociations = false
    ) {
        ArgumentException.ThrowIfNullOrEmpty(currentFolder);
        ArgumentNullException.ThrowIfNull(paths);

        var format = isForFileAssociations ? CommandLine.HandOverFileAssociationsFormat : CommandLine.HandOverFormat;
        return [format, currentFolder, .. paths];
    }

    /// <summary>
    /// Reads a message <see cref="CreateMessage"/> made: false for one it didn't, as from another
    /// version of the app.
    /// </summary>
    internal static bool TryReadMessage(
        IReadOnlyList<string> message,
        out string currentFolder,
        out IReadOnlyList<string> paths,
        out bool isForFileAssociations
    ) {
        ArgumentNullException.ThrowIfNull(message);

        isForFileAssociations = message.Count > 0 && message[0] == CommandLine.HandOverFileAssociationsFormat;
        if (message.Count < 2
            || (!isForFileAssociations && message[0] != CommandLine.HandOverFormat)
            || String.IsNullOrEmpty(message[1])) {
            currentFolder = String.Empty;
            paths = [];
            return false;
        }

        currentFolder = message[1];
        paths = [.. message.Skip(2)];
        return true;
    }

    /// <summary>
    /// The position of <paramref name="line"/> and <paramref name="column"/>, both counted from 1, in
    /// the text <paramref name="lines"/> counts as the file does, never display lines: a line past the
    /// last is the last, and a column past the end of the line its end.
    /// </summary>
    internal static int PositionOf(LineMap lines, int line, int column) {
        ArgumentNullException.ThrowIfNull(lines);

        var index = Math.Clamp(line, 1, lines.LineCount) - 1;
        var lastColumn = lines.GetLineLength(index) + 1;
        return lines.GetLineStart(index) + Math.Clamp(column, 1, lastColumn) - 1;
    }

    /// <summary>
    /// Routes requests to <paramref name="window"/> too, the active one until another is activated,
    /// until it's destroyed. A window given again is left as it is.
    /// </summary>
    public void Add(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        if (windows.Contains(window)) {
            return;
        }

        windows.Add(window);
        window.Activated += (_, e) => {
            e.Skip();
            if (e.IsActive) {
                NoteActive(window);
            }
        };
        window.Disposed += (_, _) => windows.Remove(window);
    }

    /// <summary><paramref name="window"/> was activated: files outside every folder go to it from now on.</summary>
    internal void NoteActive(MainWindow window) {
        if (windows.Remove(window)) {
            windows.Add(window);
        }
    }

    /// <summary>The app is exiting: nothing more is routed, and what comes is logged and dropped.</summary>
    public void Close() => isClosed = true;

    /// <summary>
    /// Opens what <paramref name="message"/> (<see cref="CreateMessage"/>) asks for, after the requests
    /// before it; an empty command line, or a message this version can't read, brings the last active
    /// window forward. Failures are logged, never thrown.
    /// </summary>
    /// <returns>A task that completes once it's routed.</returns>
    public Task RouteAsync(IReadOnlyList<string> message) {
        ArgumentNullException.ThrowIfNull(message);

        return routing.Run(async () => {
            try {
                await RouteNowAsync(message);
            } catch (Exception error) when (error is not OutOfMemoryException) {
                logger.Error(error, "Unable to open what the command line asked for");
            }
        });
    }

    private async Task RouteNowAsync(IReadOnlyList<string> message) {
        if (isClosed) {
            logger.Information("Not opening what the command line asked for: the app is exiting");
            return;
        }

        if (!TryReadMessage(message, out var currentFolder, out var paths, out var isForFileAssociations)) {
            logger.Warning("A copy of the app handed over a command line this version can't read: {Message}", message);
            BringLastForward();
            return;
        }

        if (paths.Count == 0) {
            if (isForFileAssociations) {
                ShowFileAssociations();
            } else {
                BringLastForward();
            }

            return;
        }

        logger.Information("Opening the command line {Paths} from {Folder}", paths, currentFolder);
        var requests = await Task.Run(() => StartupOptions.Resolve(paths, currentFolder));
        foreach (var request in requests) {
            if (isClosed) {
                return;
            }

            switch (request.Kind) {
                case OpenRequestKind.Folder:
                    await OpenFolderAsync(request.Path);
                    break;
                case OpenRequestKind.File:
                case OpenRequestKind.NewFile:
                    await OpenFileAsync(request);
                    break;
                default:
                    TellMissing(request.Path);
                    break;
            }
        }

        if (isForFileAssociations && !isClosed) {
            ShowFileAssociations();
        }
    }

    /// <summary>
    /// Brings the last active window forward, or opens one when there's none, and opens Settings on its File Associations
    /// page there. The request is done before: the dialog stays until the user closes it, and what other copies hand over
    /// meanwhile doesn't wait for that.
    /// </summary>
    private void ShowFileAssociations() {
        logger.Information("Opening Settings on File Associations, as the command line asked for");
        var target = BringLastForward();
        Application.Post(target.ShowFileAssociations);
    }

    /// <summary>Brings the last active window forward, or opens one when there's none.</summary>
    private MainWindow BringLastForward() {
        if (LastActive is not { } window) {
            return OpenWindow();
        }

        BringForward(window);
        return window;
    }

    /// <summary>
    /// Brings forward the window that has <paramref name="folder"/> open, saying so when it's the active
    /// window already, as nothing changes then; or opens it in an empty window, or a new one.
    /// </summary>
    private async Task OpenFolderAsync(string folder) {
        if (windows.Find(window => window.IsOpen && HasFolder(window, folder)) is { } holder) {
            var wasActive = IsActive(holder);
            BringForward(holder);
            if (wasActive) {
                // TRANSLATORS: {0} is a folder's name, in answer to a command line that asked to open it.
                holder.Announcer.Announce(_("{0} is open.", holder.Workspace!.DisplayName), AnnouncementPriority.Medium);
            }

            return;
        }

        // A window with nothing in it, as the app's first is, takes the folder rather than stay empty.
        var target = windows.LastOrDefault(IsEmpty) ?? OpenWindow();
        await target.OpenFolderAsync(folder);
        if (target.IsOpen) {
            BringForward(target);
        }
    }

    /// <summary>
    /// Opens the file of <paramref name="request"/>, or a new document for it, in the window that has it
    /// open, or whose folder holds it, the deepest when several do, or else in the last active window;
    /// goes to its line and column; puts the focus in its editor and brings the window forward. When
    /// none of that moves the focus, as for the current tab of the active window, the line and column
    /// are said.
    /// </summary>
    private async Task OpenFileAsync(OpenRequest request) {
        var path = request.Path;
        var target = windows.LastOrDefault(window => window.IsOpen && window.Tabs.Find(WorkspaceKind.Local, path) is not null)
            ?? windows
                .Where(window => window.IsOpen && window.Workspace is LocalWorkspace workspace && workspace.IsUnder(path, workspace.Root))
                .MaxBy(window => window.Workspace!.Root.Length)
            ?? LastActive
            ?? OpenWindow();
        var isSaidAlready = !(IsActive(target) && target.Tabs.Current is { } current
            && ReferenceEquals(current, target.Tabs.Find(WorkspaceKind.Local, path)));

        var page = request.Kind == OpenRequestKind.NewFile
            ? await target.OpenNewFileAsync(path)
            : await target.OpenAsync(path);
        if (!target.IsOpen) {
            return;
        }

        if (page is not null && !page.IsDisposed && request.Line is { } line) {
            var lines = page.Lines;
            var position = PositionOf(lines, line, request.Column ?? 1);
            page.GoToPosition(position);
            // Otherwise the editor that takes the focus, or the window as it comes forward, reads its line.
            if (!isSaidAlready) {
                target.Announcer.Announce(
                    // TRANSLATORS: Where the insertion point went, said by the screen reader.
                    _("Line {0}, column {1}.", lines.GetLine(position) + 1, lines.GetColumn(position)),
                    AnnouncementPriority.Medium
                );
            }
        }

        // Before the window comes forward, so it comes with the focus where the file is.
        target.Tabs.FocusCurrent();
        BringForward(target);
    }

    /// <summary>Says, in the last active window brought forward, that <paramref name="path"/> can't be opened.</summary>
    private void TellMissing(string path) {
        logger.Warning("Not opening {Path} from the command line: neither it nor its folder is there", path);
        var target = LastActive ?? OpenWindow();
        BringForward(target);
        // TRANSLATORS: {0} is the path of a file or a folder given on the command line.
        target.ShowError(_("Stilion couldn't find {0}.", path));
    }

    /// <summary>Opens a new window and routes requests to it.</summary>
    private MainWindow OpenWindow() {
        var window = openWindow();
        Add(window);
        return window;
    }

    /// <summary>Whether <paramref name="window"/> has <paramref name="folder"/>, a full path, open.</summary>
    private static bool HasFolder(MainWindow window, string folder) =>
        window.Workspace is LocalWorkspace workspace
            && String.Equals(workspace.Root, Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether <paramref name="window"/> holds nothing: no folder, and no tab but untitled ones, empty
    /// and unchanged.
    /// </summary>
    private static bool IsEmpty(MainWindow window) =>
        window.IsOpen && window.Workspace is null && window.Tabs.Pages.All(page =>
            page.Document.IsUntitled && !page.Document.IsModified && page.Editor.LastPosition == 0
        );
}
