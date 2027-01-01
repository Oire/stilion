using System.Globalization;
using System.Runtime.CompilerServices;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Utils;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Workspaces;

/// <summary>
/// A folder on this machine, on Windows or, for the Agent (Phase 5), on Linux. Paths are the
/// platform's own full paths.
/// </summary>
public sealed class LocalWorkspace: IWorkspace {
    /// <summary>
    /// The waits a write makes on Windows, in order, while another process holds the file or its
    /// temporary file for a moment (an antivirus scanner, the search indexer, a backup or sync
    /// tool): growing, a second in all, shared by all of a write's steps. A save by hand waits as
    /// long for a file it can't read before it asks whether to write over it.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> HeldFileRetryDelays = [
        TimeSpan.FromMilliseconds(20),
        TimeSpan.FromMilliseconds(40),
        TimeSpan.FromMilliseconds(80),
        TimeSpan.FromMilliseconds(160),
        TimeSpan.FromMilliseconds(300),
        TimeSpan.FromMilliseconds(400),
    ];

    /// <summary>How many bytes are read at a time for whoever is told of the progress: 1 MB, a moment even over a network.</summary>
    private const int ReadBlockLength = 1024 * 1024;

    private static readonly StringComparison LocalPathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private readonly IRecycleBin? recycleBin;
    private readonly Func<string, Stream> openTemporaryFile;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private readonly RipgrepLocator ripgrep;
    private readonly Action<string> onProblem;

    /// <summary>Opens <paramref name="root"/> as a workspace.</summary>
    /// <param name="root">The folder; made a full path. It isn't checked to be there.</param>
    /// <param name="recycleBin">
    /// The Recycle Bin <see cref="DeleteMode.RecycleBin"/> goes through; null for none, and then
    /// <see cref="DeleteMode.RecycleBin"/> is refused.
    /// </param>
    /// <param name="ripgrep">
    /// Finds the ripgrep that searches and lists the files; null for one that knows no downloaded copy.
    /// </param>
    /// <param name="onProblem">
    /// Told, for the log, of what a search or a list went on without, such as a file that couldn't be
    /// read; null to tell nobody. It may be called on any thread.
    /// </param>
    public LocalWorkspace(
        string root,
        IRecycleBin? recycleBin = null,
        RipgrepLocator? ripgrep = null,
        Action<string>? onProblem = null
    )
        : this(root, recycleBin, OpenTemporaryFile, delay: null, ripgrep, onProblem) { }

    /// <summary>
    /// Opens <paramref name="root"/> as a workspace whose writes go through the stream
    /// <paramref name="openTemporaryFile"/> opens for the temporary file's path, so tests can make
    /// a write fail partway, and wait through <paramref name="delay"/> before trying a held file
    /// again, so tests needn't wait.
    /// </summary>
    internal LocalWorkspace(
        string root,
        IRecycleBin? recycleBin,
        Func<string, Stream> openTemporaryFile,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        RipgrepLocator? ripgrep = null,
        Action<string>? onProblem = null
    ) {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(openTemporaryFile);

        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var name = Path.GetFileName(Root);
        DisplayName = name.Length > 0 ? name : Root;
        this.recycleBin = recycleBin;
        this.openTemporaryFile = openTemporaryFile;
        this.delay = delay ?? Task.Delay;
        this.ripgrep = ripgrep ?? new RipgrepLocator();
        this.onProblem = onProblem ?? (static _ => { });
    }

    /// <inheritdoc/>
    public WorkspaceKind Kind => WorkspaceKind.Local;

    /// <summary>Letter case ignored on Windows and macOS, counted elsewhere.</summary>
    public StringComparison PathComparison => LocalPathComparison;

    /// <inheritdoc/>
    public string DisplayName { get; }

    /// <inheritdoc/>
    public string Root { get; }

    /// <inheritdoc/>
    public string Combine(string folder, string name) {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(name);
        return Path.Join(folder, name);
    }

    /// <inheritdoc/>
    public string? GetParent(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));
    }

    /// <inheritdoc/>
    public string GetName(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return name.Length > 0 ? name : path;
    }

    /// <inheritdoc/>
    public string GetRelativePath(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Path.GetRelativePath(Root, path);
    }

    /// <inheritdoc/>
    public bool IsUnder(string path, string folder) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (fullPath.Length <= fullFolder.Length || !fullPath.StartsWith(fullFolder, PathComparison)) {
            return false;
        }

        // A root ("C:\", "/") ends in its separator; any other folder is followed by one.
        return Path.EndsInDirectorySeparator(fullFolder) || fullPath[fullFolder.Length] == Path.DirectorySeparatorChar;
    }

    /// <inheritdoc/>
    public async Task<byte[]> ReadFileAsync(
        string path,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null
    ) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        try {
            // Windows says "access denied" for a folder read as a file.
            ThrowIfFolder(path);
            return progress is null
                ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false)
                : await ReadInBlocksAsync(path, progress, cancellationToken).ConfigureAwait(false);
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw Translate(path, exception);
        }
    }

    /// <summary>
    /// Reads the file a block at a time (<see cref="ReadBlockLength"/>), telling <paramref name="progress"/> after each. A
    /// file that grows or shrinks meanwhile gives what it held as its end was reached.
    /// </summary>
    private static async Task<byte[]> ReadInBlocksAsync(
        string path,
        IProgress<long> progress,
        CancellationToken cancellationToken
    ) {
        FileStream stream = new(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            // Read straight into the result.
            bufferSize: 0,
            FileOptions.Asynchronous | FileOptions.SequentialScan
        );
        await using (stream.ConfigureAwait(false)) {
            if (stream.Length > Array.MaxLength) {
                throw new IOException($"{path} is too large to be read whole.");
            }

            var content = GC.AllocateUninitializedArray<byte>((int)stream.Length);
            var length = 0;
            // Whether the file goes on past what it held when it was opened.
            var beyond = new byte[1];
            while (true) {
                var isFull = length == content.Length;
                var block = isFull ? beyond : content.AsMemory(length, Math.Min(ReadBlockLength, content.Length - length));
                var read = await stream.ReadAsync(block, cancellationToken).ConfigureAwait(false);
                if (read == 0) {
                    break;
                }

                if (isFull) {
                    Array.Resize(ref content, (int)Math.Min(Math.Max(content.Length * 2L, ReadBlockLength), Array.MaxLength));
                    content[length] = beyond[0];
                }

                length += read;
                progress.Report(length);
            }

            if (length < content.Length) {
                Array.Resize(ref content, length);
            }

            return content;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// On Windows, a step another process holds the file or the temporary file against for a
    /// moment (a sharing or lock violation, or access denied to a file that isn't read-only) is
    /// tried again after each of <see cref="HeldFileRetryDelays"/>, about a second in all; no other
    /// error is. On Linux nothing is tried again: a rename never meets a sharing violation there.
    /// A failure's message names the step, the HRESULT and the waits made, for the log.
    /// </remarks>
    public async Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        RetryBudget retries = new(HeldFileRetryDelays, delay);
        var step = "finding the file it goes to";
        string target;
        bool exists;
        string temporary;
        try {
            target = ResolveFinalTarget(path);
            ThrowIfFolder(target);
            exists = File.Exists(target);
            if (exists) {
                step = "opening it to check it may be written";
                await RetryWhileHeldAsync(() => ThrowIfNotWritable(target), IsHeld, retries, cancellationToken)
                    .ConfigureAwait(false);
            }

            step = "finding the folder it goes in";
            var folder = Path.GetDirectoryName(target);
            if (folder is null || (!Directory.Exists(folder) && PathPresence.IsMissing(folder))) {
                throw new WorkspaceException(
                    WorkspaceError.NotFound,
                    path,
                    $"Writing {path}: the folder it goes in isn't there."
                );
            }

            temporary = Path.Join(folder, TemporaryFileName.Create());
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw DescribeWriteFailure(path, step, exception, retries);
        }

        try {
            step = "writing the temporary file";
            var stream = openTemporaryFile(temporary);
            await using (stream.ConfigureAwait(false)) {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                if (stream is FileStream file) {
                    // On the disk before the rename, so a crash leaves the old content or the new.
                    file.Flush(flushToDisk: true);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (OperatingSystem.IsWindows()) {
                step = exists ? "replacing it with the temporary file" : "renaming the temporary file to it";
                await RetryWhileHeldAsync(
                    () => MoveIntoPlaceOnWindows(temporary, target, exists),
                    exception => IsHeldWhileMoving(exception, target),
                    retries,
                    cancellationToken
                ).ConfigureAwait(false);
            } else if (!exists) {
                // Linux tries nothing again: a rename there never meets a sharing violation, since
                // nothing holds a name against it, and an open file goes on under its old inode.
                step = "renaming the temporary file to it";
                File.Move(temporary, target);
            } else {
                step = "giving the temporary file its mode";
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
                step = "renaming the temporary file over it";
                File.Move(temporary, target, overwrite: true);
            }
        } catch (Exception exception) {
            DeleteQuietly(temporary);
            if (IsFileSystemFailure(exception)) {
                throw DescribeWriteFailure(path, step, exception, retries);
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return RunAsync(
            path,
            () => {
                FileSystemInfo Find() => Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);

                var entry = Find();
                if (!entry.Exists && entry.LinkTarget is null) {
                    // What can't be looked at throws: it isn't nothing.
                    if (PathPresence.IsMissing(path)) {
                        return null;
                    }

                    // It came meanwhile.
                    entry = Find();
                }

                var (kind, size, lastWriteTime) = Describe(entry);
                return new WorkspaceFileInfo(path, kind, size, lastWriteTime);
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<WorkspaceEntry>> ListAsync(string folder, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        return RunAsync<IReadOnlyList<WorkspaceEntry>>(
            folder,
            () => {
                ThrowIfNotFolder(folder, "Listing");

                // Hidden and system files too: the explorer hides what the user's exclude settings
                // and .gitignore say, not what Windows' attributes do. A folder the user may not
                // read says so rather than listing as empty.
                EnumerationOptions options = new() {
                    AttributesToSkip = FileAttributes.None,
                    IgnoreInaccessible = false,
                    RecurseSubdirectories = false,
                    ReturnSpecialDirectories = false,
                };

                List<WorkspaceEntry> entries = [];
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options)) {
                    cancellationToken.ThrowIfCancellationRequested();
                    // A save's own: the watch, which never tells of it, wouldn't say that it's gone.
                    if (entry is FileInfo && TemporaryFileName.IsAt(entry.Name)) {
                        continue;
                    }

                    var (kind, size, lastWriteTime) = Describe(entry);
                    entries.Add(new WorkspaceEntry(entry.Name, entry.FullName, kind, size, lastWriteTime));
                }

                return entries;
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public Task CreateFileAsync(string path, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return RunAsync(
            path,
            () => {
                ThrowIfTaken(path, "Creating");
                ThrowIfParentMissing(path, "Creating");
                try {
                    using FileStream created = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                } catch (IOException exception) when (Exists(path)) {
                    throw new WorkspaceException(
                        WorkspaceError.AlreadyExists,
                        path,
                        $"Creating {path}: something with its name is already there.",
                        exception
                    );
                }

                return true;
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return RunAsync(
            path,
            () => {
                ThrowIfTaken(path, "Creating");
                ThrowIfParentMissing(path, "Creating");
                Directory.CreateDirectory(path);
                return true;
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    /// <remarks>
    /// On Windows, an item another process holds for a moment is tried again as a write is, after each of
    /// <see cref="HeldFileRetryDelays"/>: a folder can't be renamed while any file in it is open, be it by an antivirus
    /// scanner that reads the one just saved there, or by Stilion itself.
    /// </remarks>
    public async Task RenameAsync(string path, string newPath, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(newPath);

        RetryBudget retries = new(HeldFileRetryDelays, delay);
        while (true) {
            try {
                await RunAsync(path, () => Rename(path, newPath), cancellationToken).ConfigureAwait(false);
                return;
            } catch (WorkspaceException error) when (retries.CanWait && IsHeldAgainstRenaming(error)) {
                // Waited for below.
            }

            await retries.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public Task DeleteAsync(string path, DeleteMode mode, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return mode switch {
            DeleteMode.Permanent => RunAsync(path, () => DeletePermanently(path), cancellationToken),
            DeleteMode.RecycleBin => RecycleAsync(path, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a delete mode."),
        };
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Batches close 100 ms after the last change heard, or a second after the first while changes
    /// keep coming. On Linux, inotify's per-user limit on watches can stop the watch from starting
    /// (<see cref="WorkspaceError.Other"/>), or from covering a folder made later, which then reports
    /// a rescan.
    /// </remarks>
    public IWorkspaceWatch Watch(string folder, bool includeSubfolders) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        try {
            var fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            ThrowIfNotFolder(folder, "Watching");
            return new LocalWorkspaceWatch(fullFolder, includeSubfolders);
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw Translate(folder, exception);
        }
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<SearchBatch> SearchAsync(
        SearchQuery query,
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrEmpty(query.Text);
        ArgumentNullException.ThrowIfNull(excludes);

        return RunRipgrepAsync(
            "Searching",
            (searcher, token) => searcher.SearchAsync(Root, query, excludes, token),
            IsFileSystemFailure,
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<IReadOnlyList<string>> ListFilesAsync(
        IReadOnlyList<string> excludes,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(excludes);

        return RunRipgrepAsync(
            "Listing the files of",
            (searcher, token) => searcher.ListFilesAsync(Root, excludes, token),
            // The user asked for no pattern here, so there's nothing of theirs to correct.
            static exception => exception is SearchException || IsFileSystemFailure(exception),
            cancellationToken
        );
    }

    /// <summary>
    /// Nothing to release: a local workspace holds nothing open between operations, and each watch
    /// is disposed by whoever started it.
    /// </summary>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Opens the temporary file a write goes through, unless a test opens it another way.</summary>
    internal static FileStream OpenTemporaryFile(string path) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);

    /// <summary>
    /// Runs <paramref name="step"/>, and again after each wait <paramref name="retries"/> has left
    /// while it fails as <paramref name="isHeld"/> says a held file does; the last failure is thrown.
    /// </summary>
    private static async Task RetryWhileHeldAsync(
        Action step,
        Func<Exception, bool> isHeld,
        RetryBudget retries,
        CancellationToken cancellationToken
    ) {
        while (true) {
            try {
                step();
                return;
            } catch (Exception exception) when (retries.CanWait && isHeld(exception)) {
                // Waited for below: a catch block may await, but the exception isn't needed there.
            }

            await retries.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether <paramref name="exception"/> says another process holds the file for now: a sharing
    /// or lock violation on Windows. Linux never gives these numbers.
    /// </summary>
    private static bool IsHeld(Exception exception) =>
        OperatingSystem.IsWindows()
        && exception is IOException { HResult: HResult.SharingViolation or HResult.LockViolation };

    /// <summary>Renames the item at <paramref name="path"/>, once.</summary>
    private static bool Rename(string path, string newPath) {
        if (!Exists(path)) {
            throw new WorkspaceException(WorkspaceError.NotFound, path, $"Renaming {path}: it isn't there.");
        }

        var isSameItem = String.Equals(
            Path.GetFullPath(path),
            Path.GetFullPath(newPath),
            LocalPathComparison
        );
        if (!isSameItem) {
            ThrowIfTaken(newPath, "Renaming to");
        }

        ThrowIfParentMissing(newPath, "Renaming to");
        // A link moves as itself, as a folder when it is a folder's: on Windows, as Windows
        // made it, even with its target gone; on Linux, as its target is.
        var isFolder = OperatingSystem.IsWindows() && IsLink(path)
            ? IsFolderLink(path)
            : Directory.Exists(path);
        if (isFolder) {
            Directory.Move(path, newPath);
        } else {
            File.Move(path, newPath, overwrite: false);
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="error"/> may say that another process holds the item renamed for now: a sharing or lock
    /// violation, or, for a folder, access denied, which is all Windows says of an open file in it.
    /// </summary>
    private static bool IsHeldAgainstRenaming(WorkspaceException error) =>
        error.InnerException is { } reason
        && (IsHeld(reason) || (OperatingSystem.IsWindows() && reason is IOException { HResult: HResult.AccessDenied }));

    /// <summary>
    /// Whether moving the temporary file to <paramref name="target"/> failed with
    /// <paramref name="exception"/> because another process holds one of the two for now: a sharing
    /// or lock violation; <c>ReplaceFile</c> unable to move one of them; or access denied while the
    /// target isn't read-only (an open the probe before the write didn't meet). A file the user may
    /// not write was refused by that probe already.
    /// </summary>
    private static bool IsHeldWhileMoving(Exception exception, string target) =>
        exception switch {
            IOException {
                HResult: HResult.UnableToRemoveReplaced
                or HResult.UnableToMoveReplacement
                or HResult.UnableToMoveReplacement2,
            } => true,
            UnauthorizedAccessException => !IsReadOnly(target),
            _ => IsHeld(exception),
        };

    private static bool IsReadOnly(string path) {
        try {
            return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) == FileAttributes.ReadOnly;
        } catch (IOException) {
            return false;
        } catch (UnauthorizedAccessException) {
            return false;
        }
    }

    /// <summary>
    /// Puts <paramref name="temporary"/> in <paramref name="target"/>'s place on Windows: over it,
    /// when it was there (<paramref name="existed"/>) and still is, or as a new file otherwise;
    /// <c>ReplaceFile</c> failing with <c>ERROR_UNABLE_TO_MOVE_REPLACEMENT_2</c> leaves the target
    /// under another name, and the next try then renames the temporary file to it.
    /// </summary>
    private static void MoveIntoPlaceOnWindows(string temporary, string target, bool existed) {
        if (existed && File.Exists(target)) {
            // ReplaceFile keeps the original's attributes, security descriptor and creation
            // time; metadata a file system can't merge (FAT, some shares) doesn't fail the save.
            File.Replace(temporary, target, destinationBackupFileName: null, ignoreMetadataErrors: true);
        } else {
            File.Move(temporary, target);
        }
    }

    /// <summary>
    /// The <see cref="WorkspaceException"/> a write to <paramref name="path"/> fails with, after
    /// <paramref name="exception"/> at <paramref name="step"/>: its <see cref="WorkspaceError"/>
    /// as <see cref="Translate"/> gives it, and a message for the log naming the step, the HRESULT
    /// and the waits made. A <see cref="WorkspaceException"/> says what happened already.
    /// </summary>
    private static WorkspaceException DescribeWriteFailure(
        string path,
        string step,
        Exception exception,
        RetryBudget retries
    ) {
        if (exception is WorkspaceException workspace) {
            return workspace;
        }

        var waits = retries.Retries == 0
            ? ""
            : String.Create(
                CultureInfo.InvariantCulture,
                $", tried {retries.Retries + 1} times over {retries.Waited.TotalMilliseconds:0} ms"
            );
        var message = String.Create(
            CultureInfo.InvariantCulture,
            $"Writing {path}: {step} failed with HRESULT 0x{exception.HResult:X8}{waits}: {exception.Message}"
        );
        return new WorkspaceException(Translate(path, exception).Error, path, message, exception);
    }

    private static Task<T> RunAsync<T>(string path, Func<T> work, CancellationToken cancellationToken) =>
        Task.Run(
            () => {
                try {
                    return work();
                } catch (Exception exception) when (IsFileSystemFailure(exception)) {
                    throw Translate(path, exception);
                }
            },
            cancellationToken
        );

    /// <summary>
    /// Finds ripgrep and gives what <paramref name="run"/> does with it in the workspace's folder. An
    /// exception <paramref name="isFailure"/> takes becomes a <see cref="WorkspaceException"/>.
    /// </summary>
    private async IAsyncEnumerable<T> RunRipgrepAsync<T>(
        string doing,
        Func<RipgrepSearcher, CancellationToken, IAsyncEnumerable<T>> run,
        Func<Exception, bool> isFailure,
        [EnumeratorCancellation] CancellationToken cancellationToken
    ) {
        var path = await RunAsync(Root, () => FindRipgrep(doing), cancellationToken).ConfigureAwait(false);
        RipgrepSearcher searcher = new(path, PathComparison == StringComparison.OrdinalIgnoreCase, onProblem);
        var results = run(searcher, cancellationToken).GetAsyncEnumerator(cancellationToken);
        await using (results.ConfigureAwait(false)) {
            while (true) {
                try {
                    if (!await results.MoveNextAsync().ConfigureAwait(false)) {
                        yield break;
                    }
                } catch (Exception exception) when (isFailure(exception)) {
                    // Gone since it was looked at: that is why, whatever ripgrep says.
                    ThrowIfNotFolder(Root, doing);
                    throw Translate(Root, exception);
                }

                yield return results.Current;
            }
        }
    }

    /// <summary>
    /// ripgrep's full path, looked for at each search, as it may have been downloaded since the last.
    /// The workspace's folder is looked at first: ripgrep finds nothing in one it can't read, without
    /// saying more than for a file.
    /// </summary>
    private string FindRipgrep(string doing) {
        ThrowIfNotFolder(Root, doing);
        using (var entries = Directory.EnumerateFileSystemEntries(Root).GetEnumerator()) {
            entries.MoveNext();
        }

        var location = ripgrep.Locate();
        return location.Path ?? throw new WorkspaceException(
            WorkspaceError.ToolMissing,
            Root,
            $"{doing} {Root}: ripgrep wasn't found. Looked at: {String.Join(", ", location.LookedAt)}"
        );
    }

    private async Task RecycleAsync(string path, CancellationToken cancellationToken) {
        if (recycleBin is null) {
            throw new WorkspaceException(
                WorkspaceError.Other,
                path,
                $"Deleting {path} to the Recycle Bin: this workspace has none."
            );
        }

        var exists = await RunAsync(path, () => Exists(path), cancellationToken).ConfigureAwait(false);
        if (!exists) {
            throw new WorkspaceException(WorkspaceError.NotFound, path, $"Deleting {path}: it isn't there.");
        }

        try {
            await recycleBin.RecycleAsync(path, cancellationToken).ConfigureAwait(false);
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw Translate(path, exception);
        }
    }

    private static bool DeletePermanently(string path) {
        if (IsLink(path)) {
            // The link goes, never what it points to.
            if (OperatingSystem.IsWindows() && IsFolderLink(path)) {
                Directory.Delete(path, recursive: false);
            } else {
                File.Delete(path);
            }
        } else if (Directory.Exists(path)) {
            Directory.Delete(path, recursive: true);
        } else if (File.Exists(path)) {
            File.Delete(path);
        } else {
            throw new WorkspaceException(WorkspaceError.NotFound, path, $"Deleting {path}: it isn't there.");
        }

        return true;
    }

    /// <summary>The kind, size and last write time of an entry, following a link to its target.</summary>
    private static (WorkspaceEntryKind Kind, long Size, DateTimeOffset LastWriteTime) Describe(FileSystemInfo entry) {
        if (entry.LinkTarget is null) {
            return entry is FileInfo file
                ? (WorkspaceEntryKind.File, file.Length, LastWriteTimeOf(file))
                : (WorkspaceEntryKind.Folder, 0, LastWriteTimeOf(entry));
        }

        FileSystemInfo? target;
        try {
            target = entry.ResolveLinkTarget(returnFinalTarget: true);
        } catch (IOException) {
            // A loop of links, or one too deep to follow: described as the link itself.
            target = null;
        }

        var shown = target is { Exists: true } ? target : entry;
        if (entry is DirectoryInfo || Directory.Exists(entry.FullName)) {
            return (WorkspaceEntryKind.SymlinkToFolder, 0, LastWriteTimeOf(shown));
        }

        var size = target is FileInfo { Exists: true } linked ? linked.Length : 0;
        return (WorkspaceEntryKind.SymlinkToFile, size, LastWriteTimeOf(shown));
    }

    private static DateTimeOffset LastWriteTimeOf(FileSystemInfo entry) =>
        new(DateTime.SpecifyKind(entry.LastWriteTimeUtc, DateTimeKind.Utc));

    /// <summary>The file a write to <paramref name="path"/> goes to: a symbolic link's final target.</summary>
    private static string ResolveFinalTarget(string path) {
        FileInfo file = new(path);
        if (file.LinkTarget is null) {
            return path;
        }

        return file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
    }

    /// <summary>Whether something is at <paramref name="path"/>; throws when that can't be told.</summary>
    private static bool Exists(string path) =>
        File.Exists(path) || Directory.Exists(path) || IsLink(path) || !PathPresence.IsMissing(path);

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    /// <summary>Whether <paramref name="path"/> is a link Windows made as a folder's.</summary>
    private static bool IsFolderLink(string path) =>
        (File.GetAttributes(path) & FileAttributes.Directory) == FileAttributes.Directory;

    private static void ThrowIfFolder(string path) {
        if (Directory.Exists(path)) {
            throw new WorkspaceException(WorkspaceError.Other, path, $"{path} is a folder, not a file.");
        }
    }

    private static void ThrowIfNotFolder(string folder, string doing) {
        if (!Directory.Exists(folder)) {
            throw File.Exists(folder) || !PathPresence.IsMissing(folder)
                ? new WorkspaceException(WorkspaceError.Other, folder, $"{doing} {folder}: it is a file.")
                : new WorkspaceException(WorkspaceError.NotFound, folder, $"{doing} {folder}: it isn't there.");
        }
    }

    /// <summary>
    /// Opens the file for writing and closes it at once, changing nothing: a read-only file, or one
    /// the user may not write, fails here on Windows and on Linux alike. A rename over it would
    /// succeed on Linux wherever the folder may be written.
    /// </summary>
    private static void ThrowIfNotWritable(string path) {
        using FileStream probe = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
    }

    private static void ThrowIfTaken(string path, string doing) {
        if (Exists(path)) {
            throw new WorkspaceException(
                WorkspaceError.AlreadyExists,
                path,
                $"{doing} {path}: something with its name is already there."
            );
        }
    }

    private static void ThrowIfParentMissing(string path, string doing) {
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
        if (parent is not null && !Directory.Exists(parent) && PathPresence.IsMissing(parent)) {
            throw new WorkspaceException(
                WorkspaceError.NotFound,
                path,
                $"{doing} {path}: the folder it goes in isn't there."
            );
        }
    }

    private static void DeleteQuietly(string path) {
        try {
            File.Delete(path);
        } catch (IOException) {
            // Left behind; its name says what it is.
        } catch (UnauthorizedAccessException) {
            // As above.
        }
    }

    private static bool IsFileSystemFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or WorkspaceException;

    private static WorkspaceException Translate(string path, Exception exception) =>
        exception switch {
            WorkspaceException workspace => workspace,
            FileNotFoundException or DirectoryNotFoundException => new WorkspaceException(
                WorkspaceError.NotFound,
                path,
                exception.Message,
                exception
            ),
            UnauthorizedAccessException => new WorkspaceException(
                WorkspaceError.AccessDenied,
                path,
                exception.Message,
                exception
            ),
            IOException { HResult: HResult.FileExists or HResult.AlreadyExists } => new WorkspaceException(
                WorkspaceError.AlreadyExists,
                path,
                exception.Message,
                exception
            ),
            // Left after a write's waits, or met at once by a read, rename or delete: another program
            // holds the file, or ReplaceFile couldn't move it or its replacement for that reason.
            IOException {
                HResult: HResult.SharingViolation
                or HResult.LockViolation
                or HResult.UnableToRemoveReplaced
                or HResult.UnableToMoveReplacement
                or HResult.UnableToMoveReplacement2,
            } => new WorkspaceException(WorkspaceError.InUse, path, exception.Message, exception),
            _ => new WorkspaceException(WorkspaceError.Other, path, exception.Message, exception),
        };
}
