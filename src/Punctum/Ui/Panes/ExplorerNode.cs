using System.Globalization;
using WxKit;

namespace Oire.Punctum.Ui.Panes;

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

    /// <summary>The full path, in the workspace's own form.</summary>
    public string Path { get; }

    /// <summary>The name shown in the tree.</summary>
    public string Name { get; }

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

    /// <summary>Its children once loaded, in the order the tree shows them.</summary>
    public List<ExplorerNode> Children { get; } = [];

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

        var byName = CultureInfo.CurrentCulture.CompareInfo.Compare(first.Name, second.Name, NameOrder);
        return byName != 0 ? byName : String.CompareOrdinal(first.Name, second.Name);
    }
}
