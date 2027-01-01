using System.Diagnostics.CodeAnalysis;
using Oire.Stilion.Services.Session;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Panes;

/// <summary>
/// The Search page of the <see cref="BottomPane"/>: what to search the open folder's files for and in which of them,
/// a Search button, which Enter in any field presses, and the results in a tree (<see cref="SearchResultTree"/>). It
/// searches and opens nothing itself: <see cref="SearchRequested"/> and <see cref="SearchResultTree.OpenRequested"/> ask
/// the <see cref="Search.SearchController"/> to.
/// </summary>
/// <remarks>
/// <para>
/// Its controls are made the first time the page shows (<see cref="Build"/>), as the
/// <see cref="NotificationsPane"/>'s are; until then it only keeps what the session had in the fields
/// (<see cref="State"/>).
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class SearchPane: Panel {
    /// <summary>The page's name in the bottom pane, which the session keeps (<see cref="BottomPanePage.Name"/>).</summary>
    internal const string PageName = "search";

    /// <summary>The space around and between the controls, in device-independent pixels.</summary>
    private const int GapWidth = 6;

    /// <summary>The width of the field for what to search for, in device-independent pixels.</summary>
    private const int QueryWidth = 200;

    /// <summary>The width of the bar that moves during a search, in device-independent pixels.</summary>
    private const int BarWidth = 120;

    /// <summary>The width of a field for file patterns, in device-independent pixels.</summary>
    private const int PatternsWidth = 120;

    /// <summary>What <see cref="Status"/> says of the search; empty for nothing.</summary>
    private string status = String.Empty;

    /// <summary>What <see cref="Status"/> says after that, of the results' places; empty for nothing.</summary>
    private string note = String.Empty;

    /// <summary>What the fields hold, until they're made.</summary>
    private SearchState kept = new();

    /// <summary>Creates the page in <paramref name="parent"/>, the bottom pane, with no control yet.</summary>
    public SearchPane(Window parent) : base(parent) => Results = new SearchResultTree(this);

    /// <summary>The user asked for a search: the Search button, or Enter in a field.</summary>
    internal event EventHandler? SearchRequested;

    /// <summary>The user changed what to search for, or where: a field's text or a check box.</summary>
    internal event EventHandler? FieldsChanged;

    /// <summary>The user asked for the search under way to stop: the Search button, which is Stop then.</summary>
    internal event EventHandler? StopRequested;

    /// <summary>What the page's tab says.</summary>
    internal static string PageTitle =>
        // TRANSLATORS: A page of the panel, where all the files of the open folder are searched: a noun.
        _("Search");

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
        nameof(Bar),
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

    /// <summary>Search, or Stop while a search takes long (<see cref="ShowSearching"/>).</summary>
    internal Button? SearchButton { get; private set; }

    /// <summary>
    /// The bar that moves while a search takes long, without numbers: nobody knows how much is left. Hidden otherwise.
    /// </summary>
    internal Gauge? Bar { get; private set; }

    /// <summary>Whether a search takes long: the bar moves, and the button is Stop.</summary>
    internal bool IsSearchingShown { get; private set; }

    /// <summary>
    /// What the last search found, or that it's under way, and what to know about the results' places; hidden before the
    /// first search.
    /// </summary>
    internal StaticText? Status { get; private set; }

    /// <summary>The results, and the tree they're in.</summary>
    internal SearchResultTree Results { get; }

    /// <summary>The results' tree; another one may take its place as they're cleared (<see cref="SearchResultTree.Clear"/>).</summary>
    internal TreeCtrl? Tree => Results.Tree;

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
        nameof(Bar),
        nameof(Status)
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
        foreach (var field in (TextCtrl[])[QueryField, IncludeField, ExcludeField]) {
            field.TextChanged += (_, _) => FieldsChanged?.Invoke(this, EventArgs.Empty);
        }

        foreach (var box in (CheckBox[])[MatchCaseBox, WholeWordBox, RegularExpressionBox]) {
            box.CheckedChanged += (_, _) => FieldsChanged?.Invoke(this, EventArgs.Empty);
        }

        SearchButton = new Button(this, SearchLabel);
        SearchButton.Click += (_, _) => PressButton();
        Status = new StaticText(this, String.Empty, style: StaticTextStyle.Wrap);
        Status.Hide();
        // Never in Tab's order: it takes no focus.
        // TRANSLATORS: What a screen reader calls the bar that moves while a search goes on.
        Bar = new Gauge(this, 100) { AccessibleName = _("Search progress"), MinSize = new Size(FromDip(BarWidth), -1) };
        Bar.Hide();
        StaticText resultsLabel = new(this, SearchResultTree.Title);
        Results.Build();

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
        heading.Add(Bar, new SizerFlags().CenterVertical().Border(Direction.Right, 2 * gap));
        heading.Add(Status, new SizerFlags(1));
        column.Add(heading, new SizerFlags().Expand().Border(Direction.Left | Direction.Right, gap));
        column.Add(Results.Tree, new SizerFlags(1).Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, gap));
        Sizer = column;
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
            // As if they had typed it.
            FieldsChanged?.Invoke(this, EventArgs.Empty);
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

        if (SearchButton.HasFocus) {
            PressButton();
        } else {
            SearchRequested?.Invoke(this, EventArgs.Empty);
        }

        return true;
    }

    /// <summary>
    /// Shows that a search takes long, or no longer: the bar moves, and the button becomes Stop. The focus stays where it is,
    /// so the screen reader says the button's new name only to a user who is on it.
    /// </summary>
    internal void ShowSearching(bool isLong) {
        if (!IsBuilt || isLong == IsSearchingShown) {
            return;
        }

        IsSearchingShown = isLong;
        if (isLong) {
            // Once: Windows moves it from then on. Its value changes as it starts and stops, which a screen reader could read
            // or beep for, so only while it's hidden.
            Bar.Pulse();
            Bar.Show();
        } else {
            Bar.Hide();
            Bar.Value = 0;
        }

        SearchButton.Label = isLong ? StopLabel : SearchLabel;
        Layout();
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
        : Sentences.Join(status, note);

    // TRANSLATORS: The button that starts the search: a verb.
    private static string SearchLabel => _p("search page", "Sea&rch");

    // TRANSLATORS: The button that stops the search under way, in the place of the one that starts it: a verb.
    private static string StopLabel => _p("search page", "S&top");

    /// <summary>What the button does, pressed in any way.</summary>
    private void PressButton() => (IsSearchingShown ? StopRequested : SearchRequested)?.Invoke(this, EventArgs.Empty);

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
