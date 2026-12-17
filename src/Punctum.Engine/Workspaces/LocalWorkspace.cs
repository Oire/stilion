using System.Security.Cryptography;

namespace Oire.Punctum.Engine.Workspaces;

/// <summary>
/// A folder on this machine, on Windows or, for the Agent (Phase 4), on Linux. Paths are the
/// platform's own full paths.
/// </summary>
public sealed class LocalWorkspace: IWorkspace {
    /// <summary>
    /// <c>ERROR_FILE_EXISTS</c> (<c>winerror.h</c>) as the <see cref="Exception.HResult"/> of an
    /// <see cref="IOException"/>: creating a file that is there.
    /// </summary>
    private const int FileExistsHResult = unchecked((int)0x80070050);

    /// <summary>
    /// <c>ERROR_ALREADY_EXISTS</c> (<c>winerror.h</c>) as the <see cref="Exception.HResult"/> of an
    /// <see cref="IOException"/>: creating a folder, or moving to a name, that is there.
    /// </summary>
    private const int AlreadyExistsHResult = unchecked((int)0x800700B7);

    /// <summary>How the temporary file a write goes through begins, so it can be told apart.</summary>
    private const string TemporaryFilePrefix = ".punctum-";

    /// <summary>How the temporary file a write goes through ends.</summary>
    private const string TemporaryFileExtension = ".tmp";

    /// <summary>How many random bytes name a temporary file, in hexadecimal.</summary>
    private const int TemporaryFileRandomBytes = 8;

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private readonly IRecycleBin? recycleBin;
    private readonly Func<string, Stream> openTemporaryFile;

    /// <summary>Opens <paramref name="root"/> as a workspace.</summary>
    /// <param name="root">The folder; made a full path. It isn't checked to be there.</param>
    /// <param name="recycleBin">
    /// The Recycle Bin <see cref="DeleteMode.RecycleBin"/> goes through; null for none, and then
    /// <see cref="DeleteMode.RecycleBin"/> is refused.
    /// </param>
    public LocalWorkspace(string root, IRecycleBin? recycleBin = null)
        : this(root, recycleBin, OpenTemporaryFile) { }

    /// <summary>
    /// Opens <paramref name="root"/> as a workspace whose writes go through the stream
    /// <paramref name="openTemporaryFile"/> opens for the temporary file's path, so tests can make
    /// a write fail partway.
    /// </summary>
    internal LocalWorkspace(string root, IRecycleBin? recycleBin, Func<string, Stream> openTemporaryFile) {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(openTemporaryFile);

        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var name = Path.GetFileName(Root);
        DisplayName = name.Length > 0 ? name : Root;
        this.recycleBin = recycleBin;
        this.openTemporaryFile = openTemporaryFile;
    }

    /// <inheritdoc/>
    public WorkspaceKind Kind => WorkspaceKind.Local;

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
    public async Task<byte[]> ReadFileAsync(string path, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        try {
            // Windows says "access denied" for a folder read as a file.
            ThrowIfFolder(path);
            return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw Translate(path, exception);
        }
    }

    /// <inheritdoc/>
    public async Task WriteFileAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        string target;
        bool exists;
        string temporary;
        try {
            target = ResolveFinalTarget(path);
            ThrowIfFolder(target);
            exists = File.Exists(target);
            if (exists) {
                ThrowIfNotWritable(target);
            }

            var folder = Path.GetDirectoryName(target);
            if (folder is null || !Directory.Exists(folder)) {
                throw new WorkspaceException(
                    WorkspaceError.NotFound,
                    path,
                    $"Writing {path}: the folder it goes in isn't there."
                );
            }

            temporary = Path.Join(
                folder,
                TemporaryFilePrefix
                    + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TemporaryFileRandomBytes))
                    + TemporaryFileExtension
            );
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw Translate(path, exception);
        }

        try {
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
            if (!exists) {
                File.Move(temporary, target);
            } else if (OperatingSystem.IsWindows()) {
                // ReplaceFile keeps the original's attributes, security descriptor and creation
                // time; metadata a file system can't merge (FAT, some shares) doesn't fail the save.
                File.Replace(temporary, target, destinationBackupFileName: null, ignoreMetadataErrors: true);
            } else {
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
                File.Move(temporary, target, overwrite: true);
            }
        } catch (Exception exception) {
            DeleteQuietly(temporary);
            if (IsFileSystemFailure(exception)) {
                throw Translate(path, exception);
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
                FileSystemInfo entry = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
                if (!entry.Exists && entry.LinkTarget is null) {
                    return null;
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
                DirectoryInfo directory = new(folder);
                if (!directory.Exists) {
                    throw File.Exists(folder)
                        ? new WorkspaceException(WorkspaceError.Other, folder, $"Listing {folder}: it is a file.")
                        : new WorkspaceException(WorkspaceError.NotFound, folder, $"Listing {folder}: it isn't there.");
                }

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
                foreach (var entry in directory.EnumerateFileSystemInfos("*", options)) {
                    cancellationToken.ThrowIfCancellationRequested();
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
    public Task RenameAsync(string path, string newPath, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(newPath);

        return RunAsync(
            path,
            () => {
                if (!Exists(path)) {
                    throw new WorkspaceException(WorkspaceError.NotFound, path, $"Renaming {path}: it isn't there.");
                }

                var isSameItem = String.Equals(
                    Path.GetFullPath(path),
                    Path.GetFullPath(newPath),
                    PathComparison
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
            },
            cancellationToken
        );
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
    public IWorkspaceWatch Watch(string folder) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        try {
            var fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (!Directory.Exists(fullFolder)) {
                throw File.Exists(fullFolder)
                    ? new WorkspaceException(WorkspaceError.Other, folder, $"Watching {folder}: it is a file.")
                    : new WorkspaceException(WorkspaceError.NotFound, folder, $"Watching {folder}: it isn't there.");
            }

            return new LocalWorkspaceWatch(fullFolder);
        } catch (Exception exception) when (IsFileSystemFailure(exception)) {
            throw Translate(folder, exception);
        }
    }

    /// <summary>
    /// Nothing to release: a local workspace holds nothing open between operations, and each watch
    /// is disposed by whoever started it.
    /// </summary>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static FileStream OpenTemporaryFile(string path) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);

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

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || IsLink(path);

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    /// <summary>Whether <paramref name="path"/> is a link Windows made as a folder's.</summary>
    private static bool IsFolderLink(string path) =>
        (File.GetAttributes(path) & FileAttributes.Directory) == FileAttributes.Directory;

    private static void ThrowIfFolder(string path) {
        if (Directory.Exists(path)) {
            throw new WorkspaceException(WorkspaceError.Other, path, $"{path} is a folder, not a file.");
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
        if (parent is not null && !Directory.Exists(parent)) {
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
            IOException { HResult: FileExistsHResult or AlreadyExistsHResult } => new WorkspaceException(
                WorkspaceError.AlreadyExists,
                path,
                exception.Message,
                exception
            ),
            _ => new WorkspaceException(WorkspaceError.Other, path, exception.Message, exception),
        };
}
