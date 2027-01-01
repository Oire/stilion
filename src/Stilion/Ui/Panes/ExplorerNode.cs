using System.Globalization;
using WxKit;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// A file or folder the explorer shows: its path and name, its item in the tree, and, for a folder,
/// whether its children are loaded yet. Folders load their children when first expanded, never earlier.
/// </summary>
internal sealed class ExplorerNode {
    /// <summary>
    /// How names compare, as Windows Explorer and VS Code sort them: in the user's language, letter
    /// case ignored, and digits as numbers, so <c>file2</c> comes before <c>file10</c>.
    /// </summary>
    private const CompareOptions NameOrder = CompareOptions.IgnoreCase | CompareOptions.NumericOrdering;

    /// <summary>Creates the node of <paramref name="path"/>.</summary>
    /// <param name="path">The full path, in the workspace's own form.</param>
    /// <param name="name">The name shown.</param>
    /// <param name="isFolder">Whether it's a folder, or a link to one.</param>
    /// <param name="parent">The folder it's in; null for the root.</param>
    public ExplorerNode(string path, string name, bool isFolder, ExplorerNode? parent) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(name);

        Path = path;
        Name = name;
        IsFolder = isFolder;
        Parent = parent;
    }

    /// <summary>The full path, in the workspace's own form; it changes when the item is renamed (<see cref="Rename"/>).</summary>
    public string Path { get; private set; }

    /// <summary>The name shown in the tree; it changes when the item is renamed (<see cref="Rename"/>).</summary>
    public string Name { get; private set; }

    /// <summary>Whether it's a folder, or a link to one.</summary>
    public bool IsFolder { get; }

    /// <summary>The folder it's in; null for the root.</summary>
    public ExplorerNode? Parent { get; }

    /// <summary>Its item in the tree, once it has one.</summary>
    public TreeItemId? Item { get; set; }

    /// <summary>Whether its children are loaded: only a folder's ever are.</summary>
    public bool IsLoaded { get; set; }

    /// <summary>The loading of its children while it runs; null otherwise.</summary>
    public Task? Loading { get; set; }

    /// <summary>
    /// Its children once loaded, in the order the tree shows them. Kept here rather than read from the
    /// tree (<see cref="TreeCtrl.GetChildren"/>), which takes tens of milliseconds in a folder of
    /// thousands: each change on disk looks for several items.
    /// </summary>
    public List<ExplorerNode> Children { get; } = [];

    /// <summary>
    /// Gives the node <paramref name="name"/>, at <paramref name="path"/>, after a rename in its
    /// folder, and its loaded children, and theirs, the paths under it that
    /// <paramref name="combine"/> makes.
    /// </summary>
    /// <param name="path">The new full path, in the workspace's own form.</param>
    /// <param name="name">The new name.</param>
    /// <param name="combine">Joins a folder and a name, as the workspace does (<c>IWorkspace.Combine</c>).</param>
    public void Rename(string path, string name, Func<string, string, string> combine) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(combine);

        Path = path;
        Name = name;
        foreach (var child in Children) {
            child.Rename(combine(path, child.Name), child.Name, combine);
        }
    }

    /// <summary>Whether <paramref name="node"/> is this node or one of its descendants.</summary>
    public bool Contains(ExplorerNode? node) {
        for (var current = node; current is not null; current = current.Parent) {
            if (ReferenceEquals(current, this)) {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The order the tree shows a folder's children in: folders first, then files, each by name,
    /// letter case ignored and digits compared as numbers.
    /// </summary>
    public static int Compare(ExplorerNode? first, ExplorerNode? second) {
        if (ReferenceEquals(first, second)) {
            return 0;
        }

        if (first is null) {
            return -1;
        }

        if (second is null) {
            return 1;
        }

        if (first.IsFolder != second.IsFolder) {
            return first.IsFolder ? -1 : 1;
        }

        return CompareNames(first.Name, second.Name);
    }

    /// <summary>
    /// The order of two names in the same folder, both files' or both folders': in the user's language, letter case ignored
    /// and digits compared as numbers; 0 only for the same name.
    /// </summary>
    public static int CompareNames(string first, string second) {
        var byName = CultureInfo.CurrentCulture.CompareInfo.Compare(first, second, NameOrder);
        return byName != 0 ? byName : String.CompareOrdinal(first, second);
    }
}
