using Oire.Stilion.Engine.Search;
using WxKit;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// An item of the search results' tree: a file, with its matches under it, one match, or what stands for the rest of a file's
/// matches, which shows more of them.
/// </summary>
internal sealed class SearchResultNode {
    private readonly List<SearchResultNode> matches = [];

    /// <summary>Creates a file's node, with no match yet.</summary>
    /// <param name="path">The file's path, as the search gave it, from the folder searched.</param>
    /// <param name="name">The file's own name.</param>
    /// <param name="folder">The path of the folder it's in, from the folder searched; empty for that one itself.</param>
    public SearchResultNode(string path, string name, string folder) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(folder);

        Path = path;
        Name = name;
        Folder = folder;
        Rest = new SearchResultNode(this, match: null);
    }

    /// <summary>
    /// Creates the node of <paramref name="match"/>, one of <paramref name="file"/>'s, or of the rest of them when it's null.
    /// </summary>
    private SearchResultNode(SearchResultNode file, SearchMatch? match) {
        Path = file.Path;
        Name = file.Name;
        Folder = file.Folder;
        File = file;
        Match = match;
    }

    /// <summary>The file's path, as the search gave it, from the folder searched.</summary>
    public string Path { get; }

    /// <summary>The file's own name.</summary>
    public string Name { get; }

    /// <summary>The path of the folder the file is in, from the folder searched; empty for that one itself.</summary>
    public string Folder { get; }

    /// <summary>The names of the folders the file is in, from the folder searched down, which put it in its place.</summary>
    public IReadOnlyList<string> Folders { get; init; } = [];

    /// <summary>The match; null for a file, or the rest of its matches.</summary>
    public SearchMatch? Match { get; }

    /// <summary>The node of the file the match, or the rest of its matches, is in; null for a file.</summary>
    public SearchResultNode? File { get; }

    /// <summary>The node that stands for a file's matches not shown yet, whether there are any; null for one that isn't a file's.</summary>
    public SearchResultNode? Rest { get; }

    /// <summary>Whether it stands for the rest of a file's matches, rather than for a file or a match.</summary>
    public bool IsRest => File is not null && Match is null;

    /// <summary>A file's matches, in the order they are in it, which is the tree's; none for a match.</summary>
    public IReadOnlyList<SearchResultNode> Matches => matches;

    /// <summary>Its item in the tree, once it has one.</summary>
    public TreeItemId? Item { get; set; }

    /// <summary>Whether a file was opened in the tree, or one of its matches gone to, so its matches have their items there.</summary>
    public bool IsOpened { get; set; }

    /// <summary>How many of an opened file's matches, from the first on, surely have their items.</summary>
    public int ShownMatches { get; set; }

    /// <summary>
    /// How many of an opened file's matches, from the first on, are to be shown. Of those after them, only the ones gone to
    /// have items.
    /// </summary>
    public int Limit { get; private set; } = SearchResultTree.ShownAtOnce;

    /// <summary>Whether the tree has the item of a file's <see cref="Rest"/> as it should be, with the number left.</summary>
    public bool IsRestShown { get; set; }

    /// <summary>How many of a file's matches are neither shown nor to be, until the user asks for more.</summary>
    public int HiddenCount {
        get {
            var count = 0;
            for (var index = Limit; index < matches.Count; index++) {
                if (matches[index].Item is null) {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Adds <paramref name="match"/> after the file's others, and gives its node.</summary>
    public SearchResultNode Add(SearchMatch match) {
        ArgumentNullException.ThrowIfNull(match);

        SearchResultNode node = new(this, match);
        matches.Add(node);
        return node;
    }

    /// <summary>Which of a file's matches is the first of those hidden (<see cref="HiddenCount"/>); how many it has for none.</summary>
    public int FindFirstHidden() {
        var index = Limit;
        while (index < matches.Count && matches[index].Item is not null) {
            index++;
        }

        return Math.Min(index, matches.Count);
    }

    /// <summary>
    /// Has <paramref name="count"/> more of a file's matches shown, besides those that are. When there are fewer, the next ones
    /// found are shown too, up to that many.
    /// </summary>
    public void RaiseLimit(int count) {
        while (count > 0) {
            if (Limit >= matches.Count || matches[Limit].Item is null) {
                count--;
            }

            Limit++;
        }
    }

    /// <summary>
    /// The order of two files, as the explorer shows them, all its folders open (<see cref="ExplorerNode.Compare"/>): what is
    /// in a folder's folders comes before its files. 0 only for the same path.
    /// </summary>
    public static int Compare(SearchResultNode first, SearchResultNode second) {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        var shared = Math.Min(first.Folders.Count, second.Folders.Count);
        for (var level = 0; level < shared; level++) {
            if (ExplorerNode.CompareNames(first.Folders[level], second.Folders[level]) is not 0 and var byFolder) {
                return byFolder;
            }
        }

        // The deeper one is in a folder beside the other.
        return first.Folders.Count == second.Folders.Count
            ? ExplorerNode.CompareNames(first.Name, second.Name)
            : second.Folders.Count - first.Folders.Count;
    }

    /// <summary>Which of the file's matches <paramref name="match"/> is, counted from 0; -1 for none of them.</summary>
    public int IndexOf(SearchResultNode match) => matches.IndexOf(match);
}
