using Oire.Stilion.Engine.Search;
using WxKit;

namespace Oire.Stilion.Ui.Panes;

/// <summary>An item of the search results' tree: a file, with its matches under it, or one match.</summary>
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
    }

    /// <summary>Creates the node of <paramref name="match"/>, one of <paramref name="file"/>'s.</summary>
    private SearchResultNode(SearchResultNode file, SearchMatch match) : this(file.Path, file.Name, file.Folder) {
        File = file;
        Match = match;
    }

    /// <summary>The file's path, as the search gave it, from the folder searched.</summary>
    public string Path { get; }

    /// <summary>The file's own name.</summary>
    public string Name { get; }

    /// <summary>The path of the folder the file is in, from the folder searched; empty for that one itself.</summary>
    public string Folder { get; }

    /// <summary>The match; null for a file.</summary>
    public SearchMatch? Match { get; }

    /// <summary>The node of the file the match is in; null for a file.</summary>
    public SearchResultNode? File { get; }

    /// <summary>A file's matches, in the order they are in it, which is the tree's; none for a match.</summary>
    public IReadOnlyList<SearchResultNode> Matches => matches;

    /// <summary>Its item in the tree, once it has one.</summary>
    public TreeItemId? Item { get; set; }

    /// <summary>Whether a file was opened in the tree, or one of its matches gone to, so its matches have their items there.</summary>
    public bool IsOpened { get; set; }

    /// <summary>How many of an opened file's matches, from the first on, surely have their items.</summary>
    public int ShownMatches { get; set; }

    /// <summary>Adds <paramref name="match"/> after the file's others, and gives its node.</summary>
    public SearchResultNode Add(SearchMatch match) {
        ArgumentNullException.ThrowIfNull(match);

        SearchResultNode node = new(this, match);
        matches.Add(node);
        return node;
    }

    /// <summary>Which of the file's matches <paramref name="match"/> is, counted from 0; -1 for none of them.</summary>
    public int IndexOf(SearchResultNode match) => matches.IndexOf(match);
}
