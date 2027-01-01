using Oire.Stilion.Coloring;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui;

/// <summary>
/// The open documents, each an <see cref="EditorPage"/> on a tab of a <see cref="Notebook"/>, its
/// label the document's name with <c>*</c> before it when it's modified. With no document open, an
/// empty area takes the notebook's place and says how to open one.
/// </summary>
/// <remarks>
/// <para>
/// The focus stays in the editor of the current tab: a tab chosen with Ctrl+Tab, the Window menu or
/// the mouse gives its editor the focus, which a screen reader announces by the editor's name, the
/// document's. Closing a tab gives the focus to the editor used before it, or to the empty area
/// when it was the last.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class EditorTabs: Panel {
    private readonly GrammarCatalog catalog;
    private ThemeColors theme;
    private EditorFont textFont = EditorFont.Default;
    private readonly List<EditorPage> pages = [];
    private readonly List<EditorPage> recentlyUsed = [];
    private readonly Dictionary<EditorPage, string> labels = [];

    /// <summary>The pages whose closing asks, or saves, now (<see cref="CloseAsync"/>).</summary>
    private readonly HashSet<EditorPage> closing = [];
    private EditorPage? current;

    /// <summary>Creates the tabs in <paramref name="parent"/>, with no document open.</summary>
    /// <param name="parent">The window the tabs fill.</param>
    /// <param name="catalog">Where each page's grammars come from.</param>
    /// <param name="theme">The theme each page is colored with.</param>
    public EditorTabs(Window parent, GrammarCatalog catalog, ThemeColors theme) : base(parent) {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(theme);

        this.catalog = catalog;
        this.theme = theme;
        AskToSave = name => SaveChangesDialog.Ask(this, name);

        Book = new Notebook(this);
        TextDirection.ReadLeftToRight(Book);
        EmptyArea = new Panel(this);
        // TRANSLATORS: {0} is the shortcut of New, such as Ctrl+N, {1} that of Open.
        EmptyMessage = _(
            "No file is open. Press {0} for a new file, or {1} to open one.",
            KeyNames.Show("Ctrl+N"),
            KeyNames.Show("Ctrl+O")
        );
        StaticText message = new(EmptyArea, EmptyMessage);
        // Nothing in it takes the focus, so the panel does, and a screen reader reads its name.
        EmptyArea.AccessibleName = EmptyMessage;
        BoxSizer emptySizer = new(Orientation.Vertical);
        emptySizer.Add(message, new SizerFlags().Border(Direction.All, FromDip(12)));
        EmptyArea.Sizer = emptySizer;

        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(Book, new SizerFlags(1).Expand());
        sizer.Add(EmptyArea, new SizerFlags(1).Expand());
        Sizer = sizer;
        ShowEmptyArea(true);

        // A tab the user clicked, which takes the focus from the editor: it goes to the tab's editor.
        // A tab chosen with the arrows in the focused tab strip leaves the focus there, so the user
        // can go on through the tabs, and Tab goes on to the editor. The tabs' own changes go through
        // Select, which raises no event.
        Book.PageChanged += (_, e) => {
            e.Skip();
            FollowSelection();
            if (IsLeftButtonDown) {
                current?.Editor.SetFocus();
            }
        };
    }

    /// <summary>
    /// Whether the left mouse button is down as of the message the GUI thread took last: a tab
    /// clicked, rather than chosen with the keyboard; tests set the thread's keyboard state.
    /// </summary>
    private static bool IsLeftButtonDown => NativeMethods.GetKeyState(VirtualKey.LeftButton) < 0;

    /// <summary>Raised after another page became current, or none did, the last having closed.</summary>
    public event EventHandler? CurrentChanged;

    /// <summary>
    /// Raised after a page was added or closed, or after a tab's label changed: what the Window menu
    /// lists.
    /// </summary>
    public event EventHandler? PagesChanged;

    /// <summary>Raised after a page was added, with the page, before it's made current.</summary>
    public event EventHandler<EditorPage>? PageAdded;

    /// <summary>Raised after each edit of any page's text; the sender is the page.</summary>
    public event EventHandler<EditedEventArgs>? PageEdited;

    /// <summary>
    /// The theme every page is colored with. Setting it colors every page again in it, leaving the
    /// text, the selection, the undo history and the modified flag of each alone.
    /// </summary>
    internal ThemeColors Theme {
        get => theme;
        set {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, theme)) {
                return;
            }

            theme = value;
            foreach (var page in pages) {
                page.Theme = value;
            }
        }
    }

    /// <summary>
    /// The font every page's text is shown in (<see cref="EditorPage.TextFont"/>). Setting it puts it
    /// on every page, leaving the text, the selection, the undo history and the modified flag alone.
    /// </summary>
    internal EditorFont TextFont {
        get => textFont;
        set {
            ArgumentNullException.ThrowIfNull(value);
            textFont = value;
            foreach (var page in pages) {
                page.TextFont = value;
            }
        }
    }

    /// <summary>The notebook the pages are the tabs of.</summary>
    internal Notebook Book { get; }

    /// <summary>What shows when no document is open, and takes the focus then.</summary>
    internal Panel EmptyArea { get; }

    /// <summary>What <see cref="EmptyArea"/> says: how to open a file.</summary>
    internal string EmptyMessage { get; }

    /// <summary>The pages, in the order of their tabs.</summary>
    internal IReadOnlyList<EditorPage> Pages => pages;

    /// <summary>The pages, the one used last first: the current one, then the one before it, and so on.</summary>
    internal IReadOnlyList<EditorPage> RecentlyUsed => recentlyUsed;

    /// <summary>How many documents are open.</summary>
    internal int Count => pages.Count;

    /// <summary>The page whose tab shows, or null when no document is open.</summary>
    internal EditorPage? Current => current;

    /// <summary>
    /// Asks whether to save the document named so before its tab closes; tests replace it, since the
    /// dialog waits for the user.
    /// </summary>
    internal Func<string, SaveChangesAnswer> AskToSave { get; set; }

    /// <summary>
    /// Saves a page's document, saying whether it was saved; the window sets it. Without it, Save
    /// keeps the tab open.
    /// </summary>
    internal Func<EditorPage, Task<bool>>? Save { get; set; }

    /// <summary>
    /// Adds a page for a new untitled document, named "Untitled" and the lowest number no other
    /// untitled document has, and makes it current, with the focus in its editor.
    /// </summary>
    internal EditorPage AddUntitled() {
        var page = Add();
        Select(page);
        return page;
    }

    /// <summary>
    /// Adds a page, untitled and empty, named as <see cref="AddUntitled"/> names it, on a tab after
    /// the others, without making it current, unless it's the only one: the caller gives it its
    /// document, then calls <see cref="Select"/>.
    /// </summary>
    internal EditorPage Add() => Insert(pages.Count);

    /// <summary>
    /// Adds a page as <see cref="Add"/> does, on a tab at <paramref name="index"/>, the tabs from there
    /// on moving one place along, without making it current, unless it's the only one: the session's
    /// tabs restored behind the current one, with the window shown (<see cref="MainWindow.RestoreAsync"/>).
    /// </summary>
    /// <param name="index">Where the tab goes, from 0 to <see cref="Count"/>.</param>
    internal EditorPage Insert(int index) {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, pages.Count);

        return Insert(index, MakePage());
    }

    /// <summary>
    /// Makes a page that is on no tab, hidden, as large as the current one: a large text is put into it before it's shown
    /// (<see cref="EditorPage.FillAsync"/>). The caller puts it on a tab (<see cref="Insert(Int32, EditorPage)"/>,
    /// <see cref="Replace"/>), or destroys it.
    /// </summary>
    internal EditorPage CreatePage() {
        var page = MakePage();
        page.Hide();
        // Lines that wrap are laid out for this width, and would all be again for another.
        page.Size = current?.Size ?? Book.ClientSize;
        page.Layout();
        return page;
    }

    private EditorPage MakePage() => new(Book, catalog, theme) {
        UntitledName = NextUntitledName(),
        TextFont = textFont,
        BeforePiece = () => BeforePiece?.Invoke(),
    };

    /// <summary>Called before each piece of a text goes into any page (<see cref="EditorPage.BeforePiece"/>), for tests.</summary>
    internal Action? BeforePiece { get; set; }

    /// <summary>
    /// Puts <paramref name="page"/>, which <see cref="CreatePage"/> made, on a tab at <paramref name="index"/>, as
    /// <see cref="Insert(Int32)"/> does a new one.
    /// </summary>
    internal EditorPage Insert(int index, EditorPage page) {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, pages.Count);
        ArgumentNullException.ThrowIfNull(page);

        // They may have changed since it was made.
        if (!ReferenceEquals(page.Theme, theme)) {
            page.Theme = theme;
        }

        page.TextFont = textFont;
        if (page.Document.IsUntitled && pages.Any(other => other.Document.IsUntitled && other.UntitledName == page.UntitledName)) {
            page.UntitledName = NextUntitledName();
        }

        page.Edited += OnPageEdited;
        pages.Insert(index, page);
        labels[page] = LabelOf(page);
        Book.InsertPage(index, page, labels[page], false, -1);
        if (pages.Count == 1) {
            ShowEmptyArea(false);
        }

        // Adding the first page shows it.
        FollowSelection();
        PageAdded?.Invoke(this, page);
        PagesChanged?.Invoke(this, EventArgs.Empty);
        return page;
    }

    /// <summary>
    /// Puts <paramref name="page"/>, which <see cref="CreatePage"/> made, in the place of <paramref name="replaced"/>, which
    /// closes without asking, and makes it current, with the focus in its editor.
    /// </summary>
    internal void Replace(EditorPage replaced, EditorPage page) {
        var index = IndexOf(replaced);
        // The two are never both seen.
        using (Book.Freeze()) {
            Insert(index, page);
            Select(page);
            Remove(replaced, moveFocus: false);
        }
    }

    /// <summary>Makes <paramref name="page"/> current, shows its tab, and gives its editor the focus.</summary>
    internal void Select(EditorPage page) {
        var index = IndexOf(page);
        if (Book.SelectedIndex != index) {
            Book.SelectedIndex = index;
        }

        FollowSelection();
        page.Editor.SetFocus();
    }

    /// <summary>
    /// The page holding the file <paramref name="path"/> in a workspace of <paramref name="kind"/>,
    /// or null when it isn't open.
    /// </summary>
    internal EditorPage? Find(WorkspaceKind kind, string path) {
        ArgumentNullException.ThrowIfNull(path);

        return pages.FirstOrDefault(page => page.Document.IsFile(kind, path));
    }

    /// <summary>
    /// Closes <paramref name="page"/>'s tab. When its document is modified, first asks whether to
    /// save it: Cancel, or Escape, keeps the tab, and so does a save that didn't happen; a save after
    /// which the document is modified still, typed into while it was written, asks again. The editor
    /// used before it becomes current and, when <paramref name="moveFocus"/>, takes the focus, or the
    /// empty area when it was the last. A tab kept takes the focus either way.
    /// </summary>
    /// <param name="page">The page to close.</param>
    /// <param name="moveFocus">
    /// Whether the page that becomes current takes the focus: false when the caller closes several
    /// and puts the focus somewhere itself, so it doesn't pass through each editor in turn.
    /// </param>
    /// <returns>Whether the tab closed.</returns>
    internal async Task<bool> CloseAsync(EditorPage page, bool moveFocus = true) {
        IndexOf(page);
        if (page.Document.IsModified) {
            closing.Add(page);
            try {
                var isDecided = false;
                // The page may have closed while the dialog or the save waited.
                while (!isDecided && pages.Contains(page) && page.Document.IsModified) {
                    switch (AskToSave(page.DocumentName)) {
                        case SaveChangesAnswer.Save:
                            if (Save is null || !await Save(page)) {
                                FocusCurrent();
                                return false;
                            }

                            // Edits typed while the file was written leave it modified: asked again.
                            break;
                        case SaveChangesAnswer.DontSave:
                            isDecided = true;
                            break;
                        default:
                            FocusCurrent();
                            return false;
                    }
                }
            } finally {
                closing.Remove(page);
            }

            if (!pages.Contains(page)) {
                return true;
            }
        }

        Remove(page, moveFocus);
        return true;
    }

    /// <summary>
    /// Whether closing <paramref name="page"/> is asking whether to save it, or saving it, now
    /// (<see cref="CloseAsync"/>): the answer decides, so the document doesn't save itself meanwhile.
    /// </summary>
    internal bool IsClosing(EditorPage page) => closing.Contains(page);

    /// <summary>
    /// Puts the pages in <paramref name="order"/>, the one used last first, as the session kept them,
    /// for Ctrl+Tab in most-recently-used order: the current page first whatever the order says, the
    /// pages it leaves out after the others, in their order before. Nothing is selected or focused.
    /// </summary>
    internal void RestoreRecentlyUsed(IEnumerable<EditorPage> order) {
        ArgumentNullException.ThrowIfNull(order);

        List<EditorPage> restored = [.. order.Where(page => pages.Contains(page)).Distinct()];
        restored.AddRange(recentlyUsed.Where(page => !restored.Contains(page)));
        if (current is { } shown) {
            restored.Remove(shown);
            restored.Insert(0, shown);
        }

        recentlyUsed.Clear();
        recentlyUsed.AddRange(restored);
    }

    /// <summary>
    /// Closes <paramref name="page"/>'s tab without asking, its changes lost, and without moving the
    /// focus, unless it's in the page: for a file the explorer deleted, while the explorer has the
    /// focus. The page used before it becomes current, or the empty area shows when it was the last.
    /// </summary>
    internal void CloseKeepingFocus(EditorPage page) {
        IndexOf(page);
        var hasFocus = Window.FindFocus() is { } focused && (ReferenceEquals(focused, page) || ReferenceEquals(focused, page.Editor));
        Remove(page, moveFocus: hasFocus);
    }

    /// <summary>Gives the focus to the current page's editor, or to the empty area when no document is open.</summary>
    internal void FocusCurrent() {
        if (current is { } page) {
            page.Editor.SetFocus();
        } else {
            EmptyArea.SetFocus();
        }
    }

    /// <summary>
    /// Puts <paramref name="page"/>'s name, with <c>*</c> before it when it's modified, on its tab,
    /// unless the tab says that already.
    /// </summary>
    internal void ShowLabel(EditorPage page) {
        var label = LabelOf(page);
        if (String.Equals(labels[page], label, StringComparison.Ordinal)) {
            return;
        }

        labels[page] = label;
        Book.SetPageText(IndexOf(page), label);
        PagesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The label of <paramref name="page"/>'s tab: its name, with <c>*</c> before it when it's modified,
    /// and "(deleted)" after it when its file was deleted from the explorer (<see cref="Document.ShownName"/>).
    /// </summary>
    internal static string LabelOf(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        // Without a mark: the tabs read left to right.
        var name = RightToLeftText.Remove(page.Document.ShownName);
        return page.Document.IsModified ? "*" + name : name;
    }

    /// <summary>"Untitled" and the lowest number from 1 that no open untitled document has.</summary>
    internal string NextUntitledName() {
        HashSet<string> taken = pages
            .Where(page => page.Document.IsUntitled)
            .Select(page => page.UntitledName)
            .ToHashSet(StringComparer.Ordinal);
        for (var number = 1; ; number++) {
            // TRANSLATORS: The name of a new file until it's saved; {0} is a number.
            var name = _("Untitled {0}", number);
            if (!taken.Contains(name)) {
                return name;
            }
        }
    }

    /// <summary>The index of <paramref name="page"/>'s tab.</summary>
    /// <exception cref="ArgumentException">The page isn't one of these tabs.</exception>
    private int IndexOf(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var index = pages.IndexOf(page);
        return index >= 0 ? index : throw new ArgumentException("The page isn't one of these tabs.", nameof(page));
    }

    /// <summary>
    /// Takes the page the notebook shows for current: it becomes the most recently used, and
    /// <see cref="CurrentChanged"/> is raised when it's another than before.
    /// </summary>
    private void FollowSelection() {
        var selection = Book.SelectedIndex;
        var shown = selection >= 0 && selection < pages.Count ? pages[selection] : null;
        if (shown is not null) {
            recentlyUsed.Remove(shown);
            recentlyUsed.Insert(0, shown);
        }

        if (ReferenceEquals(shown, current)) {
            return;
        }

        current = shown;
        CurrentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Takes <paramref name="page"/>'s tab away and destroys the page, after making the page used
    /// before it current, which takes the focus if <paramref name="moveFocus"/>; shows the empty area
    /// when it was the last, which takes the focus likewise.
    /// </summary>
    private void Remove(EditorPage page, bool moveFocus = true) {
        recentlyUsed.Remove(page);
        if (ReferenceEquals(page, current)) {
            if (recentlyUsed.Count > 0 && moveFocus) {
                // First, so the focus goes from one editor to the other and never falls between.
                Select(recentlyUsed[0]);
            } else if (recentlyUsed.Count > 0) {
                // A focus outside the notebook stays there, but one in the page closing would go to the
                // page shown next, as wxNotebook moves it, unless the notebook is hidden: closing every
                // tab, it would pass through each editor in turn, and a screen reader read each.
                Book.Show(false);
                Book.SelectedIndex = IndexOf(recentlyUsed[0]);
                Book.Show(true);
            } else {
                ShowEmptyArea(true);
                if (moveFocus) {
                    EmptyArea.SetFocus();
                }
            }
        }

        page.Edited -= OnPageEdited;
        pages.Remove(page);
        labels.Remove(page);
        // WxKit's Destroy takes the page from the notebook first. The page isn't the one shown,
        // unless it was the last, so the notebook shows the same page, or none, and raises nothing.
        page.Destroy();
        FollowSelection();
        PagesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows the empty area in the notebook's place, or the notebook in its place.</summary>
    private void ShowEmptyArea(bool show) {
        Book.Show(!show);
        EmptyArea.Show(show);
        Layout();
    }

    /// <summary>After an edit of a page: passes it on, and puts <c>*</c> on the tab once the document is modified.</summary>
    private void OnPageEdited(object? sender, EditedEventArgs e) {
        if (sender is not EditorPage page) {
            return;
        }

        ShowLabel(page);
        PageEdited?.Invoke(page, e);
    }
}
