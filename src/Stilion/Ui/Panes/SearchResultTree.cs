using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Utils.Constants;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;
using RightToLeftText = Oire.Stilion.Utils.RightToLeftText;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The results of the <see cref="SearchPane"/>, in a tree: a file to each root, its matches under it. All of them are in
/// <see cref="Files"/> as soon as they're found; the tree gets its items little by little.
/// </summary>
/// <remarks>
/// <para>
/// The tree fills while the user is anywhere, the tree itself included, so results move neither the focus nor the
/// selection, and nothing of them is said. ripgrep finds the files in no particular order, so each goes into its place as
/// it comes, by its path as the explorer sorts (<see cref="SearchResultNode.Compare"/>). A file's text has the count of its
/// matches, which may still grow: while the user is on that file, the text waits until they leave it
/// (<see cref="ShowText"/>), since a screen reader says the new name of what has the focus.
/// </para>
/// <para>
/// A screen reader hears of every item made or removed, each of which then takes up to half a millisecond. So a file's
/// matches get their items only once the file is opened (<see cref="Open"/>) or one of them is needed
/// (<see cref="GetItem"/>), and whatever there is to do goes in short turns (<see cref="TurnRunner"/>), the window taking
/// keys between them. The results of an earlier search go with their tree: an empty one takes its place at once, and the
/// old one is emptied out of sight (<see cref="Clear"/>).
/// </para>
/// <para>
/// JAWS asks about every item beside the one the user comes to, at each key, so an opened file shows its first
/// <see cref="ShownAtOnce"/> matches, and after them an item that says how many are left and shows as many more
/// (<see cref="ShowMore"/>). A match beyond them that was opened from elsewhere gets its item alone, in its place.
/// </para>
/// <para>
/// Nor is anything of the tree said when a match is opened from elsewhere in the window (<see cref="Select"/>). Windows
/// tells screen readers that the selected item of a tree has the focus even while another control has it, so the match is
/// only highlighted then, and selected as the user comes to the tree.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class SearchResultTree {
    /// <summary>
    /// The most items that leave the tree at once, which takes about a turn with a screen reader running; with more, another
    /// tree takes its place.
    /// </summary>
    internal const int RemovedAtOnce = 50;

    /// <summary>
    /// The most matches of a file shown as it's opened, and then each time the user asks for more. With JAWS running, a key
    /// takes as long with 1,000 items side by side as with 50, twice as long with 5,000 and ten times with 20,000.
    /// </summary>
    internal const int ShownAtOnce = 1_000;

    /// <summary>The most characters of an item's text that MSAA gives a screen reader, which hears no more of it.</summary>
    internal const int LongestText = 255;

    /// <summary>Compares two files by their places.</summary>
    private static readonly Comparer<SearchResultNode> PathOrder = Comparer<SearchResultNode>.Create(SearchResultNode.Compare);

    private readonly Window parent;

    /// <summary>The files found, in the order of the tree.</summary>
    private readonly List<SearchResultNode> files = [];

    private readonly Dictionary<string, SearchResultNode> filesByPath = new(StringComparer.Ordinal);

    /// <summary>The files of the last batch whose item isn't there yet, or has an older count.</summary>
    private readonly Queue<SearchResultNode> coming = [];

    /// <summary>
    /// The files opened that still miss items of their matches, or whose item for the rest has an older number, the one the
    /// user waits for first.
    /// </summary>
    private readonly List<SearchResultNode> filling = [];

    /// <summary>The trees of earlier searches, out of sight, and their items still to go.</summary>
    private readonly Queue<(TreeCtrl Tree, IEnumerator<TreeItemId> Items)> leaving = [];

    private readonly TurnRunner turns;

    /// <summary>Ends once <see cref="coming"/> is empty; null for no batch under way.</summary>
    private TaskCompletionSource? shown;

    /// <summary>The file, or the rest of its matches, whose text waits for the user to leave it; null for none.</summary>
    private SearchResultNode? waiting;

    /// <summary>The match highlighted in the tree, which is selected once the tree has the focus; null for none.</summary>
    private SearchResultNode? highlighted;

    /// <summary>Creates the results, with no tree yet, for <paramref name="parent"/>, the search page.</summary>
    public SearchResultTree(Window parent) {
        ArgumentNullException.ThrowIfNull(parent);

        this.parent = parent;
        turns = new TurnRunner(RunTurn);
    }

    /// <summary>The user asked for a match, with Enter or a double click on it in the tree.</summary>
    internal event EventHandler<SearchResultNode>? OpenRequested;

    /// <summary>What the tree is named.</summary>
    internal static string Title =>
        // TRANSLATORS: The tree of what a search in the open folder's files found.
        _p("search page", "Results");

    /// <summary>The tree, null until it's built; another one may take its place as the results are cleared.</summary>
    internal TreeCtrl? Tree { get; private set; }

    /// <summary>The files found, in the order the tree shows them, each with its matches: the results' order.</summary>
    internal IReadOnlyList<SearchResultNode> Files => files;

    /// <summary>How many matches there are, in all the files.</summary>
    internal int MatchCount { get; private set; }

    /// <summary>Whether the tree has all it should for now, and nothing of earlier searches is left.</summary>
    internal bool IsSettled => !turns.IsRunning;

    /// <summary>
    /// The file or match the user finds selected as they come to the tree, or what stands for the rest of a file's matches
    /// (<see cref="SearchResultNode.IsRest"/>); null for none.
    /// </summary>
    internal SearchResultNode? Selected =>
        highlighted ?? (Tree?.Selection is { } item ? Tree.GetItemData(item) as SearchResultNode : null);

    /// <summary>Makes the tree, the first time.</summary>
    [MemberNotNull(nameof(Tree))]
    internal void Build() => Tree ??= MakeTree();

    /// <summary>Whether the file <paramref name="path"/>, from the folder searched, is among the files found.</summary>
    internal bool HasFile(string path, StringComparison comparison) => files.Exists(file => String.Equals(file.Path, path, comparison));

    /// <summary>
    /// The match after <paramref name="from"/> in the results' order, or before it, and whether it's on the other side of
    /// the results' end; null with no results. A file comes just before its matches, and what stands for the rest of them
    /// just before the first that isn't shown; from null, it's the first match, or the last.
    /// </summary>
    internal (SearchResultNode? Match, bool IsWrapped) FindMatch(SearchResultNode? from, bool forward) {
        if (files.Count == 0) {
            return (null, false);
        }

        if (from is null) {
            return (EndOf(forward ? files[0] : files[^1], forward), false);
        }

        var file = from.File ?? from;
        // The match at next comes after it; the one before that is itself, if it's a match.
        var next = from.Match is not null ? file.IndexOf(from) + 1 : from.IsRest ? file.FindFirstHidden() : 0;
        var match = forward ? next : next - (from.Match is null ? 1 : 2);
        if (match >= 0 && match < file.Matches.Count) {
            return (file.Matches[match], false);
        }

        var other = files.IndexOf(file) + (forward ? 1 : -1);
        return (EndOf(files[(other + files.Count) % files.Count], forward), other < 0 || other == files.Count);

        static SearchResultNode EndOf(SearchResultNode file, bool forward) => forward ? file.Matches[0] : file.Matches[^1];
    }

    /// <summary>
    /// Selects <paramref name="node"/>, a match, in the tree, its file expanded, if it's still there. The focus stays where
    /// it is: elsewhere, the match is highlighted, silently, until the tree has it.
    /// </summary>
    internal void Select(SearchResultNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (Tree is null || !IsListed(node)) {
            return;
        }

        TakeHighlightOff();
        var item = GetItem(node);
        if (node.File is { } file) {
            // The others come after: the user may go through many files this way. One beyond those shown is no longer among
            // the rest.
            if (!Open(file)) {
                Fill(file);
            }

            turns.Start(isNow: false);
        }

        Tree.EnsureVisible(item);
        if (Tree.HasFocus) {
            Tree.SelectItem(item);
        } else if (Tree.Selection != item) {
            highlighted = node;
            Tree.SetItemDropHighlight(item, true);
        }
    }

    /// <summary>
    /// Adds what a search found since its last results: each new file in its place among the others, and the new matches of a
    /// file there already after its others. <see cref="Files"/> has them at once.
    /// </summary>
    /// <param name="workspace">The workspace searched, which splits the paths.</param>
    /// <param name="found">The files and their new matches.</param>
    /// <returns>A task that ends once the tree shows them, or they were cleared or dropped.</returns>
    internal Task AppendAsync(IWorkspace workspace, IReadOnlyList<SearchFileResult> found) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(found);

        Build();
        foreach (var result in found) {
            if (!filesByPath.TryGetValue(result.Path, out var file)) {
                var folder = workspace.GetParent(result.Path) ?? String.Empty;
                file = new SearchResultNode(result.Path, workspace.GetName(result.Path), folder) { Folders = Split(workspace, folder) };
                files.Insert(~files.BinarySearch(file, PathOrder), file);
                filesByPath.Add(result.Path, file);
            }

            foreach (var match in result.Matches) {
                file.Add(match);
            }

            MatchCount += result.Matches.Count;
            coming.Enqueue(file);
        }

        if (coming.Count == 0) {
            return Task.CompletedTask;
        }

        shown ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var showing = shown.Task;
        turns.Start(isNow: true);
        return showing;
    }

    /// <summary>
    /// The search was stopped: no file that still waits for its item gets one. It goes out of the results too, so that they are
    /// what the tree shows. One that is there keeps its matches, and has their count at once; if the user opened it, the
    /// items of its matches still come.
    /// </summary>
    /// <remarks>
    /// Only the last batch can wait, 200 matches at most: if each is in a file of its own, their items take about 70 ms with a
    /// screen reader running.
    /// </remarks>
    internal void DropComing() {
        if (coming.Count == 0) {
            return;
        }

        foreach (var file in coming) {
            if (file.Item is not null) {
                ShowGrown(file);
            } else if (filesByPath.Remove(file.Path)) {
                files.RemoveAt(files.BinarySearch(file, PathOrder));
                MatchCount -= file.Matches.Count;
            }
        }

        coming.Clear();
        EndShowing();
    }

    /// <summary>
    /// Takes the results away, at once: with more than a few, an empty tree takes the place of theirs, and the focus if
    /// that had it, and the old one is emptied out of sight, in turns.
    /// </summary>
    internal void Clear() {
        if (Tree is null) {
            return;
        }

        TakeHighlightOff();
        waiting = null;
        coming.Clear();
        filling.Clear();
        SearchResultNode[] old = [.. files];
        files.Clear();
        filesByPath.Clear();
        MatchCount = 0;
        EndShowing();
        if (Tree.IsEmpty) {
            return;
        }

        if (Tree.Count <= RemovedAtOnce) {
            using (Tree.Freeze()) {
                // First: as the selected item goes, wxWidgets selects its neighbors one after the other, and
                // DeleteAllItems gives the tree the focus, wherever that was (wxWidgets/wxWidgets#15556).
                Unselect(Tree);
                Tree.DeleteAllItems();
            }

            return;
        }

        var tree = Tree;
        using (parent.Freeze()) {
            Tree = MakeTree();
            parent.Sizer!.Replace(tree, Tree, recursive: true);
            parent.Layout();
            if (tree.HasFocus) {
                // Before anything of the old one changes, so at most the new one's name is said.
                Tree.SetFocus();
            }

            Unselect(tree);
            tree.Hide();
        }

        leaving.Enqueue((tree, ItemsOf(old).GetEnumerator()));
        turns.Start(isNow: false);
    }

    /// <summary>The item of <paramref name="node"/>, one of the results, which is made now if the tree doesn't have it yet.</summary>
    internal TreeItemId GetItem(SearchResultNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Item is { } there) {
            return there;
        }

        return node.File is { } file ? ShowMatch(file, file.IndexOf(node)) : ShowFile(node);
    }

    /// <summary>
    /// A file's item: "Program.cs, src\App, 3 results"; a match's: the line, without its indentation, then its
    /// place, "var red = 1;, line 12, column 5"; that of the rest of a file's matches: "Show 1,000 more results, 19,000 left".
    /// </summary>
    /// <remarks>
    /// What tells an item from the others comes first: it's what the user hears first at each arrow, and what type-ahead looks
    /// for. The tree reads left to right, so no name needs a mark in Hebrew, which would stop type-ahead.
    /// </remarks>
    internal static string TextOf(SearchResultNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Match is { } match) {
            return TextOfMatch(match);
        }

        if (node.IsRest) {
            return RightToLeftText.Remove(TextOfRest(node.File!.HiddenCount));
        }

        var count = node.Matches.Count;
        var text = count.ToString("N0", CultureInfo.CurrentCulture);
        return RightToLeftText.Remove(node.Folder.Length == 0
            // TRANSLATORS: A file in the results of a search: {0} is its name, {1} how many matches it has.
            ? _n("{0}, {1} result", "{0}, {1} results", count, node.Name, text)
            // TRANSLATORS: A file in the results of a search: {0} is its name, {1} the folder it's in, {2} how many
            // matches it has.
            : _n("{0}, {1}, {2} result", "{0}, {1}, {2} results", count, node.Name, node.Folder, text));
    }

    /// <summary>
    /// The line <paramref name="match"/> is on, or that there's nothing on it, and where the match is. A long line loses its
    /// end rather than the place (<see cref="LongestText"/>).
    /// </summary>
    private static string TextOfMatch(SearchMatch match) {
        var line = match.Preview.Trim();
        var text = TextOfMatch(match, line);
        if (text.Length <= LongestText) {
            return text;
        }

        var length = line.Length - (text.Length - LongestText) - SearchMatch.Ellipsis.Length;
        // Never half a surrogate pair.
        length -= Char.IsHighSurrogate(line[length - 1]) ? 1 : 0;
        return TextOfMatch(match, line[..length] + SearchMatch.Ellipsis);
    }

    private static string TextOfMatch(SearchMatch match, string line) =>
        RightToLeftText.Remove(line.Length == 0
            // TRANSLATORS: A match in the results of a search, on a line with nothing on it but spaces or tabs: {0} is the
            // line's number, {1} the column the match starts at.
            ? _("Blank, line {0}, column {1}", match.Line, match.Column)
            // TRANSLATORS: A match in the results of a search: {0} is the text of the line it's on, most often code, {1} the
            // line's number, {2} the column the match starts at. The text stays first.
            : _("{0}, line {1}, column {2}", line, match.Line, match.Column));

    /// <summary>What an item that stands for <paramref name="left"/> matches says it does.</summary>
    private static string TextOfRest(int left) {
        var count = Math.Min(left, ShownAtOnce);
        var text = count.ToString("N0", CultureInfo.CurrentCulture);
        return left == count
            // TRANSLATORS: The last item under a file in the results of a search, which shows the rest of them when Enter is
            // pressed on it: a verb. {0} is how many there are.
            ? _n("Show {0} more result", "Show {0} more results", count, text)
            // TRANSLATORS: The last item under a file in the results of a search, which shows more of them when Enter is
            // pressed on it: a verb. {0} is how many it shows, {1} how many aren't shown yet, those included: always more.
            : _n(
                "Show {0} more result, {1} left",
                "Show {0} more results, {1} left",
                count,
                text,
                left.ToString("N0", CultureInfo.CurrentCulture)
            );
    }

    /// <summary>The names of the folders on the way to <paramref name="folder"/>, from the folder searched down.</summary>
    private static List<string> Split(IWorkspace workspace, string folder) {
        List<string> names = [];
        for (var rest = folder; !String.IsNullOrEmpty(rest); rest = workspace.GetParent(rest)) {
            names.Add(workspace.GetName(rest));
        }

        names.Reverse();
        return names;
    }

    private TreeCtrl MakeTree() {
        TreeCtrl tree = new(parent, style: TreeCtrlStyle.HasButtons | TreeCtrlStyle.LinesAtRoot | TreeCtrlStyle.HideRoot) {
            AccessibleName = Title,
        };
        // Files' names and lines of code.
        TextDirection.ReadLeftToRight(tree);
        // One on its way out tells of nothing anymore.
        tree.ItemActivated += (_, e) => {
            if (ReferenceEquals(tree, Tree) && e.Item is { } item) {
                Activate(item);
            }
        };
        tree.ItemExpanding += (_, e) => {
            if (ReferenceEquals(tree, Tree) && e.Item is { } item && tree.GetItemData(item) is SearchResultNode { File: null } file) {
                if (Open(file)) {
                    // The first ones are there as it opens.
                    using (tree.Freeze()) {
                        TurnRunner.RunFor(ShowNextMatch);
                    }

                    turns.Start(isNow: false);
                }
            }
        };
        tree.SelectionChanged += (_, _) => {
            if (ReferenceEquals(tree, Tree)) {
                // Another item was selected, or this one is now.
                TakeHighlightOff();
                ShowWaitingCount();
            }
        };
        tree.GotFocus += (_, e) => {
            e.Skip();
            // Before Windows says which item has the focus.
            if (ReferenceEquals(tree, Tree) && highlighted?.Item is { } item) {
                TakeHighlightOff();
                tree.SelectItem(item);
            }
        };
        tree.LostFocus += (_, e) => {
            e.Skip();
            if (ReferenceEquals(tree, Tree)) {
                ShowWaitingCount();
            }
        };
        return tree;
    }

    /// <summary>
    /// One turn of what there is to do: the matches of files opened, which the user waits for, then the files found, then
    /// the results of earlier searches.
    /// </summary>
    /// <returns>Whether there's more.</returns>
    private bool RunTurn() {
        if (Tree!.IsDisposed) {
            // The window went.
            coming.Clear();
            filling.Clear();
            leaving.Clear();
            EndShowing();
            return false;
        }

        if (filling.Count == 0 && coming.Count == 0) {
            return TurnRunner.RunFor(RemoveNext);
        }

        // What is shown stays where it is as others come above it, but for the first one, whose place is theirs. The user's item,
        // or the match they opened last, stays in sight even then.
        var window = Tree.NativeHandle;
        var first = InteropMethods.SendMessage(window, TreeView.GetNextItem, TreeView.FirstVisible, 0);
        var isAtTop = first == InteropMethods.SendMessage(window, TreeView.GetNextItem, TreeView.Root, 0);
        var place = highlighted?.Item ?? Tree.Selection;
        var wasVisible = place is { } before && Tree.IsVisible(before);
        bool isMore;
        using (Tree.Freeze()) {
            isMore = TurnRunner.RunFor(ShowNext);
        }

        // Windows itself may be some rows off.
        if (!isAtTop && first != InteropMethods.SendMessage(window, TreeView.GetNextItem, TreeView.FirstVisible, 0)) {
            InteropMethods.SendMessage(window, TreeView.SelectItem, TreeView.FirstVisible, first);
        }

        if (wasVisible && place is { } after && !Tree.IsVisible(after)) {
            Tree.EnsureVisible(after);
        }

        return isMore || leaving.Count > 0;
    }

    private bool ShowNext() {
        try {
            return ShowNextMatch() || ShowNextFile();
        } catch (Exception error) when (shown is not null) {
            // Whoever waits for the batch has it.
            coming.Clear();
            filling.Clear();
            shown.SetException(error);
            shown = null;
            return false;
        }
    }

    /// <summary>
    /// Gives the next match of a file opened its item. The one for the rest comes first, since matches go before it, so it says
    /// what it does from the start.
    /// </summary>
    /// <returns>Whether there was one.</returns>
    private bool ShowNextMatch() {
        while (filling.Count > 0) {
            var file = filling[0];
            if (!file.IsRestShown) {
                file.IsRestShown = true;
                ShowRest(file);
            }

            if (file.ShownMatches < Math.Min(file.Limit, file.Matches.Count)) {
                ShowMatch(file, file.ShownMatches);
                file.ShownMatches++;
                return true;
            }

            filling.RemoveAt(0);
        }

        return false;
    }

    /// <summary>Gives the next file found its item, or the count it has now.</summary>
    /// <returns>Whether there was one.</returns>
    private bool ShowNextFile() {
        if (!coming.TryDequeue(out var file)) {
            return false;
        }

        if (file.Item is null) {
            ShowFile(file);
        } else {
            ShowGrown(file);
        }

        if (coming.Count == 0) {
            EndShowing();
        }

        return true;
    }

    /// <summary>More matches of <paramref name="file"/>, which has its item, were found.</summary>
    private void ShowGrown(SearchResultNode file) {
        ShowText(file);
        if (file.IsOpened) {
            Fill(file);
        }
    }

    /// <summary>
    /// Has <paramref name="file"/>, which was opened, get what it misses in the turns to come: the items of its matches, and the
    /// number left.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="isFirst">Whether the user waits for it, so it goes before the others.</param>
    private void Fill(SearchResultNode file, bool isFirst = false) {
        file.IsRestShown = false;
        if (isFirst) {
            filling.Remove(file);
            filling.Insert(0, file);
        } else if (!filling.Contains(file)) {
            filling.Add(file);
        }
    }

    /// <summary>
    /// Gives <paramref name="file"/>, which was opened, the item for the rest of its matches, after the others, with the number
    /// left now; or takes it away with none left.
    /// </summary>
    private void ShowRest(SearchResultNode file) {
        var rest = file.Rest!;
        var isNeeded = file.FindFirstHidden() < file.Matches.Count;
        if (rest.Item is not { } item) {
            if (isNeeded) {
                rest.Item = Tree!.AppendItem(file.Item!.Value, TextOf(rest), data: rest);
            }
        } else if (isNeeded) {
            ShowText(rest);
        } else if (Tree!.Selection == item) {
            // As the selected item goes, wxWidgets selects a neighbor, which a screen reader reads.
            waiting = rest;
        } else {
            rest.Item = null;
            Tree.DeleteItem(item);
        }
    }

    /// <summary>
    /// Shows as many more of <paramref name="file"/>'s matches as the item for the rest said, the user being on that: they go
    /// to the first of them, which their screen reader reads, and the others come in turns.
    /// </summary>
    private void ShowMore(SearchResultNode file) {
        var first = file.FindFirstHidden();
        if (first == file.Matches.Count) {
            return;
        }

        file.RaiseLimit(ShownAtOnce);
        Fill(file, isFirst: true);
        // Before the item they are on gets its new number, or goes.
        Tree!.SelectItem(ShowMatch(file, first));
        turns.Start(isNow: false);
    }

    /// <summary>Gives <paramref name="file"/> its item, after the nearest file before it that has one.</summary>
    private TreeItemId ShowFile(SearchResultNode file) {
        var previous = files.BinarySearch(file, PathOrder) - 1;
        if (previous < -1) {
            throw new ArgumentException("The file isn't among the results.", nameof(file));
        }

        while (previous >= 0 && files[previous].Item is null) {
            previous--;
        }

        var root = Tree!.RootItem ?? Tree.AddRoot(String.Empty);
        var item = previous < 0
            ? Tree.PrependItem(root, TextOf(file), data: file)
            : Tree.InsertItem(root, files[previous].Item!.Value, TextOf(file), data: file);
        file.Item = item;
        // Opened, it gets them.
        Tree.SetItemHasChildren(item, true);
        return item;
    }

    /// <summary>The item of <paramref name="file"/>'s match at <paramref name="index"/>, made after those before it that have one.</summary>
    private TreeItemId ShowMatch(SearchResultNode file, int index) {
        var match = file.Matches[index];
        if (match.Item is { } there) {
            return there;
        }

        var root = GetItem(file);
        var previous = index - 1;
        while (previous >= 0 && file.Matches[previous].Item is null) {
            previous--;
        }

        var item = previous < 0
            ? Tree!.PrependItem(root, TextOf(match), data: match)
            : Tree!.InsertItem(root, file.Matches[previous].Item!.Value, TextOf(match), data: match);
        match.Item = item;
        return item;
    }

    /// <summary>Takes the next item of an earlier search's away, or its tree once that is empty.</summary>
    /// <returns>Whether there was one.</returns>
    private bool RemoveNext() {
        if (!leaving.TryPeek(out var old)) {
            return false;
        }

        if (old.Items.MoveNext()) {
            old.Tree.DeleteItem(old.Items.Current);
        } else {
            leaving.Dequeue();
            old.Items.Dispose();
            old.Tree.Destroy();
        }

        return leaving.Count > 0;
    }

    /// <summary>The items of <paramref name="old"/>, each file's after its matches', so none takes others with it.</summary>
    private static IEnumerable<TreeItemId> ItemsOf(SearchResultNode[] old) {
        foreach (var file in old.Reverse()) {
            if (file.Rest!.Item is { } rest) {
                yield return rest;
            }

            foreach (var match in file.Matches.Reverse()) {
                if (match.Item is { } item) {
                    yield return item;
                }
            }

            if (file.Item is { } root) {
                yield return root;
            }
        }
    }

    /// <summary>The user opens <paramref name="file"/>, or goes to one of its matches: they get their items from now on.</summary>
    /// <returns>Whether it wasn't opened before.</returns>
    private bool Open(SearchResultNode file) {
        if (file.IsOpened) {
            return false;
        }

        file.IsOpened = true;
        Fill(file, isFirst: true);
        return true;
    }

    /// <summary>The batch under way is shown, or gone.</summary>
    private void EndShowing() {
        shown?.SetResult();
        shown = null;
    }

    private static void Unselect(TreeCtrl tree) {
        if (tree.Selection is not null) {
            tree.Unselect();
        }
    }

    /// <summary>No match is highlighted anymore: one is selected, or the results go.</summary>
    private void TakeHighlightOff() {
        if (highlighted?.Item is { } item) {
            highlighted = null;
            Tree!.SetItemDropHighlight(item, false);
        }
    }

    /// <summary>Whether <paramref name="node"/> is among the results, not of an earlier search.</summary>
    private bool IsListed(SearchResultNode node) {
        var file = node.File ?? node;
        return filesByPath.TryGetValue(file.Path, out var listed) && ReferenceEquals(listed, file);
    }

    /// <summary>
    /// What Enter, or a double click, does: expands or collapses a file, asks for a match to be opened, and shows more of a file's
    /// matches.
    /// </summary>
    private void Activate(TreeItemId item) {
        if (Tree!.GetItemData(item) is not SearchResultNode node) {
            return;
        }

        if (node.IsRest) {
            ShowMore(node.File!);
        } else if (node.Match is null) {
            Tree.Toggle(item);
        } else {
            OpenRequested?.Invoke(this, node);
        }
    }

    /// <summary>
    /// Gives the item of <paramref name="node"/>, a file or the rest of its matches, the number it has now, once the user isn't
    /// on it.
    /// </summary>
    private void ShowText(SearchResultNode node) {
        if (Tree!.HasFocus && Tree.Selection == node.Item) {
            waiting = node;
            return;
        }

        var (item, text) = (node.Item!.Value, TextOf(node));
        if (!String.Equals(Tree.GetItemText(item), text, StringComparison.Ordinal)) {
            Tree.SetItemText(item, text);
        }
    }

    /// <summary>The user left the item they were on, or the tree: the number that waited for that is shown.</summary>
    private void ShowWaitingCount() {
        if (waiting is not { } node) {
            return;
        }

        waiting = null;
        if (node.IsRest) {
            // In a turn: its item may have to go, which it can't while the tree tells of a selection.
            Fill(node.File!);
            turns.Start(isNow: false);
        } else {
            ShowText(node);
        }
    }
}
