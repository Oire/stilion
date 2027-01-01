using System.Globalization;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Asks for one of many items: a labeled filter box, a labeled list of what matches it, the best match first, and OK
/// and Cancel. The focus starts in the box, and the first item is always selected while it's there. Down goes into the
/// list, where the screen reader reads the items by itself; a character typed there, or Backspace, goes back to the box
/// with it. Enter in either, or a double click, chooses the selected item, and Escape cancels. Once typing pauses, how
/// many items match is said, and nothing else is.
/// </summary>
/// <remarks>
/// <para>
/// The list holds the first <see cref="MaxRows"/> matches: Windows' list box takes its rows one by one, and nobody
/// goes through more than that with the arrows. The number said is that of all the matches. More items than
/// <see cref="MaxItemsAtOnce"/> are filtered away from the GUI thread, so typing never waits for them; Enter and Down
/// don't wait either, but have the filter as it is now applied first.
/// </para>
/// <para>
/// Items may change while the dialog is open (<see cref="SetItems"/>), without a word from a screen reader. Every member
/// must be called on the GUI thread.
/// </para>
/// </remarks>
internal class FilterListDialog: Dialog {
    /// <summary>The most rows the list has, whatever the number of matches.</summary>
    internal const int MaxRows = 1_000;

    /// <summary>The most items filtered at once on the GUI thread, which takes a millisecond or two.</summary>
    internal const int MaxItemsAtOnce = 2_000;

    /// <summary>The list's smallest size unless a dialog gives its own, in device-independent pixels.</summary>
    private static readonly Size DefaultListSize = new(480, 300);

    private readonly IAnnouncer announcer;
    private readonly bool isLeftToRight;
    private IReadOnlyList<FilterListItem> items;
    private IReadOnlyList<FilterListItem> rows = [];

    /// <summary>Matches the list doesn't show yet, since the user is reading it; null for none.</summary>
    private IReadOnlyList<FilterListItem>? waiting;

    /// <summary>Stops the filtering under way off the GUI thread; null while there's none.</summary>
    private CancellationTokenSource? filtering;

    /// <summary>Whether the filter or the items changed since the filtering under way, or the last one, began.</summary>
    private bool isOutdated;

    /// <summary>Whether the user has been in the list since the filter last changed, so the selected item is their choice.</summary>
    private bool isSelectionTheUsers;

    /// <summary>Whether the number of matches is to be said once they're found.</summary>
    private bool isResultDue;

    /// <summary>Whether the user chose, or the dialog is going: the list stays as it is, with what they chose.</summary>
    private bool isDone;

    /// <summary>What was said last of the filter as it is; null for nothing yet.</summary>
    private string? saidResult;

    private IDelayTimer resultTimer = new DelayTimer();

    /// <summary>Creates the dialog over <paramref name="parent"/>, listing <paramref name="items"/> in their order.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="labels">Its texts.</param>
    /// <param name="items">The items, which must not change: <see cref="SetItems"/> gives others.</param>
    /// <param name="announcer">What says how many items match.</param>
    /// <param name="selected">The item selected at first; the first one when it's null or not listed.</param>
    /// <param name="isLeftToRight">
    /// Whether the items are names or code, which read left to right in every language (<see cref="TextDirection"/>).
    /// </param>
    /// <param name="listSize">The list's smallest size, in device-independent pixels, if not the usual one.</param>
    public FilterListDialog(
        Window parent,
        FilterListLabels labels,
        IReadOnlyList<FilterListItem> items,
        IAnnouncer announcer,
        FilterListItem? selected = null,
        bool isLeftToRight = false,
        Size? listSize = null
    ) : base(parent, (labels ?? throw new ArgumentNullException(nameof(labels))).Title) {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(announcer);

        this.items = items;
        this.announcer = announcer;
        this.isLeftToRight = isLeftToRight;

        // Each label first: a control takes its accessible name from the StaticText just before it.
        FilterLabel = new StaticText(this, labels.Filter);
        Filter = isLeftToRight ? TextDirection.MakeLeftToRight(this, () => new TextCtrl(this)) : new TextCtrl(this);
        ClipboardHandler.AttachToField(Filter);
        ListLabel = new StaticText(this, labels.List);
        List = new ListBox(this, [], style: ListBoxStyle.Single | ListBoxStyle.HorizontalScrollBar);
        List.AccessibleName = labels.ListName;
        if (isLeftToRight) {
            TextDirection.ReadLeftToRight(List);
        }

        List.MinSize = FromDip(listSize ?? DefaultListSize);
        ShowRows(items, selected);

        Filter.TextChanged += (_, _) => OnFilterChanged();
        Filter.KeyDown += (_, e) => {
            if (!HandleFilterKey(e)) {
                e.Skip();
            }
        };
        Filter.GotFocus += (_, e) => {
            e.Skip();
            ShowWaiting();
        };
        List.CharTyped += (_, e) => {
            if (!HandleListCharacter(e)) {
                e.Skip();
            }
        };
        List.GotFocus += (_, e) => {
            e.Skip();
            // Tab, or a click, can come before the matches do.
            FinishFiltering();
            // The screen reader reads the selected item now, and no number may cut in.
            isSelectionTheUsers = true;
            resultTimer.Stop();
            isResultDue = false;
            // Of an empty list it reads the name alone.
            if (rows.Count == 0 && !isDone) {
                AnnounceEmpty(ResultPriority);
            }
        };
        List.SelectionChanged += (_, e) => {
            e.Skip();
            SelectedItemChanged?.Invoke(this, EventArgs.Empty);
        };
        List.ItemDoubleClicked += (_, _) => {
            isDone = true;
            ItemChosen?.Invoke(this, EventArgs.Empty);
            EndModal(StandardId.Ok);
        };
        resultTimer.Elapsed += OnResultTimerElapsed;
        // Before the controls go: as the box does, Windows gives the list the focus.
        Destroying += (_, _) => {
            isDone = true;
            StopFiltering();
        };
        Disposed += (_, _) => resultTimer.Dispose();

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(FilterLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Filter, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(ListLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(List, new SizerFlags(1).Expand().Border(Direction.All, border));
        if (labels.Action is { } action) {
            ActionButton = new Button(this, action);
            sizer.Add(ActionButton, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Bottom, border));
        }

        var buttons = CreateStdDialogButtonSizer(DialogButtons.Ok | DialogButtons.Cancel);
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, border));
        Sizer = sizer;
        // Before wxWidgets' own handler, which would close the dialog with nothing chosen.
        OkButton = buttons.AffirmativeButton ?? throw new InvalidOperationException("The dialog has no OK button.");
        OkButton.Click += (_, e) => {
            FinishFiltering();
            if (ChosenItem is null) {
                announcer.Announce(DescribeNoMatch(), AnnouncementPriority.High);
                return;
            }

            isDone = true;
            ItemChosen?.Invoke(this, EventArgs.Empty);
            e.Skip();
        };
        Fit();
        CenterOnParent();
        Filter.SetFocus();
    }

    /// <summary>
    /// Raised once the user chose <see cref="ChosenItem"/>, just before the dialog closes: for what must be done by the
    /// time the window under it has the focus again, and the screen reader reads it.
    /// </summary>
    internal event EventHandler? ItemChosen;

    /// <summary>Raised when another item is, or may be, selected, by the user or as the list changed.</summary>
    protected event EventHandler? SelectedItemChanged;

    /// <summary>The label before the filter box, which names it.</summary>
    internal StaticText FilterLabel { get; }

    /// <summary>The filter box.</summary>
    internal TextCtrl Filter { get; }

    /// <summary>The label before the list, which names it.</summary>
    internal StaticText ListLabel { get; }

    /// <summary>The list of what matches the filter.</summary>
    internal ListBox List { get; }

    /// <summary>The button that does something with the selected item (<see cref="FilterListLabels.Action"/>), or null.</summary>
    internal Button? ActionButton { get; }

    /// <summary>The OK button, the dialog's default, which Enter presses.</summary>
    internal Button OkButton { get; }

    /// <summary>The items listed, in order: the first <see cref="MaxRows"/> matches.</summary>
    internal IReadOnlyList<FilterListItem> Rows => rows;

    /// <summary>How many items match the filter, listed or not.</summary>
    internal int MatchCount { get; private set; }

    /// <summary>Whether the list may not be the filter's yet.</summary>
    internal bool IsFiltering => filtering is not null;

    /// <summary>The item selected, or null when none is, such as when nothing matches the filter.</summary>
    public FilterListItem? ChosenItem => List.SelectedIndex is var index and >= 0 && index < rows.Count ? rows[index] : null;

    /// <summary>
    /// What says how many items match, once typing pauses (<see cref="ResultDelay"/>): WxKit's timer, or one tests fire
    /// themselves. Setting it disposes the one before.
    /// </summary>
    internal IDelayTimer ResultTimer {
        get => resultTimer;
        set {
            ArgumentNullException.ThrowIfNull(value);
            resultTimer.Elapsed -= OnResultTimerElapsed;
            resultTimer.Dispose();
            resultTimer = value;
            resultTimer.Elapsed += OnResultTimerElapsed;
        }
    }

    /// <summary>How long typing in the filter box pauses before what it left listed is said.</summary>
    protected virtual TimeSpan ResultDelay => TimeSpan.FromMilliseconds(300);

    /// <summary>How soon that is said: behind what the screen reader is saying, such as the characters typed.</summary>
    protected virtual AnnouncementPriority ResultPriority => AnnouncementPriority.Low;

    /// <summary>
    /// Whether the selected item stays selected as the filter changes, for as long as it matches; otherwise the first
    /// match is.
    /// </summary>
    protected virtual bool IsSelectionKept => false;

    /// <summary>
    /// Lists <paramref name="newItems"/> in place of the items, such as with files found meanwhile among them. Nothing is
    /// said, and an item the user went to in the list stays selected. While the user is in the list, only rows that come
    /// after its last one are added; any other change waits until they go back to the filter box. Once the user chose, or
    /// the dialog is gone, it does nothing.
    /// </summary>
    /// <param name="newItems">The items, which must not change after.</param>
    internal void SetItems(IReadOnlyList<FilterListItem> newItems) {
        ArgumentNullException.ThrowIfNull(newItems);

        if (isDone) {
            return;
        }

        items = newItems;
        ApplyFilter(isRestarted: false);
    }

    /// <summary>
    /// Lists <paramref name="newItems"/> in place of the items at once, wherever the focus is, and selects
    /// <paramref name="selected"/> if it's listed, or else the first: for what the user asked the dialog to do.
    /// </summary>
    protected void ReplaceItems(IReadOnlyList<FilterListItem> newItems, FilterListItem? selected) {
        ArgumentNullException.ThrowIfNull(newItems);

        StopFiltering();
        isOutdated = false;
        waiting = null;
        items = newItems;
        ShowRows(Find(newItems, Filter.Value, CancellationToken.None), selected);
    }

    /// <summary>
    /// Says how many items match once more, as soon as that's known, unless that is what was said last: for when items the
    /// user was told to wait for have come. Nothing is said while they're in the list, reading it.
    /// </summary>
    protected void AnnounceResultAgain() {
        if (!Filter.HasFocus || saidResult is null) {
            return;
        }

        AnnounceResultOnceKnown();
    }

    /// <summary>
    /// Those of <paramref name="candidates"/> that match <paramref name="filter"/>, never blank, in the order to list them.
    /// </summary>
    /// <remarks>
    /// Runs away from the GUI thread when there are more than <see cref="MaxItemsAtOnce"/>, so it reads nothing of the
    /// dialog's.
    /// </remarks>
    protected virtual IReadOnlyList<FilterListItem> FindMatches(
        IReadOnlyList<FilterListItem> candidates,
        string filter,
        CancellationToken cancellationToken
    ) => FuzzyMatcher.Rank(filter, candidates, static item => item.SearchedText, cancellationToken);

    /// <summary>What is said of the matches once typing pauses.</summary>
    protected virtual string DescribeResult() => MatchCount == 0
        ? DescribeNoMatch()
        // TRANSLATORS: {0} is how many files, commands or others the text typed in a list's filter box matches.
        : _n("{0} match.", "{0} matches.", MatchCount, MatchCount.ToString("N0", CultureInfo.CurrentCulture));

    /// <summary>What is said when nothing matches the filter, or nothing can be chosen.</summary>
    protected virtual string DescribeNoMatch() =>
        // TRANSLATORS: Said when no file, command or other item matches the text typed in a list's filter box.
        _("No matches.");

    /// <summary>
    /// Takes a key pressed in the filter box, or gives false for the box to have it. Down goes into the list, or says that
    /// it's empty.
    /// </summary>
    private bool HandleFilterKey(KeyEventArgs e) {
        if (e.Modifiers != KeyModifiers.None || e.KeyCode is not (KeyCode.Down or KeyCode.NumpadDown)) {
            return false;
        }

        FinishFiltering();
        if (rows.Count > 0) {
            List.SetFocus();
        } else {
            AnnounceEmpty(AnnouncementPriority.High);
        }

        return true;
    }

    /// <summary>
    /// Takes a character typed in the list, or gives false for the list to have it, which would go to an item that starts
    /// with it. It goes to the end of the filter instead, and the focus with it; Backspace takes the last one away.
    /// </summary>
    private bool HandleListCharacter(KeyEventArgs e) {
        // wxWidgets also raises this for keys that make no character, such as an arrow, with the key as its code.
        if (e.KeyCode is KeyCode.Delete or >= KeyCode.Start || e.Modifiers == KeyModifiers.Alt) {
            return false;
        }

        // One UTF-16 unit of what was typed, whatever the language. A character typed with AltGr has no modifiers.
        var character = (char)e.RawKeyCode;
        if (Char.IsControl(character) && character != '\b') {
            return false;
        }

        Filter.SetFocus();
        Filter.SetInsertionPointEnd();
        if (Char.IsSurrogate(character)) {
            // An emoji, say: wxWidgets puts its two halves together, and WxKit gives the second alone (trypsynth/wxkit#71).
            // It can't be typed from the list, but the user is in the box now, where it can.
        } else if (character != '\b') {
            Filter.AppendText(character.ToString());
        } else if (Filter.Value is { Length: > 0 } text) {
            var length = text.Length > 1 && Char.IsSurrogatePair(text, text.Length - 2) ? 2 : 1;
            Filter.Remove((text.Length - length)..text.Length);
        }

        return true;
    }

    /// <summary>What the list shows of <paramref name="item"/>, and a screen reader reads: both its texts.</summary>
    private string TextOf(FilterListItem item) => item.Detail is { Length: > 0 } detail
        ? $"{item.Text}, {(isLeftToRight ? detail : RightToLeftText.Show(detail))}"
        : item.Text;

    private void OnFilterChanged() {
        isSelectionTheUsers = false;
        waiting = null;
        isResultDue = false;
        saidResult = null;
        resultTimer.Start(ResultDelay);
        ApplyFilter(isRestarted: true);
    }

    /// <summary>
    /// Lists what matches, at once or, with many items, once it's found. <paramref name="isRestarted"/> says that the
    /// filter changed, so what's being found is of no use; items that come don't stop it, or they could for ever.
    /// </summary>
    private void ApplyFilter(bool isRestarted) {
        isOutdated = true;
        if (items.Count <= MaxItemsAtOnce || String.IsNullOrWhiteSpace(Filter.Value)) {
            FinishFiltering();
            return;
        }

        if (isRestarted) {
            StopFiltering();
        }

        if (filtering is null) {
            FilterInBackground();
        }
    }

    /// <summary>Finds what matches away from the GUI thread, and again while the items changed meanwhile, listing it each time.</summary>
    /// <remarks>Not a task nobody waits for: what it throws is reported as any event handler's.</remarks>
    private async void FilterInBackground() {
        using CancellationTokenSource source = new();
        filtering = source;
        try {
            while (isOutdated) {
                isOutdated = false;
                var (current, filter) = (items, Filter.Value);
                var found = await Task.Run(() => Find(current, filter, source.Token), source.Token);
                if (source.IsCancellationRequested) {
                    return;
                }

                if (!isOutdated) {
                    filtering = null;
                }

                ShowMatches(found);
            }
        } catch (OperationCanceledException) {
            // More was typed, or the dialog closed.
        } finally {
            if (filtering == source) {
                filtering = null;
            }
        }
    }

    private void StopFiltering() {
        filtering?.Cancel();
        filtering = null;
    }

    /// <summary>Has the list hold what matches the filter as it is now, without waiting for what's being found.</summary>
    private void FinishFiltering() {
        if (!isDone && (isOutdated || filtering is not null)) {
            StopFiltering();
            isOutdated = false;
            ShowMatches(Find(items, Filter.Value, CancellationToken.None));
        }
    }

    private IReadOnlyList<FilterListItem> Find(IReadOnlyList<FilterListItem> candidates, string filter, CancellationToken cancellationToken) =>
        String.IsNullOrWhiteSpace(filter) ? candidates : FindMatches(candidates, filter, cancellationToken);

    /// <summary>Lists <paramref name="matches"/>, or has them wait while the user is reading the list, and says how many if it's due.</summary>
    private void ShowMatches(IReadOnlyList<FilterListItem> matches) {
        if (isDone) {
            return;
        }

        if (isSelectionTheUsers && !Filter.HasFocus && !StartsWithRows(matches)) {
            waiting = matches;
            return;
        }

        waiting = null;
        ShowRows(matches, IsSelectionKept || isSelectionTheUsers ? ChosenItem : null);
        if (isResultDue) {
            AnnounceResult();
        }
    }

    /// <summary>Lists what waited for the user to leave the list, now that they're back in the filter box.</summary>
    private void ShowWaiting() {
        if (waiting is { } matches) {
            ShowMatches(matches);
        }
    }

    /// <summary>Whether <paramref name="matches"/> begin with what's listed, so the list needs none of its rows changed.</summary>
    private bool StartsWithRows(IReadOnlyList<FilterListItem> matches) =>
        matches.Count >= rows.Count && rows.SequenceEqual(matches.Take(rows.Count));

    /// <summary>
    /// Lists the first of <paramref name="matches"/>, and selects <paramref name="selected"/> if it's among them, or else
    /// the first. Rows that are there already stay, so a screen reader hears nothing of an item that's still selected.
    /// </summary>
    private void ShowRows(IReadOnlyList<FilterListItem> matches, FilterListItem? selected) {
        MatchCount = matches.Count;
        IReadOnlyList<FilterListItem> next = matches.Count <= MaxRows ? matches : [.. matches.Take(MaxRows)];
        // The list box would draw itself again for each row: 150 ms for the most of them, rather than 4.
        using var freeze = List.Freeze();
        if (rows.Count > 0 && StartsWithRows(next)) {
            if (next.Count > rows.Count) {
                List.Append(next.Skip(rows.Count).Select(TextOf));
            }
        } else {
            List.Set(next.Select(TextOf));
        }

        rows = next;
        if (rows.Count > 0) {
            var index = Math.Max(0, selected is null ? 0 : IndexOf(selected));
            if (List.SelectedIndex != index) {
                SelectRow(index);
            }
        }

        // Selecting from code raises no event of the list's.
        SelectedItemChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects the row at <paramref name="index"/> and scrolls to it, silently unless the list has the focus.</summary>
    /// <remarks>
    /// Windows' list box tells screen readers that the row it selects has the focus, wherever the focus is, but only while
    /// it's visible. So its style says it isn't for as long as that takes, which draws nothing and tells nobody.
    /// </remarks>
    private void SelectRow(int index) {
        if (List.HasFocus) {
            List.SelectedIndex = index;
            List.EnsureVisible(index);
            return;
        }

        var style = InteropMethods.GetWindowLongPtr(List.NativeHandle, NativeWindowStyle.GwlStyle);
        InteropMethods.SetWindowLongPtr(List.NativeHandle, NativeWindowStyle.GwlStyle, style & ~NativeWindowStyle.WsVisible);
        List.SelectedIndex = index;
        InteropMethods.SetWindowLongPtr(List.NativeHandle, NativeWindowStyle.GwlStyle, style);
        List.EnsureVisible(index);
        List.Refresh();
    }

    private int IndexOf(FilterListItem item) {
        for (var index = 0; index < rows.Count; index++) {
            if (rows[index] == item) {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Typing in the filter box paused: says how many items match, at once or as soon as that's known.</summary>
    private void OnResultTimerElapsed(object? sender, EventArgs e) => AnnounceResultOnceKnown();

    private void AnnounceResultOnceKnown() {
        if (isDone) {
            return;
        }

        if (filtering is null) {
            AnnounceResult();
        } else {
            isResultDue = true;
        }
    }

    /// <summary>The user went for the list, and nothing is in it: says so each time, in place of the result still due.</summary>
    private void AnnounceEmpty(AnnouncementPriority priority) {
        resultTimer.Stop();
        isResultDue = false;
        saidResult = DescribeResult();
        announcer.Announce(saidResult, priority);
    }

    private void AnnounceResult() {
        isResultDue = false;
        var result = DescribeResult();
        if (!String.Equals(result, saidResult, StringComparison.Ordinal)) {
            saidResult = result;
            announcer.Announce(result, ResultPriority);
        }
    }
}
