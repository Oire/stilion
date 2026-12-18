using Oire.Punctum.Engine.Workspaces;

namespace Oire.Punctum.Engine.Ignoring;

/// <summary>
/// What a workspace's explorer hides: what git ignores, and what the exclude settings exclude, each
/// matched as git matches (<see href="https://git-scm.com/docs/gitignore"/>), every file read through
/// the workspace.
/// </summary>
/// <remarks>
/// <para>
/// git's rules come from the <c>.gitignore</c> files of the workspace's folder and of every folder
/// above it up to the top of its git repository, from <c>.git/info/exclude</c> there, and from the
/// <c>.gitignore</c> of each folder inside it, read as the folder is listed
/// (<see cref="FilterAsync"/>). A file in a deeper folder overrides one higher up, and
/// <c>.git/info/exclude</c> comes below them all; within a file, the last pattern that matches
/// decides. Outside a repository, the workspace's own <c>.gitignore</c> files still count.
/// </para>
/// <para>
/// The exclude settings are patterns relative to the workspace's folder, such as <c>**/.git</c>:
/// what they exclude is hidden whatever <c>.gitignore</c> says, as VS Code's <c>files.exclude</c>.
/// </para>
/// <para>
/// A file or folder inside a folder that is hidden is hidden too, as git can't re-include a file
/// whose parent folder is excluded. Only folders inside the workspace's are tested so: the
/// workspace's folder itself is never hidden. A <c>.gitignore</c> that can't be read counts as
/// empty.
/// </para>
/// <para>
/// It isn't safe to use from several threads at once; the explorer uses it from the GUI thread.
/// </para>
/// </remarks>
public sealed class IgnoreRules {
    /// <summary>The name of the files git reads ignore patterns from, in each folder.</summary>
    public const string GitIgnoreFileName = ".gitignore";

    /// <summary>The name of the folder, or file, that marks the top of a git repository.</summary>
    public const string GitFolderName = ".git";

    private readonly IWorkspace workspace;
    private readonly StringComparer pathComparer;
    private readonly IgnoreFile excludes;

    /// <summary>Each folder's <c>.gitignore</c> read so far; null for a folder that has none.</summary>
    private readonly Dictionary<string, IgnoreFile?> gitIgnores;

    /// <summary>
    /// The folders above the workspace's whose <c>.gitignore</c> counts, from the nearest up to the top
    /// of the repository, each with the workspace's folder relative to it.
    /// </summary>
    private readonly List<(string Folder, string RootPath)> foldersAbove = [];

    private IgnoreFile? infoExclude;

    /// <summary>The workspace's folder relative to the top of the repository; empty outside one, or at its top.</summary>
    private string rootFromTop = String.Empty;

    private IgnoreRules(IWorkspace workspace, IEnumerable<string> excludePatterns, bool ignoreCase) {
        this.workspace = workspace;
        IgnoreCase = ignoreCase;
        pathComparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        gitIgnores = new Dictionary<string, IgnoreFile?>(pathComparer);
        excludes = new IgnoreFile(
            workspace.Root,
            [.. excludePatterns.Select(GitIgnoreParser.ParseLine).OfType<IgnorePattern>()]
        );
    }

    /// <summary>Whether letter case is ignored in matching, as git does where <c>core.ignoreCase</c> is set.</summary>
    public bool IgnoreCase { get; }

    /// <summary>
    /// The top of the git repository the workspace's folder is in, which has <c>.git</c>; null when
    /// it's in none.
    /// </summary>
    public string? RepositoryRoot { get; private set; }

    /// <summary>
    /// Reads the rules for <paramref name="workspace"/>: its folder's <c>.gitignore</c>, those of the
    /// folders above it up to the top of its repository, and that repository's
    /// <c>.git/info/exclude</c>. The folders inside it are read as they're listed (<see cref="FilterAsync"/>).
    /// </summary>
    /// <param name="workspace">The workspace, which every file is read through.</param>
    /// <param name="excludePatterns">The exclude settings, git patterns relative to the workspace's folder.</param>
    /// <param name="ignoreCase">
    /// Whether letter case is ignored, as git does on a file system that ignores it, such as Windows'.
    /// </param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<IgnoreRules> LoadAsync(
        IWorkspace workspace,
        IEnumerable<string> excludePatterns,
        bool ignoreCase,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(excludePatterns);

        IgnoreRules rules = new(workspace, excludePatterns, ignoreCase);
        await rules.FindRepositoryAsync(cancellationToken);
        foreach (var (folder, _) in rules.foldersAbove) {
            await rules.LoadFolderAsync(folder, cancellationToken);
        }

        await rules.LoadFolderAsync(workspace.Root, cancellationToken);
        return rules;
    }

    /// <summary>
    /// Reads <paramref name="folder"/>'s <c>.gitignore</c>, unless it was read already, and gives the
    /// entries of <paramref name="entries"/>, its listing, that aren't hidden, in their order.
    /// </summary>
    /// <param name="folder">The folder listed, in the workspace's path form, as the listing was asked for.</param>
    /// <param name="entries">What <see cref="IWorkspace.ListAsync"/> gave for it.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<WorkspaceEntry>> FilterAsync(
        string folder,
        IReadOnlyList<WorkspaceEntry> entries,
        CancellationToken cancellationToken
    ) {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(entries);

        if (!gitIgnores.ContainsKey(folder)) {
            var hasGitIgnore = entries.Any(entry =>
                entry.Kind is WorkspaceEntryKind.File or WorkspaceEntryKind.SymlinkToFile
                && pathComparer.Equals(entry.Name, GitIgnoreFileName)
            );
            gitIgnores[folder] = hasGitIgnore
                ? await ReadAsync(workspace.Combine(folder, GitIgnoreFileName), folder, cancellationToken)
                : null;
        }

        return [.. entries.Where(entry => !IsIgnored(entry.Path, IsFolder(entry.Kind)))];
    }

    /// <summary>Reads <paramref name="folder"/>'s <c>.gitignore</c>, unless it was read already.</summary>
    public async Task LoadFolderAsync(string folder, CancellationToken cancellationToken) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        if (!gitIgnores.ContainsKey(folder)) {
            gitIgnores[folder] = await ReadAsync(workspace.Combine(folder, GitIgnoreFileName), folder, cancellationToken);
        }
    }

    /// <summary>
    /// Whether <paramref name="path"/>, inside the workspace's folder, is hidden: excluded by the
    /// settings or ignored by git, itself or a folder it's in, below the workspace's folder. Only the
    /// <c>.gitignore</c> files read so far count. A path outside the workspace's folder, or the folder
    /// itself, isn't hidden.
    /// </summary>
    /// <param name="path">The path, in the workspace's own form.</param>
    /// <param name="isFolder">Whether it names a folder, or a link to one.</param>
    public bool IsIgnored(string path, bool isFolder) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        // From the path up to the workspace's folder: each folder's path and its name.
        List<(string Path, string Name)> chain = [];
        var current = path;
        while (!pathComparer.Equals(current, workspace.Root)) {
            chain.Add((current, workspace.GetName(current)));
            if (workspace.GetParent(current) is not { } parent || pathComparer.Equals(parent, current)) {
                return false;
            }

            current = parent;
        }

        chain.Reverse();
        for (var depth = 1; depth <= chain.Count; depth++) {
            var isLast = depth == chain.Count;
            if (IsMatched(chain, depth, isLast ? isFolder : true)) {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a <see cref="WorkspaceEntryKind"/> is a folder, or a link to one, for the patterns.</summary>
    public static bool IsFolder(WorkspaceEntryKind kind) => kind is WorkspaceEntryKind.Folder or WorkspaceEntryKind.SymlinkToFolder;

    /// <summary>
    /// Whether the path made of the first <paramref name="depth"/> parts of <paramref name="chain"/> is
    /// excluded by the settings or ignored by git, itself, leaving its folders aside.
    /// </summary>
    private bool IsMatched(List<(string Path, string Name)> chain, int depth, bool isFolder) {
        var fromRoot = String.Join('/', chain.Take(depth).Select(part => part.Name));
        if (LastMatch(excludes, fromRoot, isFolder) is { IsNegated: false }) {
            return true;
        }

        // The .gitignore files of its folders, the deepest first: the first that matches decides.
        for (var folderDepth = depth - 1; folderDepth >= 0; folderDepth--) {
            var folder = folderDepth == 0 ? workspace.Root : chain[folderDepth - 1].Path;
            if (gitIgnores.GetValueOrDefault(folder) is not { } file) {
                continue;
            }

            var relative = String.Join('/', chain.Skip(folderDepth).Take(depth - folderDepth).Select(part => part.Name));
            if (LastMatch(file, relative, isFolder) is { } decided) {
                return !decided.IsNegated;
            }
        }

        foreach (var (folder, rootPath) in foldersAbove) {
            if (gitIgnores.GetValueOrDefault(folder) is { } file
                && LastMatch(file, rootPath + "/" + fromRoot, isFolder) is { } decided) {
                return !decided.IsNegated;
            }
        }

        var fromTop = rootFromTop.Length == 0 ? fromRoot : rootFromTop + "/" + fromRoot;
        return infoExclude is { } exclude && LastMatch(exclude, fromTop, isFolder) is { IsNegated: false };
    }

    /// <summary>The last pattern of <paramref name="file"/> that matches <paramref name="relativePath"/>; null for none.</summary>
    private IgnorePattern? LastMatch(IgnoreFile file, string relativePath, bool isFolder) {
        for (var i = file.Patterns.Count - 1; i >= 0; i--) {
            if (file.Patterns[i].Matches(relativePath, isFolder, IgnoreCase)) {
                return file.Patterns[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the top of the repository: the nearest folder from the workspace's up that has
    /// <c>.git</c>, and reads its <c>.git/info/exclude</c> when <c>.git</c> is a folder.
    /// </summary>
    private async Task FindRepositoryAsync(CancellationToken cancellationToken) {
        List<(string Folder, string Name)> passed = [];
        for (string? folder = workspace.Root; folder is not null; folder = workspace.GetParent(folder)) {
            var git = await GetInfoAsync(workspace.Combine(folder, GitFolderName), cancellationToken);
            if (git is not null) {
                RepositoryRoot = folder;
                SetFoldersAbove(passed);
                if (IsFolder(git.Kind)) {
                    var exclude = workspace.Combine(workspace.Combine(git.Path, "info"), "exclude");
                    infoExclude = await ReadAsync(exclude, folder, cancellationToken);
                }

                return;
            }

            if (workspace.GetParent(folder) is { } parent && pathComparer.Equals(parent, folder)) {
                return;
            }

            passed.Add((folder, workspace.GetName(folder)));
        }
    }

    /// <summary>
    /// Keeps the folders above the workspace's, up to the top of the repository, given
    /// <paramref name="passed"/>: the folders from the workspace's up to just below the top.
    /// </summary>
    private void SetFoldersAbove(List<(string Folder, string Name)> passed) {
        var rootPath = String.Empty;
        for (var i = 0; i < passed.Count; i++) {
            rootPath = rootPath.Length == 0 ? passed[i].Name : passed[i].Name + "/" + rootPath;
            var above = i + 1 < passed.Count ? passed[i + 1].Folder : RepositoryRoot!;
            foldersAbove.Add((above, rootPath));
        }

        rootFromTop = rootPath;
    }

    /// <summary>What <paramref name="path"/> is; null when nothing is there or it can't be told.</summary>
    private async Task<WorkspaceFileInfo?> GetInfoAsync(string path, CancellationToken cancellationToken) {
        try {
            return await workspace.GetInfoAsync(path, cancellationToken);
        } catch (WorkspaceException) {
            return null;
        }
    }

    /// <summary>The patterns of the file <paramref name="path"/>, relative to <paramref name="folder"/>; null when it can't be read.</summary>
    private async Task<IgnoreFile?> ReadAsync(string path, string folder, CancellationToken cancellationToken) {
        byte[] content;
        try {
            content = await workspace.ReadFileAsync(path, cancellationToken);
        } catch (WorkspaceException) {
            return null;
        }

        var patterns = GitIgnoreParser.Parse(content);
        return patterns.Count == 0 ? null : new IgnoreFile(folder, patterns);
    }
}
