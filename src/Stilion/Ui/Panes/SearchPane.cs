using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services.Session;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using RightToLeftText = Oire.Stilion.Utils.RightToLeftText;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The Search page of the <see cref="BottomPane"/>: what to search the open folder's files for and in which of them,
/// a Search button, which Enter in any field presses, and the results in a tree, a file to each root, its matches
/// under it. It searches and opens nothing itself: <see cref="SearchRequested"/> and <see cref="OpenRequested"/> ask the
/// <see cref="Search.SearchController"/> to.
/// </summary>
/// <remarks>
/// <para>
/// Its controls are made the first time the page shows (<see cref="Build"/>), as the
/// <see cref="NotificationsPane"/>'s are; until then it only keeps what the session had in the fields
/// (<see cref="State"/>).
/// </para>
/// <para>
/// The tree fills while the user is anywhere, the tree itself included, so results move neither the focus nor the
/// selection, and nothing of them is said. Files come in the order ripgrep found them, and stay where they are. A file's
/// text has the count of its matches, which may still grow: while the user is on that file, the text waits until they
/// leave it (<see cref="ShowCount"/>), since a screen reader says the new name of what has the focus.
/// </para>
/// <para>
/// Nor is anything of the tree said when a match is opened from elsewhere in the window (<see cref="Select"/>). Windows
/// tells screen readers that the selected item of a tree has the focus even while another control has it, so the match is
/// only highlighted then, and selected as the user comes to the tree.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class SearchPane: Panel {
    /// <summary>The page's name in the bottom pane, which the session keeps (<see cref="BottomPanePage.Name"/>).</summary>
    internal const string PageName = "search";

    /// <summary>
    /// How many files leave the tree at a time as it's cleared. Windows takes longer for each the more there are, about
    /// two seconds for 20,000 at once, which would keep every key waiting.
    /// </summary>
    internal const int RemovedAtOnce = 500;

    /// <summary>The space around and between the controls, in device-independent pixels.</summary>
    private const int GapWidth = 6;

    /// <summary>The width of the field for what to search for, in device-independent pixels.</summary>
    private const int QueryWidth = 200;

    /// <summary>The width of a field for file patterns, in device-independent pixels.</summary>
    private const int PatternsWidth = 120;

    /// <summary>The files found, in the order of the tree.</summary>
    private readonly List<SearchResultNode> files = [];

    private readonly Dictionary<string, SearchResultNode> filesByPath = new(StringComparer.Ordinal);

    /// <summary>The files of an earlier search still in the tree, which are going.</summary>
    private readonly List<SearchResultNode> leaving = [];

    /// <summary>The file whose text waits for the user to leave it; null for none.</summary>
    private SearchResultNode? waiting;

    /// <summary>The match highlighted in the tree, which is selected once the tree has the focus; null for none.</summary>
    private SearchResultNode? highlighted;

    /// <summary>What <see cref="Status"/> says of the search; empty for nothing.</summary>
    private string status = String.Empty;

    /// <summary>What <see cref="Status"/> says after that, of the results' places; empty for nothing.</summary>
    private string note = String.Empty;

    /// <summary>What the fields hold, until they're made.</summary>
    private SearchState kept = new();

    /// <summary>Creates the page in <paramref name="parent"/>, the bottom pane, with no control yet.</summary>
    public SearchPane(Window parent) : base(parent) { }

    /// <summary>The user asked for a search: the Search button, or Enter in a field.</summary>
    internal event EventHandler? SearchRequested;

    /// <summary>The user asked for a match, with Enter or a double click on it in the tree.</summary>
    internal event EventHandler<SearchResultNode>? OpenRequested;

    /// <summary>What the page's tab says.</summary>
    internal static string PageTitle =>
        // TRANSLATORS: A page of the panel, where all the files of the open folder are searched: a noun.
        _("Search");

    /// <summary>What the tree of results is named.</summary>
    internal static string ResultsTitle =>
        // TRANSLATORS: The tree of what a search in the open folder's files found.
        _p("search page", "Results");

    /// <summary>Whether the page has its controls, made as it first shows.</summary>
    [MemberNotNullWhen(
        true,
        nameof(QueryField),
        nameof(Problem),
        nameof(MatchCaseBox),
        nameof(WholeWordBox),
        nameof(RegularExpressionBox),
        nameof(IncludeField),
        nameof(ExcludeField),
        nameof(SearchButton),
        nameof(Status),
        nameof(Tree)
    )]
    internal bool IsBuilt => Tree is not null;

    /// <summary>What to search for; null until the page is built, as every control.</summary>
    internal TextCtrl? QueryField { get; private set; }

    /// <summary>Why the search didn't run, after the field; hidden while there's nothing to say.</summary>
    internal StaticText? Problem { get; private set; }

    /// <summary>Match case.</summary>
    internal CheckBox? MatchCaseBox { get; private set; }

    /// <summary>Whole word.</summary>
    internal CheckBox? WholeWordBox { get; private set; }

    /// <summary>Regular expression, in ripgrep's syntax.</summary>
    internal CheckBox? RegularExpressionBox { get; private set; }

    /// <summary>The patterns of the only files to search, with commas between them.</summary>
    internal TextCtrl? IncludeField { get; private set; }

    /// <summary>The patterns of the files not to search, with commas between them.</summary>
    internal TextCtrl? ExcludeField { get; private set; }

    /// <summary>Search.</summary>
    internal Button? SearchButton { get; private set; }

    /// <summary>
    /// What the last search found, or that it's under way, and what to know about the results' places; hidden before the
    /// first search.
    /// </summary>
    internal StaticText? Status { get; private set; }

    /// <summary>The results.</summary>
    internal TreeCtrl? Tree { get; private set; }

    /// <summary>The files found, in the order the tree shows them, each with its matches: the results' order.</summary>
    internal IReadOnlyList<SearchResultNode> Files => files;

    /// <summary>
    /// The file or match the user finds selected as they come to the tree; null for none, and for one of an earlier search
    /// on its way out.
    /// </summary>
    internal SearchResultNode? Selected =>
        highlighted ?? (Tree?.Selection is { } item && Tree.GetItemData(item) is SearchResultNode node && IsListed(node) ? node : null);

    /// <summary>What the fields hold, which the session keeps, the page built or not.</summary>
    internal SearchState State {
        get => IsBuilt
            ? new SearchState {
                Text = QueryField.Value,
                MatchCase = MatchCaseBox.IsChecked,
                WholeWord = WholeWordBox.IsChecked,
                RegularExpression = RegularExpressionBox.IsChecked,
                Include = IncludeField.Value,
                Exclude = ExcludeField.Value,
            }
            : kept;
        set {
            ArgumentNullException.ThrowIfNull(value);

            kept = value;
            if (IsBuilt) {
                Fill();
            }
        }
    }

    /// <summary>The page is about to show: makes its controls, the first time.</summary>
    [MemberNotNull(
        nameof(QueryField),
        nameof(Problem),
        nameof(MatchCaseBox),
        nameof(WholeWordBox),
        nameof(RegularExpressionBox),
        nameof(IncludeField),
        nameof(ExcludeField),
        nameof(SearchButton),
        nameof(Status),
        nameof(Tree)
    )]
    internal void Build() {
        if (IsBuilt) {
            return;
        }

        // In the order they're read, each label just before its field, which takes its name from it. Find's labels are
        // marked again in a context of their own: these share Alt with the menu bar, so their letters differ.
        // TRANSLATORS: The field for the text to search all the files of the open folder for.
        StaticText queryLabel = new(this, _p("search page", "&Search for:"));
        QueryField = MakeField(QueryWidth);
        Problem = new StaticText(this, String.Empty, style: StaticTextStyle.Wrap);
        Problem.Hide();
        MatchCaseBox = new CheckBox(this, _p("search page", "Match &case"));
        // TRANSLATORS: Check box: finds the text only where it isn't a part of a longer word.
        WholeWordBox = new CheckBox(this, _p("search page", "Wh&ole word"));
        RegularExpressionBox = new CheckBox(this, _p("search page", "Regular e&xpression"));
        // TRANSLATORS: The field for the patterns of the only files to search, such as *.cs, with commas between them.
        StaticText includeLabel = new(this, _p("search page", "Files to &include:"));
        IncludeField = MakeField(PatternsWidth);
        // TRANSLATORS: The field for the patterns of the files not to search, with commas between them.
        StaticText excludeLabel = new(this, _p("search page", "Files to exclu&de:"));
        ExcludeField = MakeField(PatternsWidth);
        // TRANSLATORS: The button that starts the search: a verb.
        SearchButton = new Button(this, _p("search page", "Sea&rch"));
        SearchButton.Click += (_, _) => SearchRequested?.Invoke(this, EventArgs.Empty);
        Status = new StaticText(this, String.Empty, style: StaticTextStyle.Wrap);
        Status.Hide();
        StaticText resultsLabel = new(this, ResultsTitle);
        TreeCtrl tree = new(this, style: TreeCtrlStyle.HasButtons | TreeCtrlStyle.LinesAtRoot | TreeCtrlStyle.HideRoot) {
            AccessibleName = ResultsTitle,
        };
        // Files' names and lines of code.
        TextDirection.ReadLeftToRight(tree);
        tree.ItemActivated += (_, e) => {
            if (e.Item is { } item) {
                Activate(item);
            }
        };
        tree.SelectionChanged += (_, _) => {
            // Another item was selected, or this one is now.
            TakeHighlightOff();
            ShowWaitingCount();
        };
        tree.GotFocus += (_, e) => {
            e.Skip();
            // Before Windows says which item has the focus.
            if (highlighted?.Item is { } item) {
                TakeHighlightOff();
                tree.SelectItem(item);
            }
        };
        tree.LostFocus += (_, e) => {
            e.Skip();
            ShowWaitingCount();
        };

        var gap = FromDip(GapWidth);
        // What the window is too narrow for goes under the rest.
        WrapSizer row = new(Orientation.Horizontal, WrapSizerFlags.RemoveLeadingSpaces);
        row.Add(Pair(queryLabel, QueryField), ItemFlags());
        row.Add(MatchCaseBox, ItemFlags());
        row.Add(WholeWordBox, ItemFlags());
        row.Add(RegularExpressionBox, ItemFlags());
        row.Add(Pair(includeLabel, IncludeField), ItemFlags());
        row.Add(Pair(excludeLabel, ExcludeField), ItemFlags());
        row.Add(SearchButton, ItemFlags());
        BoxSizer column = new(Orientation.Vertical);
        column.Add(row, new SizerFlags().Expand().Border(Direction.Left | Direction.Top, gap));
        column.Add(Problem, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, gap));
        // How the search goes is beside the label, though made and read before it, which leaves the results more room.
        BoxSizer heading = new(Orientation.Horizontal);
        heading.Add(resultsLabel, new SizerFlags().Border(Direction.Right, 2 * gap));
        heading.Add(Status, new SizerFlags(1));
        column.Add(heading, new SizerFlags().Expand().Border(Direction.Left | Direction.Right, gap));
        column.Add(tree, new SizerFlags(1).Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, gap));
        Sizer = column;
        Tree = tree;
        Fill();
    }

    /// <summary>The user came to the page: gives the field for what to search for the focus, which the screen reader names.</summary>
    internal void FocusPage() {
        Build();
        QueryField.SetFocus();
    }

    /// <summary>
    /// Gives the field for what to search for the focus, all of its text selected, so typing replaces it.
    /// </summary>
    /// <param name="text">What to put in it; null leaves what it holds.</param>
    internal void FocusQuery(string? text) {
        Build();
        QueryField.SetFocus();
        if (text is not null) {
            QueryField.ChangeValue(text);
        }

        QueryField.SelectAll();
    }

    /// <summary>
    /// Takes Enter, pressed with no modifier anywhere but in the results, which searches. The window gives it each key
    /// from its <c>CharHook</c>, as it does the <see cref="NotificationsPane"/>.
    /// </summary>
    /// <returns>Whether the key was taken; one that wasn't goes on to the focused control.</returns>
    internal bool HandleKey(KeyCode key, KeyModifiers modifiers) {
        if (!IsBuilt || modifiers != KeyModifiers.None || key is not (KeyCode.Return or KeyCode.NumpadEnter)) {
            return false;
        }

        Window[] taking = [
            QueryField, MatchCaseBox, WholeWordBox, RegularExpressionBox, IncludeField, ExcludeField, SearchButton,
        ];
        if (!taking.Any(control => control.HasFocus)) {
            return false;
        }

        SearchRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Shows <paramref name="message"/> beside the field for what to search for; an empty one hides it.</summary>
    internal void ShowProblem(string message) {
        Build();
        ShowText(Problem, message);
    }

    /// <summary>Shows <paramref name="message"/> beside the results' label; an empty one hides it.</summary>
    internal void ShowStatus(string message) {
        Build();
        status = message;
        ShowText(Status, StatusText);
    }

    /// <summary>Shows <paramref name="message"/> after how the search goes, on the same line; an empty one takes it away.</summary>
    internal void ShowNote(string message) {
        Build();
        note = message;
        ShowText(Status, StatusText);
    }

    /// <summary>What the line above the results says: how the search goes, then the note, if there is one.</summary>
    internal string StatusText => status.Length == 0 ? note
        : note.Length == 0 ? status
        : _p("two sentences", "{0} {1}", status, note);

    /// <summary>Whether the file <paramref name="path"/>, from the folder searched, is among the files found.</summary>
    internal bool HasFile(string path, StringComparison comparison) => files.Exists(file => String.Equals(file.Path, path, comparison));

    /// <summary>
    /// The match after <paramref name="from"/> in the results' order, or before it, and whether it's on the other side of
    /// the results' end; null with no results. A file comes just before its matches; from null, it's the first match, or
    /// the last.
    /// </summary>
    internal (SearchResultNode? Match, bool IsWrapped) FindMatch(SearchResultNode? from, bool forward) {
        if (files.Count == 0) {
            return (null, false);
        }

        if (from is null) {
            return (EndOf(forward ? files[0] : files[^1], forward), false);
        }

        var step = forward ? 1 : -1;
        var file = from.File ?? from;
        var match = (from.File is null ? -1 : file.IndexOf(from)) + step;
        if (match >= 0 && match < file.Matches.Count) {
            return (file.Matches[match], false);
        }

        var next = files.IndexOf(file) + step;
        return (EndOf(files[(next + files.Count) % files.Count], forward), next < 0 || next == files.Count);

        static SearchResultNode EndOf(SearchResultNode file, bool forward) => forward ? file.Matches[0] : file.Matches[^1];
    }

    /// <summary>
    /// Selects <paramref name="node"/>, a match, in the tree, its file expanded, if it's still there. The focus stays where
    /// it is: elsewhere, the match is highlighted, silently, until the tree has it.
    /// </summary>
    internal void Select(SearchResultNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (Tree is null || !IsListed(node) || node.Item is not { } item) {
            return;
        }

        TakeHighlightOff();
        Tree.EnsureVisible(item);
        if (Tree.HasFocus) {
            Tree.SelectItem(item);
        } else if (Tree.Selection != item) {
            highlighted = node;
            Tree.SetItemDropHighlight(item, true);
        }
    }

    /// <summary>No match is highlighted anymore: one is selected, or the results go.</summary>
    private void TakeHighlightOff() {
        if (highlighted?.Item is { } item) {
            highlighted = null;
            Tree!.SetItemDropHighlight(item, false);
        }
    }

    /// <summary>
    /// Adds what a search found since its last results: each new file after the others, its matches under it, and the
    /// new matches of a file there already after its others. Only once <see cref="ClearAsync"/> is done.
    /// </summary>
    /// <param name="workspace">The workspace searched, which splits the paths.</param>
    /// <param name="found">The files and their new matches.</param>
    internal void Append(IWorkspace workspace, IReadOnlyList<SearchFileResult> found) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(found);

        Build();
        using var frozen = Tree.Freeze();
        var root = Tree.RootItem ?? Tree.AddRoot(String.Empty);
        foreach (var result in found) {
            if (!filesByPath.TryGetValue(result.Path, out var file)) {
                file = new SearchResultNode(result.Path, workspace.GetName(result.Path), workspace.GetParent(result.Path) ?? String.Empty);
                files.Add(file);
                filesByPath.Add(result.Path, file);
            }

            SearchResultNode[] added = [.. result.Matches.Select(file.Add)];
            if (file.Item is null) {
                file.Item = Tree.AppendItem(root, TextOf(file), data: file);
            } else {
                ShowCount(file);
            }

            foreach (var match in added) {
                match.Item = Tree.AppendItem(file.Item.Value, TextOf(match), data: match);
            }
        }
    }

    /// <summary>
    /// Takes the results away, a part at a time when there are many, so the window goes on taking keys; completes once
    /// the tree is empty. The focus stays where it is.
    /// </summary>
    internal async Task ClearAsync() {
        if (!IsBuilt) {
            return;
        }

        leaving.AddRange(files);
        files.Clear();
        filesByPath.Clear();
        waiting = null;
        TakeHighlightOff();
        // Another call may be at it already: each takes what is left.
        while (leaving.Count > 0 && !Tree.IsDisposed) {
            using (Tree.Freeze()) {
                // First: as the selected item goes, wxWidgets selects its neighbors one after the other, and
                // DeleteAllItems gives the tree the focus, wherever that was (wxWidgets/wxWidgets#15556).
                if (Tree.Selection is not null) {
                    Tree.Unselect();
                }

                if (leaving.Count <= RemovedAtOnce) {
                    leaving.Clear();
                    Tree.DeleteAllItems();
                    return;
                }

                // The last ones first, which takes Windows the least time.
                for (var index = leaving.Count - 1; index >= leaving.Count - RemovedAtOnce; index--) {
                    if (leaving[index].Item is { } item) {
                        Tree.DeleteItem(item);
                    }
                }

                leaving.RemoveRange(leaving.Count - RemovedAtOnce, RemovedAtOnce);
            }

            // Not Task.Yield, whose turn could come again before the keys'.
            await Task.Delay(1);
        }
    }

    /// <summary>
    /// A file's item: "Program.cs, src\App, 3 results"; a match's: "Line 12: " and the line, without its indentation.
    /// </summary>
    /// <remarks>The tree reads left to right, so no name needs a mark in Hebrew, which would stop type-ahead.</remarks>
    internal static string TextOf(SearchResultNode node) {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Match is { } match) {
            var line = match.Preview.Trim();
            return RightToLeftText.Remove(line.Length == 0
                // TRANSLATORS: {0} is the number of a line with nothing on it but spaces or tabs.
                ? _("Line {0}, blank.", match.Line)
                // TRANSLATORS: {0} is the number of the line a match was found on, {1} the line's text.
                : _("Line {0}: {1}", match.Line, line));
        }

        var count = node.Matches.Count;
        var shown = count.ToString("N0", CultureInfo.CurrentCulture);
        return RightToLeftText.Remove(node.Folder.Length == 0
            // TRANSLATORS: A file in the results of a search: {0} is its name, {1} how many matches it has.
            ? _n("{0}, {1} result", "{0}, {1} results", count, node.Name, shown)
            // TRANSLATORS: A file in the results of a search: {0} is its name, {1} the folder it's in, {2} how many
            // matches it has.
            : _n("{0}, {1}, {2} result", "{0}, {1}, {2} results", count, node.Name, node.Folder, shown));
    }

    /// <summary>Whether <paramref name="node"/> is among the results, not of an earlier search.</summary>
    private bool IsListed(SearchResultNode node) {
        var file = node.File ?? node;
        return filesByPath.TryGetValue(file.Path, out var listed) && ReferenceEquals(listed, file);
    }

    /// <summary>What Enter, or a double click, does: expands or collapses a file, and asks for a match to be opened.</summary>
    private void Activate(TreeItemId item) {
        if (Tree!.GetItemData(item) is not SearchResultNode node || !IsListed(node)) {
            return;
        }

        if (node.Match is null) {
            Tree.Toggle(item);
        } else {
            OpenRequested?.Invoke(this, node);
        }
    }

    /// <summary>Gives <paramref name="file"/>'s item the count of its matches, once the user isn't on it.</summary>
    private void ShowCount(SearchResultNode file) {
        if (Tree!.HasFocus && Tree.Selection == file.Item) {
            waiting = file;
            return;
        }

        Tree.SetItemText(file.Item!.Value, TextOf(file));
    }

    /// <summary>The user left the item they were on, or the tree: the count that waited for that is shown.</summary>
    private void ShowWaitingCount() {
        if (waiting is { } file) {
            waiting = null;
            ShowCount(file);
        }
    }

    private void ShowText(StaticText text, string message) {
        ArgumentNullException.ThrowIfNull(message);
        if (String.Equals(text.Label, message, StringComparison.Ordinal)) {
            return;
        }

        text.Label = message;
        if (message.Length > 0) {
            text.Show();
        } else {
            text.Hide();
        }

        Layout();
    }

    /// <summary>Puts <see cref="kept"/> in the fields.</summary>
    private void Fill() {
        QueryField!.ChangeValue(kept.Text);
        MatchCaseBox!.IsChecked = kept.MatchCase;
        WholeWordBox!.IsChecked = kept.WholeWord;
        RegularExpressionBox!.IsChecked = kept.RegularExpression;
        IncludeField!.ChangeValue(kept.Include);
        ExcludeField!.ChangeValue(kept.Exclude);
    }

    /// <summary>A field for code or patterns, which read left to right, <paramref name="width"/> wide.</summary>
    private TextCtrl MakeField(int width) {
        var field = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        ClipboardHandler.AttachToField(field);
        field.MinSize = new Size(FromDip(width), -1);
        return field;
    }

    /// <summary>A label and its field, which stay on one line.</summary>
    private BoxSizer Pair(StaticText label, TextCtrl field) {
        BoxSizer pair = new(Orientation.Horizontal);
        pair.Add(label, new SizerFlags().CenterVertical().Border(Direction.Right, FromDip(GapWidth)));
        pair.Add(field, new SizerFlags().CenterVertical());
        return pair;
    }

    private SizerFlags ItemFlags() => new SizerFlags().CenterVertical().Border(Direction.Right | Direction.Bottom, FromDip(GapWidth));
}
