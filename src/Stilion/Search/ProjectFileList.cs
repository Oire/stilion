using System.Diagnostics;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Ui.Dialogs;
using Serilog;
using WxKit;

namespace Oire.Stilion.Search;

/// <summary>
/// The files of a window's open folder, for Quick Open: those a search looks into, since ripgrep gives both. They're
/// listed in the background, first as Quick Open first opens.
/// </summary>
/// <remarks>
/// <para>
/// Only ripgrep knows which files its ignore rules hide, so nothing is ever added to the list, or taken off it, for a
/// change the folder's watch tells of: ripgrep lists the files again, and the list it had stays until the new one is
/// whole. It does so each time Quick Open opens (<see cref="Use"/>), and, while that is open, once the changes on
/// disk have settled. A build that writes thousands of files meanwhile costs nothing, and a file that changed what is
/// ignored, a renamed folder and a watch that lost track need nothing of their own.
/// </para>
/// <para>
/// Another folder (<see cref="Follow"/>) and other exclude settings empty the list at once. Every member must be called
/// on the GUI thread.
/// </para>
/// </remarks>
internal sealed class ProjectFileList: IDisposable {
    /// <summary>
    /// How long after a batch of changes on disk the files are listed again. The watch waits for a burst to end by itself;
    /// this has a file written to all the time start ripgrep no more than twice a second.
    /// </summary>
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>How often the files found so far are shown, while there is no whole list yet.</summary>
    private static readonly TimeSpan ShowInterval = TimeSpan.FromMilliseconds(100);

    private readonly Func<IReadOnlyList<string>> readExcludes;
    private readonly ILogger logger = Log.ForContext<ProjectFileList>();
    private IDelayTimer settleTimer = new DelayTimer();

    /// <summary>What stops the listing under way; null while there's none.</summary>
    private CancellationTokenSource? running;

    /// <summary>The exclude settings the list was made with, or is being made with; null before the first listing.</summary>
    private string[]? excludes;

    /// <summary>Whether <see cref="Files"/> is a whole list, though perhaps an old one.</summary>
    private bool isWhole;

    /// <summary>Whether something changed on disk since the listing under way began, so another must follow it.</summary>
    private bool isOutdated;

    private bool isInUse;

    /// <param name="readExcludes">Gives the exclude settings as they are now.</param>
    public ProjectFileList(Func<IReadOnlyList<string>> readExcludes) {
        ArgumentNullException.ThrowIfNull(readExcludes);

        this.readExcludes = readExcludes;
        settleTimer.Elapsed += OnSettled;
    }

    /// <summary>Raised when the files, the folder, or whether they're being listed changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The folder they're in; null while none is open.</summary>
    public IWorkspace? Workspace { get; private set; }

    /// <summary>
    /// The files found, as Quick Open's items (<see cref="ItemOf"/>): in the order of their paths once they're all there,
    /// and as ripgrep finds them before. The list never changes: another takes its place.
    /// </summary>
    public IReadOnlyList<FilterListItem> Files { get; private set; } = [];

    /// <summary>Whether ripgrep is listing the files, for the first time or again.</summary>
    public bool IsListing => running is not null;

    /// <summary>Why the last listing failed, null when it didn't. <see cref="Files"/> is what there was before it, or what it found.</summary>
    public WorkspaceError? Error { get; private set; }

    /// <summary>
    /// What waits for changes on disk to settle: WxKit's timer, or one tests fire themselves. Setting it disposes the
    /// one before.
    /// </summary>
    internal IDelayTimer SettleTimer {
        get => settleTimer;
        set {
            ArgumentNullException.ThrowIfNull(value);

            settleTimer.Elapsed -= OnSettled;
            settleTimer.Dispose();
            settleTimer = value;
            settleTimer.Elapsed += OnSettled;
        }
    }

    /// <summary>
    /// The item Quick Open lists for the file at <paramref name="path"/>, relative to the folder of
    /// <paramref name="workspace"/>: its name, with the folder it's in, and the path as what it stands for.
    /// </summary>
    public static FilterListItem ItemOf(IWorkspace workspace, string path) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        return new FilterListItem(
            workspace.GetName(path),
            workspace.GetParent(path) is { Length: > 0 } folder ? folder : null,
            path
        ) { SearchedText = path };
    }

    /// <summary>The window shows <paramref name="workspace"/> now, null for no folder: the files of the one before go.</summary>
    public void Follow(IWorkspace? workspace) {
        if (!ReferenceEquals(workspace, Workspace)) {
            Workspace = workspace;
            StartOver();
        }
    }

    /// <summary>Quick Open opens: lists the files again, and follows the changes on disk until <see cref="Release"/>.</summary>
    public void Use() {
        isInUse = true;
        ListAgain();
    }

    /// <summary>Quick Open closed. A listing under way goes on, so its files are there the next time.</summary>
    public void Release() {
        // The window may have closed under the dialog, and the timer gone with it.
        if (!isInUse) {
            return;
        }

        isInUse = false;
        settleTimer.Stop();
    }

    /// <summary>
    /// The watch of <paramref name="workspace"/> heard of changes. Whatever they were, only ripgrep can say what they come
    /// to, so it's asked once they have settled, if Quick Open is open; otherwise as it next opens.
    /// </summary>
    public void NoteChanges(IWorkspace workspace) {
        ArgumentNullException.ThrowIfNull(workspace);

        // Not started again by each batch, or changes that never end would put it off for ever.
        if (isInUse && !settleTimer.IsRunning && ReferenceEquals(workspace, Workspace)) {
            settleTimer.Start(SettleDelay);
        }
    }

    /// <summary>The settings changed: when the excludes did, no file they hide may be listed from now on.</summary>
    public void ApplyExcludes() {
        if (excludes is not null && !excludes.SequenceEqual(readExcludes(), StringComparer.Ordinal)) {
            StartOver();
        }
    }

    /// <summary>Stops a listing under way, as the window closes.</summary>
    public void Dispose() {
        Stop();
        isInUse = false;
        settleTimer.Dispose();
    }

    private void OnSettled(object? sender, EventArgs e) => ListAgain();

    /// <summary>Empties the list, and fills it again if it's in use.</summary>
    private void StartOver() {
        Stop();
        settleTimer.Stop();
        Files = [];
        Error = null;
        excludes = null;
        isWhole = false;
        if (isInUse) {
            ListAgain();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Stop() {
        running?.Cancel();
        running = null;
    }

    /// <summary>Lists the files, or has the listing under way followed by another: it may have passed what changed since.</summary>
    private void ListAgain() {
        if (running is not null) {
            isOutdated = true;
        } else if (Workspace is { } workspace) {
            ListInBackground(workspace);
        }
    }

    /// <remarks>Not a task nobody waits for: what it throws is reported as any event handler's.</remarks>
    private async void ListInBackground(IWorkspace workspace) {
        using CancellationTokenSource source = new();
        running = source;
        isOutdated = false;
        // A copy: the settings may change meanwhile.
        string[] hidden = [.. readExcludes()];
        excludes = hidden;
        var before = isWhole ? Files : null;
        try {
            var found = await Task.Run(() => ListAsync(workspace, hidden, before, source), source.Token);
            source.Token.ThrowIfCancellationRequested();
            Files = found;
            isWhole = true;
            Error = null;
        } catch (Exception) when (source.IsCancellationRequested) {
            // Whoever stopped it left the list as it must be.
            return;
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to list the files of {Folder}", workspace.Root);
            Error = error.Error;
        } finally {
            if (ReferenceEquals(running, source)) {
                running = null;
            }
        }

        if (isOutdated && isInUse) {
            ListAgain();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Lists the files, off the GUI thread, in the order of their paths; <paramref name="before"/> itself when they're the
    /// same. With no list before, those found so far are shown meanwhile.
    /// </summary>
    private async Task<IReadOnlyList<FilterListItem>> ListAsync(
        IWorkspace workspace,
        IReadOnlyList<string> hidden,
        IReadOnlyList<FilterListItem>? before,
        CancellationTokenSource source
    ) {
        List<FilterListItem> found = [];
        long? shown = null;
        await foreach (var batch in workspace.ListFilesAsync(hidden, source.Token).ConfigureAwait(false)) {
            found.AddRange(batch.Select(path => ItemOf(workspace, path)));
            if (before is null && (shown is not { } last || Stopwatch.GetElapsedTime(last) >= ShowInterval)) {
                shown = Stopwatch.GetTimestamp();
                ShowSoFar([.. found], source);
            }
        }

        var comparer = StringComparer.FromComparison(workspace.PathComparison);
        found.Sort((first, second) => comparer.Compare(first.SearchedText, second.SearchedText));
        return before is not null && before.SequenceEqual(found) ? before : found;
    }

    /// <summary>Has the GUI thread show <paramref name="found"/>, unless the listing has ended by its turn.</summary>
    private void ShowSoFar(IReadOnlyList<FilterListItem> found, CancellationTokenSource source) => Application.TryPost(() => {
        if (ReferenceEquals(running, source)) {
            Files = found;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    });
}
