using System.Reflection;
using System.Text.RegularExpressions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Documents;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.Ignoring;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Notifications;
using Oire.Stilion.Search;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;
using EngineCodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Ui;

/// <summary>
/// Stilion's main window: the menus built from its <see cref="CommandCatalog"/>, the
/// <see cref="ExplorerPane"/> on the left once a folder is open, the open documents in
/// <see cref="EditorTabs"/> filling the rest, the two in a <see cref="PaneSplitter"/>, the
/// <see cref="Panes.BottomPane"/> under the documents once the user shows it, in a
/// second one, F6 and Shift+F6 moving between them
/// (<see cref="PaneNavigator"/>), and the native status bar with the fields of
/// <see cref="StatusBarField"/>, for the current document. Its title is <c>&lt;file&gt; - Stilion</c>,
/// with <c>*</c> before a modified file's name, as Notepad shows it, the folder's name between them
/// once one is open, and Stilion alone with no document open.
/// </summary>
/// <remarks>
/// <para>
/// It announces through <see cref="Announcer"/>: the app's one <see cref="PrismAnnouncer"/> first,
/// then a <see cref="LiveRegionAnnouncer"/> over a <see cref="LiveRegion"/> of its own.
/// </para>
/// <para>
/// A window shows one folder at most: opening another closes its tabs first, asking to save those
/// with changes, and File, New Window opens another window for a second folder.
/// </para>
/// <para>
/// With a <see cref="Session"/>, exiting never asks: closing the last window, and File, Exit, back up
/// every unsaved tab and the session, which the next start restores (<see cref="RestoreAsync"/>).
/// Closing a window while another stays open asks first whether to save its modified tabs, with Save
/// All, Don't Save and Cancel, since its session isn't kept; so does closing a window with no session.
/// File, Close Window (Alt+F4), the title bar's close button and the system menu's Close all close it
/// this way.
/// </para>
/// <para>
/// The status bar changes a field only when its text changes, and the line and column only when
/// the insertion point moves to another one, at idle time: a screen reader may announce each
/// change. The line and column are the file's (<see cref="EditorPage.Lines"/>), never RichEdit's
/// display lines, which count wrapped lines and soft line breaks too. Every member must be called
/// on the GUI thread.
/// </para>
/// </remarks>
internal sealed class MainWindow: Frame, INotificationWindow {
    /// <summary>
    /// The size the window opens at, in device-independent pixels, unless the session restores its own.
    /// </summary>
    private static readonly Size InitialSize = new(900, 650);

    /// <summary>
    /// The space beside a status bar field's text, and the width of one empty for now, in device-independent pixels.
    /// </summary>
    private const int FieldGap = 10;

    private readonly AppFolders folders;
    private readonly SettingsService settings;
    private readonly Func<LiveRegion, IAnnouncer> createAnnouncer;
    private readonly AssociationService associations;
    private readonly GrammarCatalog catalog;
    private readonly ThemeCatalog themes;
    private readonly UpdateController? updates;
    private readonly ILogger logger = Log.ForContext<MainWindow>();
    private readonly string[] shownFields = new string[Enum.GetValues<StatusBarField>().Length];

    /// <summary>
    /// The tabs restored from their backups whose files haven't been checked on disk yet, which may
    /// have changed, or gone, since: none saves itself until its check is done.
    /// </summary>
    private readonly HashSet<EditorPage> notCheckedYet = [];

    private (int Line, int Column) shownPosition = (-1, -1);

    /// <summary>
    /// The language each open document's name gave it as the languages started changing
    /// (<see cref="OnLanguagesChanging"/>); null the rest of the time.
    /// </summary>
    private Dictionary<EditorPage, CodeLanguage?>? languagesBefore;

    /// <summary>Whether the user answered the question before the window closes, which mustn't come again.</summary>
    private bool isCloseConfirmed;

    /// <summary>Whether the question before the window closes is coming or being asked now.</summary>
    private bool isConfirmingClose;

    /// <summary>
    /// Whether <see cref="ConfirmCloseAsync"/> is asking about, or saving, the window's tabs, or has
    /// closed the window: its files don't save themselves meanwhile, so Don't Save means it.
    /// </summary>
    private bool isHoldingForClose;

    /// <summary>
    /// Creates the window with one new untitled document, announcing through <paramref name="prism"/> first.
    /// </summary>
    /// <param name="folders">The app's folders, which Help opens.</param>
    /// <param name="settings">The settings, read as they're needed, such as Ctrl+Tab's order.</param>
    /// <param name="prism">The app's one announcer through prism.</param>
    /// <param name="associations">Which files open in Stilion, which Settings shows and changes.</param>
    /// <param name="grammars">
    /// The app's one catalog of languages (<see cref="CreateGrammars"/>), which every window shares; a
    /// catalog of the window's own when null.
    /// </param>
    /// <param name="notifications">
    /// The app's one center of notifications, which every window lists; one of the window's own, with no
    /// Windows notifications, when null.
    /// </param>
    /// <param name="updates">
    /// The app's updates; null for a copy that never looks for any, such as one run apart (<c>--instance</c>).
    /// </param>
    /// <param name="ripgrep">What finds ripgrep, and downloads it when the user asks; one of the window's own when null.</param>
    public MainWindow(
        AppFolders folders,
        SettingsService settings,
        PrismAnnouncer prism,
        AssociationService associations,
        GrammarCatalog? grammars = null,
        NotificationCenter? notifications = null,
        UpdateController? updates = null,
        RipgrepController? ripgrep = null
    )
        : this(folders, settings, AnnouncerFor(prism), associations, grammars, notifications, updates, ripgrep) { }

    /// <summary>
    /// The app's announcer for a window, made of its live region: <paramref name="prism"/> first, and
    /// what <paramref name="createFallback"/> makes of the live region, the window's
    /// <see cref="LiveRegionAnnouncer"/> unless a test gives its own, only when prism has no screen
    /// reader (<see cref="CompositeAnnouncer"/>).
    /// </summary>
    internal static Func<LiveRegion, IAnnouncer> AnnouncerFor(
        PrismAnnouncer prism,
        Func<LiveRegion, IAnnouncer>? createFallback = null
    ) {
        ArgumentNullException.ThrowIfNull(prism);

        return region => new CompositeAnnouncer(prism, createFallback?.Invoke(region) ?? new LiveRegionAnnouncer(region));
    }

    /// <summary>
    /// The catalog of languages the app's windows share, over the grammars folder of
    /// <paramref name="folders"/>, or over none when it couldn't be made, which is logged: then
    /// nothing can be imported.
    /// </summary>
    internal static GrammarCatalog CreateGrammars(AppFolders folders) {
        ArgumentNullException.ThrowIfNull(folders);

        string? grammarsFolder;
        try {
            grammarsFolder = folders.Grammars;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            Log.ForContext<MainWindow>().Warning(error, "Unable to create the grammars folder");
            grammarsFolder = null;
        }

        return new GrammarCatalog(grammarsFolder);
    }

    /// <summary>
    /// Creates the window with one new untitled document, announcing through what
    /// <paramref name="createAnnouncer"/> makes of the window's live region, so tests capture the
    /// announcements, and coloring through <paramref name="grammars"/>, which the windows it opens
    /// share, or a catalog of its own when null (<see cref="CreateGrammars"/>), as with
    /// <paramref name="notifications"/> and <paramref name="ripgrep"/>. Settings shows and changes
    /// <paramref name="associations"/>, which a test makes of its own. It never looks for updates when
    /// <paramref name="updates"/> is null.
    /// </summary>
    internal MainWindow(
        AppFolders folders,
        SettingsService settings,
        Func<LiveRegion, IAnnouncer> createAnnouncer,
        AssociationService associations,
        GrammarCatalog? grammars = null,
        NotificationCenter? notifications = null,
        UpdateController? updates = null,
        RipgrepController? ripgrep = null
    )
        : base(null, App.Name) {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(createAnnouncer);
        ArgumentNullException.ThrowIfNull(associations);

        this.folders = folders;
        this.settings = settings;
        this.createAnnouncer = createAnnouncer;
        this.associations = associations;
        this.updates = updates;
        BringForward = BringToFront;
        ShowAboutBox = info => AboutBox.Show(info, this);
        ChooseThemeFile = AskForThemeFile;
        ChooseLanguageFile = AskForLanguageFile;
        ChooseFolder = AskForFolder;
        AskToSaveWindow = names => SaveChangesDialog.AskForWindow(this, names);
        Size = FromDip(InitialSize);
        WindowIcon.Give(this);

        // Filled once the tabs and the switcher its commands run are there (AddCommands).
        Commands = new CommandCatalog();
        catalog = grammars ?? CreateGrammars(folders);
        themes = new ThemeCatalog(catalog, ThemesFolder(folders));
        // It shows nothing, so it stays out of the sizer.
        Announcer = createAnnouncer(new LiveRegion(this));
        // The explorer on the left, the tabs on the right, over the bottom pane; the sashes between
        // them move with the mouse, and with View, Wider Side Bar and Narrower Side Bar, Taller Panel
        // and Shorter Panel.
        // A quarter of the window at first; 225 is that of the width it opens at.
        Splitter = new PaneSplitter(this, Direction.Left, defaultShare: 4, fallbackSize: 225);
        // Before the tabs, so Tab goes from it to them, as it's on their left. Hidden until a folder opens.
        Explorer = new ExplorerPane(Splitter, Announcer, settings) {
            OpenFile = async (workspace, path) => await OpenFileAsync(workspace, path),
        };
        Recent = new RecentHistory(settings);
        // A third at first; 200 is about that of the height the window opens at.
        PanelSplitter = new PaneSplitter(Splitter, Direction.Bottom, defaultShare: 3, fallbackSize: 200);
        Tabs = new EditorTabs(PanelSplitter, catalog, themes.Choose(settings.Current.Appearance, ReadSystemTheme())) {
            TextFont = EditorFont.From(settings.Current.Editor),
        };
        // After the tabs, so Tab goes from them to it. Hidden until the user or the session shows it.
        BottomPane = new BottomPane(PanelSplitter);
        PanelSplitter.PaneShowing += (_, _) => BottomPane.BuildCurrent();
        Notifications = notifications ?? new NotificationCenter();
        Notifications.Add(this);
        RipgrepController = ripgrep ?? new RipgrepController(new ToolDownloader(folders), Notifications);
        NotificationsPane = new NotificationsPane(BottomPane, Notifications, this, Announcer);
        BottomPane.Add(new BottomPanePage(
            NotificationsPane.PageName,
            NotificationsPane.PageTitle,
            NotificationsPane,
            NotificationsPane.FocusPage,
            NotificationsPane.Build
        ));
        SearchPane = new SearchPane(BottomPane);
        BottomPane.Add(new BottomPanePage(
            SearchPane.PageName,
            SearchPane.PageTitle,
            SearchPane,
            SearchPane.FocusPage,
            SearchPane.Build
        ));
        Search = new SearchController(this, SearchPane);
        QuickOpen = new QuickOpenController(this);
        PanelSplitter.SetPanes(Tabs, BottomPane);
        Splitter.SetPanes(PanelSplitter, Explorer);
        NavigatedPane editorPane = new(Tabs, Tabs.FocusCurrent);
        // F6 goes from the explorer to the editor, then to the bottom pane.
        Navigator = new PaneNavigator(
            [
                new NavigatedPane(Explorer, Explorer.Tree.SetFocus),
                editorPane,
                new NavigatedPane(BottomPane, BottomPane.FocusCurrent),
            ],
            editorPane,
            Announcer
        );
        // The setting is the default for each new tab, the first one included.
        Tabs.PageAdded += (_, page) => {
            // One a large file was put into wraps already, as it should: changing it would lay all of it out again.
            if (page.Editor.LastPosition == 0) {
                page.IsWordWrapped = this.settings.Current.Editor.WordWrap;
            }

            // Pages are added once the catalog is filled, from the first untitled one on.
            page.EditorContextMenu = new EditorContextMenu(page.Editor, Commands);
            page.ClipboardHandler.ShowInUse = () => ShowError(FailureMessages.ClipboardInUse);
            // Lines Tab and Shift+Tab change through TOM, which screen readers don't echo.
            page.Indenter.Announce = message => Announcer.Announce(message, AnnouncementPriority.Medium);
        };
        ChooseLanguage = current => LanguageDialog.Ask(this, catalog, current, Announcer, RemoveLanguage);
        UndoAnnouncer = new UndoAnnouncer(Announcer);
        Documents = new DocumentService(this, Tabs, Announcer, settings) { ShowMessage = ShowMessage };
        Documents.Openings.GiveFocusBack = focused => {
            if (IsOpen) {
                FocusAgain(focused);
            }
        };
        Tabs.Save = Documents.SaveAsync;
        // The documents of the files the explorer renames or deletes follow them.
        Explorer.ItemRenamed = Documents.FollowRename;
        Explorer.ItemDeleted = Documents.FollowDelete;
        // Through the documents', which tests replace through ShowError.
        Explorer.ShowError = message => Documents.ShowError(message);
        // What the window must say or ask about a file changed on disk waits until it's the active
        // window, with no dialog of its own over it. The open folder's files follow its explorer's watch.
        DiskWatcher = new DiskChangeWatcher(Tabs, Documents, Notifications, this) { CanTellNow = () => IsActive };
        // An automatic save that found its file changed or gone wrote nothing: the user is told or asked.
        Documents.CheckOnDisk = page => DiskWatcher.CheckFilesAsync([page]);
        // A save by hand asks before writing over a file changed on disk whose question waits, as in a
        // tab in the background that Save All or closing the window saves.
        Documents.HasDiskQuestion = DiskWatcher.HasQuestion;
        Explorer.ChangesOnDisk = async (workspace, changes) => {
            QuickOpen.Files.NoteChanges(workspace);
            await DiskWatcher.ApplyChangesAsync(workspace, changes);
        };
        // Files save themselves as the settings say, never while a question about one waits, nor while
        // the explorer moves files about, nor before a tab restored from its backup has had its file
        // checked on disk, nor while the window asks whether to save its tabs before it closes, nor while the dialog of a
        // file being opened is shown.
        AutoSaver = new AutoSaver(Tabs, Documents, settings, Notifications, this) {
            ShowMessage = ShowMessage,
            IsOnHold = page => isHoldingForClose || DiskWatcher.HasQuestion(page) || Explorer.IsMovingItems
                || notCheckedYet.Contains(page) || Documents.Openings.Shown is not null,
        };
        // That dialog comes by itself: the user hasn't left the document the focus goes from.
        Window? focusedBefore = null;
        Documents.Openings.DialogShowing += (_, _) => {
            focusedBefore = FindFocusToGiveBack();
            AutoSaver.BeginInterruption();
        };
        Documents.Openings.DialogClosed += (_, _) => {
            if (!IsOpen) {
                return;
            }

            // What opened, or said that it didn't, has the focus by now; but when nothing came of it, Windows gives it back
            // only once wxWidgets deletes the dialog, later, and the document would be taken for left.
            if (focusedBefore is not null && IsFocusNowhere()) {
                FocusAgain(focusedBefore is { IsDisposed: false, IsShownOnScreen: true } ? focusedBefore : null);
            }

            focusedBefore = null;
            AutoSaver.EndInterruption();
        };
        BoxSizer sizer = new(Orientation.Horizontal);
        sizer.Add(Splitter, new SizerFlags(1).Expand());
        Sizer = sizer;
        Switcher = new TabSwitcher(Tabs, Announcer, () => this.settings.Current.General.CtrlTabOrder);
        // Ctrl+Tab reaches the switcher wherever the focus is, and so must Ctrl's release.
        Switcher.Watch(Explorer.Tree);
        Switcher.Watch(Tabs.Book);
        Switcher.Watch(Tabs.EmptyArea);
        Switcher.Watch(BottomPane);
        FindReplace = new FindReplaceController(this, Tabs, Announcer) {
            ShowMessage = ShowMessage,
            NoteMatchChosen = () => NotePlaceChosen(),
        };

        AddCommands();
        MenuBuilder.Attach(this, Commands);
        ExplorerMenu = new ExplorerContextMenu(Explorer, Commands);
        WindowMenu = new WindowMenu(this, Tabs);
        ThemeMenu = new ThemeMenu(this, Commands, themes, () => this.settings.Current.Appearance, ChooseTheme);
        Chords = new ChordHandler(Commands, ShowMessage, Announcer);
        // Every key, before the focused control has it: a chord's keys go no further.
        CharHook += (_, e) => {
            if (!HandleKey(e.KeyCode, e.Modifiers)) {
                e.Skip();
            }
        };

        // The native status bar, which screen readers read on request. Menu items have no help
        // text to show in it.
        var statusBar = CreateStatusBar(shownFields.Length);
        SetStatusWidths(Enum.GetValues<StatusBarField>().Select(field => WidthOf(field, statusBar)));

        Idle += OnIdle;
        // Windows went light, dark or high contrast, or its colors changed: wxWidgets raises it for
        // WM_SYSCOLORCHANGE, and for WM_SETTINGCHANGE with ImmersiveColorSet, the light or dark setting.
        SystemColorsChanged += (_, e) => {
            e.Skip();
            ApplyTheme();
        };
        settings.Changed += OnSettingsChanged;
        // A language another window imports or removes colors this window's documents too.
        catalog.LanguagesChanging += OnLanguagesChanging;
        catalog.LanguagesChanged += OnLanguagesChanged;
        Notifications.Changed += OnNotificationsChanged;
        Closing += OnClosing;
        // The settings, the languages and the notifications outlive the window.
        Disposed += (_, _) => {
            this.settings.Changed -= OnSettingsChanged;
            catalog.LanguagesChanging -= OnLanguagesChanging;
            catalog.LanguagesChanged -= OnLanguagesChanged;
            Notifications.Changed -= OnNotificationsChanged;
            Notifications.Remove(this);
            Search.Dispose();
            QuickOpen.Dispose();
            Recent.Dispose();
            AutoSaver.Dispose();
            DiskWatcher.Dispose();
        };
        Tabs.CurrentChanged += (_, _) => {
            // A message, or a chord waiting, was about the document before.
            Chords.Cancel();
            ShowMessage(String.Empty);
            ShowTitle();
            ShowStatus();
        };
        Documents.DocumentChanged += (_, page) => {
            if (ReferenceEquals(page, Tabs.Current)) {
                ShowTitle();
                ShowStatus();
            }

            Search.ShowNote();
        };
        Tabs.PagesChanged += (_, _) => Search.ShowNote();
        Tabs.PageEdited += (sender, e) => {
            if (ReferenceEquals(sender, Tabs.Current)) {
                ShowTitle();
            }

            Search.ShowNote();
            // An undo or a redo Edit, Undo or Edit, Redo ran says what it changed; typing says nothing.
            UndoAnnouncer.Announce(e);
        };
        // Ctrl may be released in another window, and the release never comes here.
        Activated += (_, e) => {
            e.Skip();
            if (!e.IsActive) {
                Switcher.Forget();
                Chords.Cancel();
            } else {
                Notifications.NoteActive(this);
                // Said or asked about a file changed on disk while the window was in the background.
                DiskWatcher.ShowNoticeLater();
            }
        };

        Tabs.AddUntitled();
        ShowTitle();
        ShowStatus();
        ShowNotificationCount();
    }

    /// <summary>The open documents, each on a tab.</summary>
    internal EditorTabs Tabs { get; }

    /// <summary>
    /// What keeps the window's session for the next start, which <see cref="SessionService.Attach"/>
    /// sets; null while none does, as in tests and check runs: then closing the window asks to save its
    /// modified tabs, and File, Exit closes it alone.
    /// </summary>
    internal SessionService? Session { get; set; }

    /// <summary>
    /// Asks whether to save the window's modified documents, by their names, before it closes; tests
    /// replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<IReadOnlyList<string>, SaveChangesAnswer> AskToSaveWindow { get; set; }

    /// <summary>The open folder's tree, on the left; hidden while no folder is open.</summary>
    internal ExplorerPane Explorer { get; }

    /// <summary>
    /// The splitter of the explorer, on the left, and the tabs: whether the explorer is shown, and its
    /// width, which the session keeps (Task 27).
    /// </summary>
    internal PaneSplitter Splitter { get; }

    /// <summary>
    /// The splitter of the tabs and the bottom pane under them: whether the pane is shown, and its
    /// height, which the session keeps.
    /// </summary>
    internal PaneSplitter PanelSplitter { get; }

    /// <summary>The bottom pane, the panel, whose pages their owners add; hidden until the user shows it.</summary>
    internal BottomPane BottomPane { get; }

    /// <summary>The app's notifications, which every window lists.</summary>
    internal NotificationCenter Notifications { get; }

    /// <summary>The bottom pane's Notifications page.</summary>
    internal NotificationsPane NotificationsPane { get; }

    /// <summary>The bottom pane's search page.</summary>
    internal SearchPane SearchPane { get; }

    /// <summary>Searches the open folder's files for what the search page asks.</summary>
    internal SearchController Search { get; }

    /// <summary>Go, Go to File: finds a file by part of its name.</summary>
    internal QuickOpenController QuickOpen { get; }

    /// <summary>
    /// Brings the window to the front, shown, restored if it's minimized, and made the foreground window
    /// (<see cref="Window.Raise"/>, which wxWidgets does with <c>SetForegroundWindow</c>), once the user asked
    /// for it; tests replace it: a test never takes the foreground.
    /// </summary>
    internal Action BringForward { get; set; }

    /// <summary>F6 and Shift+F6 between the explorer, the editor and the bottom pane, and Escape back to the editor.</summary>
    internal PaneNavigator Navigator { get; }

    /// <summary>The open folder; null while none is.</summary>
    internal IWorkspace? Workspace { get; private set; }

    /// <summary>The settings the window reads, and changes, such as when deleting stops asking.</summary>
    internal SettingsService Settings => settings;

    /// <summary>The explorer's context menu, of the explorer's commands.</summary>
    internal ExplorerContextMenu ExplorerMenu { get; }

    /// <summary>
    /// The Recycle Bin the explorer sends files and folders to, given to each folder opened; tests
    /// give their own, so they never touch the user's.
    /// </summary>
    internal IRecycleBin RecycleBin { get; set; } = new WindowsRecycleBin();

    /// <summary>
    /// What finds the ripgrep that searches each folder opened, tells the user when it's missing, and downloads it when
    /// they ask, one for every window.
    /// </summary>
    internal RipgrepController RipgrepController { get; }

    /// <summary>The folders and files opened lately, which File, Open Recent lists.</summary>
    internal RecentHistory Recent { get; }

    /// <summary>
    /// Raised when File, New Window made another window, before it's shown, so the app can follow
    /// every window it has.
    /// </summary>
    internal event EventHandler<MainWindow>? WindowOpened;

    /// <summary>
    /// Shows a window File, New Window made, with the focus in its editor; tests replace it, so a
    /// test's window never takes the foreground. The new window takes it on.
    /// </summary>
    internal Action<MainWindow> ShowNewWindow { get; set; } = static window => window.ShowWithEditorFocused();

    /// <summary>
    /// Asks for a folder to open, and gives its path, or null when the user canceled; tests replace
    /// it, since the dialog waits for the user.
    /// </summary>
    internal Func<string?> ChooseFolder { get; set; }

    /// <summary>Ctrl+Tab and Ctrl+Shift+Tab.</summary>
    internal TabSwitcher Switcher { get; }

    /// <summary>The Window menu's list of the open documents.</summary>
    internal WindowMenu WindowMenu { get; }

    /// <summary>Opens files into the tabs and saves them.</summary>
    internal DocumentService Documents { get; }

    /// <summary>Follows the open files on disk: reloads them, or asks, when another program changes them.</summary>
    internal DiskChangeWatcher DiskWatcher { get; }

    /// <summary>Saves the documents by themselves, after a delay or when the focus leaves their editor, as the settings say.</summary>
    internal AutoSaver AutoSaver { get; }

    /// <summary>Find and Replace in the current document, and the Find dialog.</summary>
    internal FindReplaceController FindReplace { get; }

    /// <summary>View, Theme: Follow Windows, every theme, and Import Theme.</summary>
    internal ThemeMenu ThemeMenu { get; }

    /// <summary>The themes the editors can be shown in, bundled and imported.</summary>
    internal ThemeCatalog Themes => themes;

    /// <summary>The languages the editors color, bundled and imported.</summary>
    internal GrammarCatalog Grammars => catalog;

    /// <summary>Waits for the second key of a chord, such as Save All's Ctrl+K S.</summary>
    internal ChordHandler Chords { get; }

    /// <summary>The current document's editor page.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    internal EditorPage Page => Tabs.Current ?? throw new InvalidOperationException("No document is open.");

    /// <summary>The text control the current document is shown and edited in.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    internal TextCtrl Editor => Page.Editor;

    /// <summary>Keeps the editor's lines in view colored.</summary>
    /// <exception cref="InvalidOperationException">The file's language has no grammar.</exception>
    internal ColoringController Coloring => Page.Coloring;

    /// <summary>
    /// The text field with the focus in a pane, such as the search page's, which Edit's commands work on then, as
    /// everywhere in Windows; null when the focus is in the editor, a dialog or no field. wxWidgets leaves most of their
    /// shortcuts to the field, but not Ctrl+Z when it has nothing to undo, nor Ctrl+Y: those would change the editor's
    /// text unseen.
    /// </summary>
    private TextCtrl? FocusedField =>
        Window.FindFocus() is TextCtrl focused && Navigator.Current is { } pane && !ReferenceEquals(pane.Window, Tabs) ? focused : null;

    /// <summary>
    /// What Edit's commands work on: the field with the focus, or the current editor when the focus is in it, or in no
    /// pane; null for neither. With the focus on anything else in another pane, such as a search's results, nothing: the
    /// editor's text, with a result selected in it, would change unseen. Copy alone does work on those results
    /// (<see cref="IsInResults"/>).
    /// </summary>
    private TextCtrl? EditedText =>
        Navigator.Current is { } pane && !ReferenceEquals(pane.Window, Tabs) ? FocusedField : Tabs.Current?.Editor;

    /// <summary>Whether the focus is in the tree of a search's results, whose selected item Copy copies.</summary>
    private bool IsInResults => SearchPane.Tree?.HasFocus == true;

    /// <summary>The window's commands, which its menus are built from, and which the command palette lists.</summary>
    internal CommandCatalog Commands { get; }

    /// <summary>What the window announces through: prism's screen reader, or else its live region.</summary>
    internal IAnnouncer Announcer { get; }

    /// <summary>Says what Undo and Redo changed, or that there was nothing to undo or redo.</summary>
    internal UndoAnnouncer UndoAnnouncer { get; }

    /// <summary>The format of the current document: how its file stores the text.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    internal TextFileFormat Format => Page.Document.Format;

    /// <summary>Opens a folder in File Explorer, false when Windows couldn't; tests replace it.</summary>
    internal Func<string, bool> OpenFolder { get; set; } = Desktop.Open;

    /// <summary>
    /// Asks for the language a document is colored as, its own (null for plain text) selected, and
    /// gives the choice, or null when the user canceled (<see cref="LanguageDialog"/>); tests replace
    /// it, since the dialog waits for the user.
    /// </summary>
    internal Func<CodeLanguage?, LanguageChoice?> ChooseLanguage { get; set; }

    /// <summary>
    /// Shows the command palette, and gives what closed it, <see cref="StandardId.Ok"/> once a command was chosen; tests
    /// replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<CommandPaletteDialog, int> ShowPaletteDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// Reads what Windows shows, light, dark or high contrast, and its window colors
    /// (<see cref="SystemTheme.Read"/>); tests replace it, so they never change the machine's theme.
    /// The window reads it again when Windows' colors change, and the theme follows.
    /// </summary>
    internal Func<SystemTheme> ReadSystemTheme { get; set; } = SystemTheme.Read;

    /// <summary>
    /// Asks for a VS Code theme file or extension package to import, and gives its path, or null when
    /// the user canceled; tests replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<string?> ChooseThemeFile { get; set; }

    /// <summary>
    /// Asks for a VS Code extension package to import languages from, and gives its path, or null
    /// when the user canceled; tests replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<string?> ChooseLanguageFile { get; set; }

    /// <summary>
    /// Shows the Settings dialog File, Settings made, and gives what closed it; tests replace it,
    /// since the dialog waits for the user.
    /// </summary>
    internal Func<SettingsDialog, int> ShowSettingsDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>Shows the About box; tests replace it, since it waits for the user.</summary>
    internal Action<AboutDialogInfo> ShowAboutBox { get; set; }

    /// <summary>Tells the user something went wrong; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError {
        get => Documents.ShowError;
        set => Documents.ShowError = value;
    }

    /// <summary>
    /// Asks where to save the document named so, starting in the folder given (null for none), null
    /// when the user canceled; tests replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<string?, string, string?> ChooseSavePath {
        get => Documents.ChooseSavePath;
        set => Documents.ChooseSavePath = value;
    }

    /// <summary>
    /// Gives a key to what takes it before the focused control has it, in this order: Ctrl+Tab's switcher, whose
    /// Escape stays where it was wherever the focus is; a chord; the Notifications page's own keys; Enter in the search
    /// page's fields; Escape while Check for Updates waits for its answer or ripgrep downloads; and F6 and Escape between
    /// the panes. The window's <c>CharHook</c> gives it every key.
    /// </summary>
    /// <returns>Whether one took it; one that wasn't taken goes on to the focused control.</returns>
    internal bool HandleKey(KeyCode key, KeyModifiers modifiers) =>
        Switcher.HandleKey(key)
        || Chords.HandleKey(key, modifiers)
        || NotificationsPane.HandleKey(key, modifiers)
        || SearchPane.HandleKey(key, modifiers)
        || (key == KeyCode.Escape && modifiers == KeyModifiers.None && CancelWait())
        || Navigator.HandleKey(key, modifiers);

    /// <summary>
    /// Ends the check for updates or the download of ripgrep the window waits for, wherever the focus is but in the
    /// explorer's rename field, whose edit Escape cancels.
    /// </summary>
    /// <returns>Whether there was one to end.</returns>
    private bool CancelWait() =>
        !PaneNavigator.IsRenameField(Window.FindFocus())
        && (updates?.CancelCheck(this) == true || RipgrepController.CancelDownload(this));

    /// <summary>What a field of the status bar shows.</summary>
    internal string GetStatusText(StatusBarField field) => StatusBar?.GetStatusText((int)field) ?? String.Empty;

    /// <summary>
    /// Shows the window with the focus in the current editor, where typing and the screen reader
    /// start, or in the empty area with no document open.
    /// </summary>
    internal void ShowWithEditorFocused() {
        Show();
        Tabs.FocusCurrent();
    }

    /// <summary>
    /// Shows <paramref name="text"/> in the current editor as a file just opened, colored with the grammar
    /// of the language of <paramref name="fileName"/> and with the focus in the editor
    /// (<see cref="EditorPage.ShowText"/>), and puts its language in the status bar.
    /// </summary>
    /// <param name="text">The file's text; its line breaks may be <c>\r\n</c>, <c>\r</c> or <c>\n</c>.</param>
    /// <param name="fileName">
    /// The file's name, or an extension with its dot, such as <c>.cs</c>
    /// (<see cref="GrammarCatalog.FindLanguage"/>).
    /// </param>
    internal void ShowText(string text, string fileName) {
        Page.ShowText(text, fileName);
        ShowTitle();
        ShowStatus();
    }

    /// <summary>
    /// Opens the file at <paramref name="path"/> through the open folder's workspace when it's in it,
    /// or else a <see cref="LocalWorkspace"/> on its own folder (<see cref="DocumentService.OpenAsync"/>),
    /// or switches to its tab when it's open.
    /// </summary>
    /// <returns>The file's page, or null when it didn't open.</returns>
    internal async Task<EditorPage?> OpenAsync(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var fullPath = Path.GetFullPath(path);
        return await OpenFileAsync(WorkspaceOf(fullPath), fullPath);
    }

    /// <summary>
    /// How many places the user chose to go to in the window: a file, a line, a match. A file still being read when
    /// it changes doesn't open over the place chosen after it, even one in the same tab.
    /// </summary>
    internal int PlacesChosen { get; private set; }

    /// <summary>The user chose a place to go to: whatever takes them to one calls it, before the caret moves.</summary>
    /// <returns><see cref="PlacesChosen"/>, for a file that takes its time to compare with once it's read.</returns>
    internal int NotePlaceChosen() => ++PlacesChosen;

    /// <summary>
    /// Opens a new, empty document for <paramref name="path"/>, a file not there yet, which saving
    /// creates (<see cref="DocumentService.OpenNewAsync"/>), through the open folder's workspace when
    /// it's in it, or switches to its tab when it's open. It isn't put on File, Open Recent, since
    /// there's no file to open again until it's saved.
    /// </summary>
    /// <returns>The document's page, or null when the window went away meanwhile.</returns>
    internal async Task<EditorPage?> OpenNewFileAsync(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        NotePlaceChosen();
        var fullPath = Path.GetFullPath(path);
        return await Documents.OpenNewAsync(WorkspaceOf(fullPath), fullPath);
    }

    /// <summary>
    /// Opens the file <paramref name="path"/> of <paramref name="workspace"/> in a tab, with the focus
    /// in its editor (<see cref="DocumentService.OpenAsync"/>), and puts it first on File, Open Recent.
    /// </summary>
    /// <param name="workspace">The workspace the file is in.</param>
    /// <param name="path">The file, in the workspace's own path form.</param>
    /// <param name="isWanted">
    /// Whether the user still waits for it, asked once it's read; null when they always do. Who gives it calls
    /// <see cref="NotePlaceChosen"/> first, and compares.
    /// </param>
    /// <returns>The file's page, or null when it didn't open.</returns>
    internal async Task<EditorPage?> OpenFileAsync(IWorkspace workspace, string path, Func<bool>? isWanted = null) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (isWanted is null) {
            NotePlaceChosen();
        }

        var page = await Documents.OpenAsync(workspace, path, isWanted);
        // Only local paths can be opened again from the list.
        if (page is not null && workspace.Kind == WorkspaceKind.Local && !IsDisposed) {
            Recent.AddFile(path);
        }

        return page;
    }

    /// <summary>
    /// Opens <paramref name="folder"/> in the explorer, which takes the focus, and puts it first on
    /// File, Open Recent. A window that has a folder closes its tabs first, asking to save those with
    /// changes: a window shows one folder. A folder that isn't there says so, and leaves the list; one that can't be looked
    /// at now, as on a share that doesn't answer, says so and stays there.
    /// </summary>
    /// <returns>Whether it opened: false when it isn't there or can't be looked at, or the user kept a tab open.</returns>
    internal async Task<bool> OpenFolderAsync(string folder) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var (workspace, isThere, error) = await FindFolderAsync(folder);
        if (error is { } reason) {
            ShowError(ExplorerPane.ListFailureMessage(workspace.Root, reason));
            return false;
        }

        if (!isThere) {
            Recent.Remove(workspace.Root);
            // TRANSLATORS: {0} is the folder's path.
            ShowError(_("The folder {0} isn't there anymore.", workspace.Root));
            return false;
        }

        if (Workspace is not null && !await CloseAllTabsAsync()) {
            return false;
        }

        // The user asked for the folder: the explorer shows it, even if it was hidden.
        Splitter.ShowPane();
        Recent.AddFolder(workspace.Root);
        await ShowFolderAsync(workspace);
        // The user asked for the folder: its tree takes the focus, which the screen reader reads.
        if (!IsDisposed && ReferenceEquals(Workspace, workspace)) {
            Explorer.Tree.SetFocus();
        }

        return true;
    }

    /// <summary>
    /// A workspace on <paramref name="folder"/>, whether it's there, a folder, and why when that can't be told; null when it can.
    /// </summary>
    private async Task<(LocalWorkspace Workspace, bool IsThere, WorkspaceError? Error)> FindFolderAsync(string folder) {
        LocalWorkspace workspace = new(
            folder,
            RecycleBin,
            RipgrepController.Locator,
            problem => logger.Warning("Searching {Folder}: {Problem}", folder, problem)
        );
        try {
            var info = await workspace.GetInfoAsync(workspace.Root, CancellationToken.None);
            return (workspace, info is not null && IgnoreRules.IsFolder(info.Kind), null);
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to open the folder {Folder}", workspace.Root);
            return (workspace, false, error.Error == WorkspaceError.NotFound ? null : error.Error);
        }
    }

    /// <summary>
    /// Makes <paramref name="workspace"/> the window's folder and shows it in the explorer, whose watch
    /// its files follow, if it could start one, rather than watches of their own.
    /// </summary>
    private async Task ShowFolderAsync(LocalWorkspace workspace) {
        Search.Forget();
        Workspace = workspace;
        QuickOpen.Files.Follow(workspace);
        ShowTitle();
        await Explorer.ShowFolderAsync(workspace, settings.Current.Files.Excludes);
        if (!IsDisposed && ReferenceEquals(Workspace, workspace)) {
            DiskWatcher.Folder = Explorer.IsWatching ? workspace : null;
        }

        logger.Information("Opened the folder {Folder}", workspace.Root);
    }

    /// <summary>
    /// What the session keeps of the window (<see cref="WindowState"/>): its folder, place, side bar
    /// and bottom pane, and its tabs in order, each with the backup <paramref name="backupOf"/> gives
    /// it, null for none, the current one, and the order they were used in.
    /// </summary>
    /// <param name="progress">
    /// How far the window's restore has come, while it's restored: the tabs not back yet stay as the
    /// session kept them, with their backups, at their places among those back, and a window whose
    /// tabs haven't begun coming back stays as it was; null once restored.
    /// </param>
    /// <param name="backupOf">The backup of a page's unsaved text, null for none.</param>
    internal WindowState CaptureState(RestoreProgress? progress, Func<EditorPage, string?> backupOf) {
        ArgumentNullException.ThrowIfNull(backupOf);

        if (progress is { HasStarted: false }) {
            return progress.State;
        }

        List<EditorPage> kept = [];
        List<TabState> tabs = [];
        foreach (var page in Tabs.Pages) {
            // Only this machine's files can be opened again.
            if (page.Document.Workspace is { Kind: not WorkspaceKind.Local }) {
                continue;
            }

            kept.Add(page);
            tabs.Add(CaptureTab(page, backupOf(page)));
        }

        var shown = new WindowState {
            Folder = Workspace is { Kind: WorkspaceKind.Local } folder ? folder.Root : null,
            Geometry = SaveGeometry()?.ToString(),
            ExplorerVisible = Splitter.IsPaneShown,
            ExplorerWidth = Splitter.PaneSize,
            BottomPaneVisible = PanelSplitter.IsPaneShown,
            BottomPaneHeight = PanelSplitter.PaneSize,
            BottomPanePage = BottomPane.Current?.Name,
            Search = SearchPane.State,
            Tabs = tabs,
            ActiveTab = Tabs.Current is { } current ? kept.IndexOf(current) : -1,
            RecentlyUsed = [.. Tabs.RecentlyUsed.Select(page => kept.IndexOf(page)).Where(index => index >= 0)],
        };
        return progress is null ? shown : WithTabsNotBackYet(shown, kept, progress);
    }

    /// <summary>
    /// <paramref name="shown"/>, the window as it shows while it's restored, with the tabs not back yet
    /// put in at their places as the session kept them (<paramref name="progress"/>), and the tabs the
    /// user opened meanwhile after them; an empty untitled tab with no changes, the one the window
    /// opened with, is left out.
    /// </summary>
    private static WindowState WithTabsNotBackYet(WindowState shown, List<EditorPage> kept, RestoreProgress progress) {
        var state = progress.State;
        List<TabState> tabs = [];
        List<EditorPage?> pages = [];
        Dictionary<int, int> fromSession = [];
        HashSet<EditorPage> placed = [];
        for (var index = 0; index < state.Tabs.Count; index++) {
            if (!progress.IsDone(index)) {
                fromSession[index] = tabs.Count;
                tabs.Add(state.Tabs[index]);
                pages.Add(null);
            } else if (progress.PageAt(index) is { } page && kept.IndexOf(page) is var at and >= 0 && placed.Add(page)) {
                fromSession[index] = tabs.Count;
                tabs.Add(shown.Tabs[at]);
                pages.Add(page);
            }
        }

        foreach (var page in kept) {
            if (placed.Contains(page)
                || (page.Document is { IsUntitled: true, IsModified: false } && page.Editor.LastPosition == 0)) {
                continue;
            }

            tabs.Add(shown.Tabs[kept.IndexOf(page)]);
            pages.Add(page);
        }

        int IndexOfShown(int shownIndex) => shownIndex >= 0 && shownIndex < kept.Count ? pages.IndexOf(kept[shownIndex]) : -1;

        var active = IndexOfShown(shown.ActiveTab);
        if (active < 0 && fromSession.TryGetValue(state.ActiveTab, out var fromState)) {
            active = fromState;
        }

        List<int> recentlyUsed = [.. shown.RecentlyUsed.Select(IndexOfShown).Where(index => index >= 0)];
        recentlyUsed.AddRange(state.RecentlyUsed
            .Where(index => !progress.IsDone(index) && fromSession.ContainsKey(index))
            .Select(index => fromSession[index]));
        return shown with {
            Folder = shown.Folder ?? state.Folder,
            Tabs = tabs,
            ActiveTab = active >= 0 ? active : tabs.Count - 1,
            RecentlyUsed = [.. recentlyUsed.Distinct()],
        };
    }

    /// <summary>What the session keeps of <paramref name="page"/>'s tab, its backup <paramref name="backup"/>.</summary>
    private TabState CaptureTab(EditorPage page, string? backup) {
        var document = page.Document;
        var format = document.Format;
        // A language chosen by hand, plain text among them, over the one the name gives; a large or
        // binary file has none to choose.
        string? language = null;
        if (!document.IsLargeFile && !document.IsBinary && !Equals(page.Language, catalog.FindLanguage(page.DocumentName))) {
            language = page.Language?.Id ?? TabState.PlainTextLanguage;
        }

        return new TabState {
            Path = document.Path,
            UntitledName = document.IsUntitled ? document.UntitledName : null,
            CodePage = format.CodePage,
            ByteOrderMark = format.HasByteOrderMark,
            LineEnding = format.LineEnding,
            Language = language,
            SelectionStart = page.Editor.SelectionStart,
            SelectionLength = page.Editor.SelectionLength,
            FirstVisibleLine = page.Viewport.FirstVisibleLine,
            Backup = backup,
            DiskContent = document.DiskContent,
            Lossy = document.IsLossy,
        };
    }

    /// <summary>
    /// Opens again what the session kept of the window (<paramref name="state"/>): its place, which
    /// takes effect best before the window is shown, its bottom pane, its folder and side bar, and its
    /// tabs in order, each with its text, from its backup when it had unsaved changes, still unsaved, its format, its
    /// language when chosen by hand, its selection and view; then the current tab, and the order
    /// Ctrl+Tab follows. The untitled tab the window opened with makes way. Asks nothing and shows no
    /// dialog: a folder or file no longer there is said once in the status bar, and a backup whose
    /// file changed or went since is said or asked about as a change on disk is
    /// (<see cref="DiskChangeWatcher"/>). Must be called on the GUI thread.
    /// </summary>
    /// <param name="state">The window as the session kept it.</param>
    /// <param name="currentRestored">
    /// Called once the window's place, its folder and its current tab are back, before the other tabs,
    /// so the window can be shown with the current tab while they come back behind it, each on its tab
    /// in order, none made current nor given the focus. Null restores every tab first, as does a
    /// current tab that couldn't come back; it's then called after them.
    /// </param>
    /// <param name="largeAfter">
    /// What the files over <see cref="DocumentService.UnaskedFileBytes"/> wait for, once all else is back; null for nothing.
    /// The user agreed to open them, so they come back without a question, but each takes many seconds, so neither the
    /// window nor any other tab waits for one: were it the current tab, the window shows with its empty untitled one.
    /// </param>
    internal async Task RestoreAsync(WindowState state, Action? currentRestored = null, Func<Task>? largeAfter = null) {
        ArgumentNullException.ThrowIfNull(state);

        if (state.Geometry is { } text && WindowGeometry.TryParse(text, out var geometry) && geometry is not null) {
            RestoreGeometry(geometry);
        }

        if (state.ExplorerWidth is { } width) {
            Splitter.PaneSize = width;
        }

        RestoreBottomPane(state);
        List<string> missing = [];
        List<string> unreachable = [];
        List<string> tooLarge = [];
        List<string> unread = [];
        if (state.Folder is { } folderPath) {
            var (workspace, isThere, error) = await FindFolderAsync(folderPath);
            if (isThere) {
                if (state.ExplorerVisible) {
                    Splitter.ShowPane();
                }

                await ShowFolderAsync(workspace);
            } else {
                logger.Warning("Not restoring the folder {Folder}: it isn't there anymore, or can't be looked at", folderPath);
                (error is null ? missing : unreachable).Add(folderPath);
            }
        }

        if (IsDisposed) {
            return;
        }

        var spare = Tabs.Current is { Document.IsUntitled: true, Document.IsModified: false } first && first.Editor.LastPosition == 0
            ? first
            : null;
        var restored = new EditorPage?[state.Tabs.Count];
        List<EditorPage> fromBackups = [];
        // Told each tab done, so the session written meanwhile keeps those not back yet.
        var progress = Session?.RestoreProgressOf(this);
        // The tabs of files so large that they come back last.
        List<int> large = [];
        var activeIndex = state.ActiveTab >= 0 && state.ActiveTab < restored.Length ? state.ActiveTab : -1;
        var isShown = false;

        // Restores the tab at index: behind the current one, at its place among the tabs back so far,
        // once the window is shown; otherwise current, after the others or in the spare's place.
        async Task<bool> RestoreTabAsync(int index, bool isBehind) {
            var tab = state.Tabs[index];
            int? behindAt = isBehind ? restored.Take(index).OfType<EditorPage>().Distinct().Count() : null;
            string? backup = null;
            EditorPage? page = null;
            var isAnothers = false;
            var isOutOfMemory = false;
            try {
                backup = tab.Backup is { } name ? Session?.ReadBackup(name) : null;
                (page, isAnothers) = await Documents.RestoreAsync(
                    isBehind ? null : spare,
                    tab.Path is { } path ? WorkspaceOf(path) : null,
                    tab,
                    backup,
                    behindAt
                );
            } catch (OutOfMemoryException error) {
                logger.Error(error, "Not restoring {Tab}: too little memory", tab.Path ?? tab.UntitledName);
                isOutOfMemory = true;
            }

            if (IsDisposed) {
                return false;
            }

            // Whether its unsaved text is still in the backup alone: another program has that or it's barred, there was too
            // little memory, or a tab has the file, one before it or one the user opened meanwhile. Only a backup Windows
            // says is gone isn't kept.
            var isKept = (backup is null || page is null || isAnothers)
                && tab.Backup is { } named
                && Session?.HasBackup(named) == true;
            if (isKept) {
                backup = null;
                Session!.KeepForLater(this, tab);
                unread.Add(tab.Path is { } unreadPath ? Path.GetFileName(unreadPath) : tab.UntitledName ?? tab.Backup!);
            }

            if (page is null) {
                if (!isKept) {
                    var isUnreachable = tab.Path is { } sought && await IsFileThereAsync(sought) != false;
                    if (IsDisposed) {
                        return false;
                    }

                    (isOutOfMemory || large.Contains(index) ? tooLarge : isUnreachable ? unreachable : missing)
                        .Add(tab.Path ?? tab.UntitledName ?? String.Empty);
                }

                progress?.Restored(index, null);
                return true;
            }

            // A file the session named twice: the tab restored first holds it.
            if (Array.IndexOf(restored, page) is var earlier and >= 0 && earlier != index) {
                logger.Warning("Not restoring {Path} a second time: a tab before it holds it", tab.Path);
                progress?.Restored(index, null);
                return true;
            }

            if (ReferenceEquals(page, spare)) {
                spare = null;
            }

            restored[index] = page;
            if (backup is not null) {
                fromBackups.Add(page);
                notCheckedYet.Add(page);
                if (page.Document.IsModified) {
                    Session?.Adopt(page, tab);
                }
            }

            if (!isAnothers) {
                RestoreLanguage(page, tab.Language);
                page.RestoreView(tab.SelectionStart, tab.SelectionLength, tab.FirstVisibleLine);
            }

            progress?.Restored(index, page);
            return true;
        }

        // Restores the tabs of large files, behind the current one once the window is shown.
        async Task<bool> RestoreLargeAsync() {
            if (largeAfter is not null) {
                if (!isShown) {
                    isShown = true;
                    currentRestored?.Invoke();
                }

                await largeAfter();
            }

            foreach (var index in large) {
                if (IsDisposed) {
                    return false;
                }

                // TRANSLATORS: {0} is a file's name. Said when a file takes a while to open.
                var opening = _("Opening {0}.", Path.GetFileName(state.Tabs[index].Path!));
                if (index == activeIndex) {
                    // The user expects it, and finds an empty tab.
                    Documents.Tell(opening);
                } else {
                    ShowMessage(opening);
                }

                if (!await RestoreTabAsync(index, isBehind: isShown)) {
                    return false;
                }

                if (GetStatusText(StatusBarField.Message) == opening) {
                    ShowMessage(String.Empty);
                }
            }

            return true;
        }

        async Task<bool> IsLargeAsync(int index) => state.Tabs[index].Path is { } path
            && await Documents.IsLargeAsync(WorkspaceOf(path), path);

        // The current tab first, alone, when the window is to be shown with it: the others, each a
        // file read and colored, would keep the window from appearing a quarter of a second each.
        if (activeIndex >= 0 && await IsLargeAsync(activeIndex)) {
            large.Add(activeIndex);
        }

        if (currentRestored is not null && large.Count > 0 && !IsDisposed) {
            // What the user types in the untitled tab meanwhile is kept with the tabs not back yet.
            progress?.Begin();
            ShowTitle();
            ShowStatus();
            isShown = true;
            currentRestored();
        } else if (currentRestored is not null && activeIndex >= 0) {
            if (!await RestoreTabAsync(activeIndex, isBehind: false)) {
                return;
            }

            if (restored[activeIndex] is { } current && ReferenceEquals(Tabs.Current, current)) {
                // The untitled tab the window opened with went in its place, or goes now, before the
                // window shows it.
                if (spare is not null && Tabs.Pages.Contains(spare)) {
                    Tabs.CloseKeepingFocus(spare);
                    spare = null;
                }

                ShowTitle();
                ShowStatus();
                isShown = true;
                currentRestored();
            }
        }

        for (var index = 0; index < state.Tabs.Count; index++) {
            if (large.Contains(index) || (isShown && index == activeIndex)) {
                continue;
            }

            if (index != activeIndex && await IsLargeAsync(index)) {
                large.Add(index);
                continue;
            }

            if (IsDisposed || !await RestoreTabAsync(index, isBehind: isShown)) {
                return;
            }
        }

        if (large.Count > 0 && !await RestoreLargeAsync()) {
            return;
        }

        // Once shown, the current tab is the user's to change.
        if (!isShown && activeIndex >= 0 && restored[activeIndex] is { } active) {
            Tabs.Select(active);
        }

        // Before the untitled tab goes, whose place the one used last then takes.
        Tabs.RestoreRecentlyUsed(state.RecentlyUsed.Select(index => restored[index]).OfType<EditorPage>());
        // The untitled tab the window opened with goes, unless no tab came back in its place, or the user typed in it; a
        // window left with no tab comes back with none.
        if (spare is not null && Tabs.Pages.Contains(spare) && DocumentService.IsUntouched(spare)
            && (state.Tabs.Count == 0 || restored.Any(page => page is not null))) {
            Tabs.CloseKeepingFocus(spare);
        }

        Session?.FinishRestore(this);
        ShowTitle();
        ShowStatus();
        if (missing.Count > 0) {
            // TRANSLATORS: {0} is a file's name, or several with commas between them; the plural counts them.
            Documents.Tell(_n(
                "Stilion couldn't reopen {0}: it isn't there anymore.",
                "Stilion couldn't reopen {0}: they aren't there anymore.",
                missing.Count,
                RightToLeftText.Join(missing)
            ));
        }

        if (unreachable.Count > 0) {
            // TRANSLATORS: {0} is a file's or a folder's name, or several with commas between them. They may be there still,
            // but access is denied, or the network doesn't answer.
            Documents.Tell(_("Stilion couldn't reopen {0}. The log has the details.", RightToLeftText.Join(unreachable)));
        }

        if (tooLarge.Count > 0) {
            // TRANSLATORS: {0} is a file's name, or several with commas between them; the plural counts them.
            Documents.Tell(_n(
                "Stilion couldn't reopen {0}: it's too large, or too little memory is free.",
                "Stilion couldn't reopen {0}: they're too large, or too little memory is free.",
                tooLarge.Count,
                RightToLeftText.Join(tooLarge)
            ));
        }

        if (unread.Count > 0) {
            // TRANSLATORS: {0} is a file's name, or several with commas between them. "It" is Stilion.
            Documents.Tell(_(
                "Stilion couldn't read the unsaved changes to {0}. It will try again next time it starts.",
                RightToLeftText.Join(unread)
            ));
        }

        if (!isShown) {
            currentRestored?.Invoke();
        }

        // A file changed, or gone, since its backup was written: said, or asked about, as any change on disk.
        try {
            await DiskWatcher.CheckFilesAsync(fromBackups.Where(page => !page.IsDisposed));
        } finally {
            notCheckedYet.ExceptWith(fromBackups);
        }
    }

    /// <summary>
    /// The workspace a file opened or restored is read and saved through: the open folder's when it's
    /// in it, or else a <see cref="LocalWorkspace"/> on its own folder. The document keeps it, to save
    /// through; a local workspace holds nothing to dispose.
    /// </summary>
    internal IWorkspace WorkspaceOf(string path) {
        var fullPath = Path.GetFullPath(path);
        return Workspace is { Kind: WorkspaceKind.Local } open && open.IsUnder(fullPath, open.Root)
            ? open
            : new LocalWorkspace(Path.GetDirectoryName(fullPath) ?? fullPath);
    }

    /// <summary>
    /// Colors a restored page as the language chosen by hand that the session kept
    /// (<see cref="TabState.Language"/>): plain text, or a language by its id; one no longer there
    /// leaves the language its name gives.
    /// </summary>
    private void RestoreLanguage(EditorPage page, string? languageId) {
        if (languageId is null || page.Document.IsLargeFile || page.Document.IsBinary) {
            return;
        }

        if (String.Equals(languageId, TabState.PlainTextLanguage, StringComparison.Ordinal)) {
            page.ChangeLanguage(null);
        } else if (catalog.FindLanguageById(languageId) is { } language) {
            page.ChangeLanguage(language);
        } else {
            logger.Warning("Not restoring the language {Language}: there's no such language now", languageId);
        }
    }

    /// <summary>
    /// Before the window closes. Exiting, or Windows ending the session, asks nothing: the session is
    /// written already. The last window writes it, every unsaved tab backed up, and closes without
    /// asking. Any other window, a window with no session, and the last window when the session
    /// couldn't be written, asks first whether to save its modified tabs (<see cref="ConfirmCloseAsync"/>),
    /// its close vetoed until the user answers, since its tabs won't come back.
    /// </summary>
    private void OnClosing(object? sender, CloseEventArgs e) {
        if (isCloseConfirmed || Session is { IsExiting: true }) {
            e.Skip();
            return;
        }

        // Kept for the next start, unless it couldn't be written: then it asks as without a session,
        // since its unsaved tabs wouldn't come back.
        if (Session is { } session && session.IsLastWindow(this) && (session.Exit() || !e.CanCancel)) {
            e.Skip();
            return;
        }

        if (!e.CanCancel || !Tabs.Pages.Any(page => page.Document.IsModified)) {
            e.Skip();
            return;
        }

        e.Cancel = true;
        if (isConfirmingClose) {
            return;
        }

        // Not posted when the application is exiting.
        isConfirmingClose = Application.TryPost(async () => {
            try {
                await ConfirmCloseAsync();
            } finally {
                isConfirmingClose = false;
            }
        });
    }

    /// <summary>
    /// Asks whether to save the window's modified tabs before it closes, with Save All, Don't Save and
    /// Cancel, then closes it: Save All saves each, and keeps the window open if one isn't saved, and
    /// asks again when tabs are modified still, typed into while they were written; Cancel, or Escape,
    /// keeps it open, the focus back in its editor. No file saves itself meanwhile.
    /// </summary>
    /// <returns>Whether the window closed.</returns>
    internal async Task<bool> ConfirmCloseAsync() {
        if (IsDisposed) {
            return true;
        }

        isHoldingForClose = true;
        try {
            var modified = ModifiedPages();
            while (modified.Count > 0) {
                var answer = AskToSaveWindow([.. modified.Select(page => page.DocumentName)]);
                if (answer == SaveChangesAnswer.DontSave) {
                    break;
                }

                if (answer != SaveChangesAnswer.Save) {
                    Tabs.FocusCurrent();
                    return false;
                }

                foreach (var page in modified) {
                    if (IsDisposed) {
                        return true;
                    }

                    if (Tabs.Pages.Contains(page) && page.Document.IsModified && !await Documents.SaveAsync(page)) {
                        Tabs.FocusCurrent();
                        return false;
                    }
                }

                if (IsDisposed) {
                    return true;
                }

                modified = ModifiedPages();
            }

            if (IsDisposed) {
                return true;
            }

            isCloseConfirmed = true;
            Close();
            return true;
        } finally {
            // Held until the window is gone, once it closes.
            isHoldingForClose = isCloseConfirmed;
        }
    }

    /// <summary>The window's tabs whose documents are modified, in the order of the tabs.</summary>
    private List<EditorPage> ModifiedPages() => [.. Tabs.Pages.Where(page => page.Document.IsModified)];

    /// <summary>
    /// The window's title: the document's name, with <c>*</c> before it when it's modified, then the
    /// folder's when one is open, then Stilion.
    /// </summary>
    internal static string FormatTitle(string documentName, bool isModified, string? folderName) {
        ArgumentException.ThrowIfNullOrEmpty(documentName);

        var shownName = isModified ? "*" + documentName : documentName;
        return folderName is null
            // TRANSLATORS: The window's title: {0} is a file's name, or the folder's when no file is open, {1}
            // Stilion.
            ? _("{0} - {1}", shownName, App.Name)
            // TRANSLATORS: The window's title: {0} is a file's name, {1} the open folder's, {2} Stilion.
            : _("{0} - {1} - {2}", shownName, folderName, App.Name);
    }

    /// <summary>What Help, About shows: the name, the version GitVersion gave the build, and the license.</summary>
    internal static AboutDialogInfo CreateAboutInfo() {
        var assembly = typeof(MainWindow).Assembly;
        // The description and the license go together: a license of its own would turn Windows'
        // message box into wxWidgets' own dialog, with the license behind a button. So would an icon.
        return new AboutDialogInfo {
            Name = App.Name,
            Version = AppVersion.Current,
            // TRANSLATORS: In the About box.
            Description = _("A light, fast, accessible code editor.") + "\n"
                // TRANSLATORS: In the About box. The license's name stays in English.
                + _("Licensed under the Apache License, Version 2.0."),
            Copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright,
        };
    }

    /// <summary>Adds the window's commands to <see cref="Commands"/>.</summary>
    private void AddCommands() {
        // TRANSLATORS: The letter after & in each menu item is its mnemonic: on each menu, every
        // item's must differ from the others'.
        Commands.Add(new AppCommand {
            Id = CommandId.New,
            Menu = CommandMenu.File,
            Group = 0,
            // TRANSLATORS: Makes a new file, in a new tab.
            Label = _("&New"),
            Shortcut = "Ctrl+N",
            Run = () => Tabs.AddUntitled(),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Open,
            Menu = CommandMenu.File,
            Group = 0,
            Label = _("&Open..."),
            Shortcut = "Ctrl+O",
            Run = async () => await ChooseAndOpenAsync(),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.OpenFolder,
            Menu = CommandMenu.File,
            Group = 0,
            Label = _("Open &Folder..."),
            // VS Code's chord, the user's decision: Ctrl+Shift+O is Phase 4's Go to Symbol in File.
            Shortcut = "Ctrl+K Ctrl+O",
            Run = async () => await ChooseAndOpenFolderAsync(),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.OpenRecent,
            Menu = CommandMenu.File,
            Group = 0,
            // TRANSLATORS: Opens a menu of the files and folders opened most recently.
            Label = _("Open Recen&t..."),
            // The user's choice over VS Code's Ctrl+R.
            Shortcut = "Ctrl+Shift+R",
            Run = ShowRecentMenu,
            IsEnabled = () => !Recent.IsEmpty,
            Refused = () => Announcer.Announce(_("No folder or file was opened recently."), AnnouncementPriority.Medium),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.NewWindow,
            Menu = CommandMenu.File,
            Group = 0,
            Label = _("New Win&dow"),
            Shortcut = "Ctrl+Shift+N",
            Run = OpenNewWindow,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Save,
            Menu = CommandMenu.File,
            Group = 1,
            Label = _("&Save"),
            Shortcut = "Ctrl+S",
            Run = async () => {
                if (Tabs.Current is { } page) {
                    await Documents.SaveAsync(page);
                }
            },
            IsEnabled = () => Tabs.Current?.Document.CanSave == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.SaveAs,
            Menu = CommandMenu.File,
            Group = 1,
            Label = _("Save &As..."),
            Shortcut = "Ctrl+Shift+S",
            Run = async () => {
                if (Tabs.Current is { } page) {
                    await Documents.SaveAsAsync(page);
                }
            },
            IsEnabled = () => Tabs.Current?.Document.CanSave == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.SaveAll,
            Menu = CommandMenu.File,
            Group = 1,
            Label = _("Save A&ll"),
            // VS Code's chord, the user's decision: Ctrl+Alt+S would be AltGr+S, a letter on some layouts.
            Shortcut = "Ctrl+K S",
            Run = async () => await Documents.SaveAllAsync(),
            IsEnabled = () => Tabs.Pages.Any(page => page.Document.IsModified && page.Document.CanSave),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.ReopenWithEncoding,
            Menu = CommandMenu.File,
            Group = 2,
            // TRANSLATORS: Reads the file again from the disk, in another encoding.
            Label = _("&Reopen with Encoding..."),
            Run = async () => {
                if (Tabs.Current is { } page) {
                    await Documents.ReopenWithEncodingAsync(page);
                }
            },
            IsEnabled = () => Tabs.Current?.Document.IsUntitled == false,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.SaveWithEncoding,
            Menu = CommandMenu.File,
            Group = 2,
            Label = _("Save &with Encoding..."),
            Run = async () => {
                if (Tabs.Current is { } page) {
                    await Documents.SaveWithEncodingAsync(page);
                }
            },
            IsEnabled = () => Tabs.Current?.Document.CanSave == true,
        });
        // TRANSLATORS: A kind of line ending. The abbreviation stays as it is.
        AddLineEndingCommand(CommandId.LineEndingLf, _("&LF (Linux and macOS)"), LineEnding.Lf);
        // TRANSLATORS: A kind of line ending. The abbreviation stays as it is.
        AddLineEndingCommand(CommandId.LineEndingCrLf, _("&CRLF (Windows)"), LineEnding.CrLf);
        // TRANSLATORS: A kind of line ending. The abbreviation stays as it is.
        AddLineEndingCommand(CommandId.LineEndingCr, _("C&R (classic Mac OS)"), LineEnding.Cr);
        Commands.Add(new AppCommand {
            Id = CommandId.CloseTab,
            Menu = CommandMenu.File,
            Group = 3,
            Label = _("&Close Tab"),
            Shortcut = "Ctrl+W",
            // Windows' own key for closing a document inside a window, as Alt+F4 closes the window.
            ExtraShortcuts = ["Ctrl+F4"],
            Run = async () => {
                if (Tabs.Current is { } page) {
                    await Tabs.CloseAsync(page);
                }
            },
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.CloseWindow,
            Menu = CommandMenu.File,
            Group = 3,
            Label = _("Close W&indow"),
            // Windows' own key for closing a window, the user's decision. The accelerator takes it
            // before Windows makes WM_SYSCOMMAND SC_CLOSE of it; either way it ends in Close, as the
            // title bar's close button and the system menu's Close do (OnClosing).
            Shortcut = "Alt+F4",
            Run = () => Close(),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Settings,
            Menu = CommandMenu.File,
            Group = 8,
            Label = _("Settin&gs..."),
            // VS Code's.
            Shortcut = "Ctrl+,",
            Run = () => ShowSettings(),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Exit,
            Menu = CommandMenu.File,
            Group = 9,
            Label = _("E&xit"),
            // No shortcut, as VS Code's on Windows: Alt+F4 is Close Window's, the user's decision.
            // Every window, none asking, once the session is kept, or each asking when it couldn't
            // be; with no session, this one.
            Run = async () => {
                if (Session is { } session) {
                    await session.ExitAllAsync();
                } else {
                    Close();
                }
            },
        });

        Commands.Add(new AppCommand {
            Id = CommandId.Undo,
            Menu = CommandMenu.Edit,
            Group = 0,
            Label = _("&Undo"),
            Shortcut = "Ctrl+Z",
            Run = () => {
                if (FocusedField is { } field) {
                    field.Undo();
                } else {
                    // The page's, not the control's, so its edit is raised as an undo.
                    Tabs.Current?.Undo();
                }
            },
            IsEnabled = () => EditedText?.CanUndo == true,
            Refused = UndoAnnouncer.AnnounceNothingToUndo,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Redo,
            Menu = CommandMenu.Edit,
            Group = 0,
            Label = _("&Redo"),
            Shortcut = "Ctrl+Y",
            ExtraShortcuts = ["Ctrl+Shift+Z"],
            Run = () => Tabs.Current?.Redo(),
            // A field can't: Windows would undo there instead.
            IsEnabled = () => FocusedField is null && EditedText?.CanRedo == true,
            Refused = UndoAnnouncer.AnnounceNothingToRedo,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Cut,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("Cu&t"),
            Shortcut = "Ctrl+X",
            Run = () => EditedText?.Cut(),
            IsEnabled = () => EditedText?.CanCut == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Copy,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("&Copy"),
            Shortcut = "Ctrl+C",
            Run = async () => {
                if (IsInResults) {
                    await Search.CopyAsync();
                } else {
                    EditedText?.Copy();
                }
            },
            IsEnabled = () => IsInResults ? SearchPane.Results.Selected is { IsRest: false } : EditedText?.CanCopy == true,
            Refused = () => {
                // In a text, Copy with nothing selected does nothing, as everywhere in Windows.
                if (IsInResults) {
                    Search.RefuseCopy();
                }
            },
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Paste,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("&Paste"),
            Shortcut = "Ctrl+V",
            // Through WM_PASTE, which the page turns into a plain-text paste.
            Run = () => EditedText?.Paste(),
            IsEnabled = () => EditedText?.CanPaste == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Delete,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("&Delete"),
            // No shortcut: the Delete key stays the editor's own.
            Run = () => {
                if (FocusedField is { } field) {
                    field.Remove(field.SelectionStart..(field.SelectionStart + field.SelectionLength));
                } else {
                    Tabs.Current?.DeleteSelection();
                }
            },
            // What can be cut can be deleted: a selection, in an editor that isn't read-only.
            IsEnabled = () => EditedText?.CanCut == true,
        });
        // Where Notepad has them.
        Commands.Add(new AppCommand {
            Id = CommandId.Find,
            Menu = CommandMenu.Edit,
            Group = 2,
            Label = _("&Find..."),
            Shortcut = "Ctrl+F",
            Run = FindReplace.ShowFind,
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.FindNext,
            Menu = CommandMenu.Edit,
            Group = 2,
            Label = _("Find &Next"),
            Shortcut = "F3",
            Run = FindReplace.FindNext,
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.FindPrevious,
            Menu = CommandMenu.Edit,
            Group = 2,
            Label = _("Find Pre&vious"),
            Shortcut = "Shift+F3",
            Run = FindReplace.FindPrevious,
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Replace,
            Menu = CommandMenu.Edit,
            Group = 2,
            Label = _("R&eplace..."),
            Shortcut = "Ctrl+H",
            Run = FindReplace.ShowReplace,
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.SelectAll,
            Menu = CommandMenu.Edit,
            Group = 3,
            Label = _("Select &All"),
            Shortcut = "Ctrl+A",
            // The text alone: SelectAll would take RichEdit's final paragraph mark too.
            Run = () => EditedText?.Select(0..EditedText.LastPosition),
            IsEnabled = () => EditedText?.LastPosition > 0,
        });

        Commands.Add(new AppCommand {
            Id = CommandId.Explorer,
            Menu = CommandMenu.View,
            // The panes first, as VS Code's View menu has them.
            Group = -1,
            // TRANSLATORS: Shows or hides the explorer, the tree of the open folder's files. Not Windows' File
            // Explorer.
            Label = _("&Explorer"),
            Shortcut = "Ctrl+Shift+E",
            // Checked while it's shown.
            Kind = MenuItemKind.Check,
            Run = ToggleExplorer,
            IsEnabled = () => Workspace is not null,
            IsChecked = () => Splitter.IsPaneShown,
            Refused = () => Announcer.Announce(
                // TRANSLATORS: Name the menu and the command, "Open &Folder...", as you translated them.
                _("No folder is open. To open one, use Open Folder on the File menu."),
                AnnouncementPriority.Medium
            ),
        });
        // The sash's keys, chords the chord handler waits for, the user's decision: some graphics
        // drivers rotate the screen on Ctrl+Alt with an arrow, and NVDA and JAWS move through tables
        // with it.
        Commands.Add(new AppCommand {
            Id = CommandId.WiderSideBar,
            Menu = CommandMenu.View,
            Group = -1,
            // TRANSLATORS: The side bar is the part of the window on the left that holds the explorer.
            Label = _("Wi&der Side Bar"),
            Shortcut = "Ctrl+K Right",
            Run = () => ResizeSideBar(Splitter.Enlarge(), _("The side bar can't get any wider.")),
            IsEnabled = () => Splitter.IsPaneShown,
            Refused = RefuseHiddenSideBar,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.NarrowerSideBar,
            Menu = CommandMenu.View,
            Group = -1,
            Label = _("&Narrower Side Bar"),
            Shortcut = "Ctrl+K Left",
            Run = () => ResizeSideBar(Splitter.Shrink(), _("The side bar can't get any narrower.")),
            IsEnabled = () => Splitter.IsPaneShown,
            Refused = RefuseHiddenSideBar,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Panel,
            Menu = CommandMenu.View,
            Group = -1,
            // TRANSLATORS: Shows or hides the panel, the part of the window under the editor.
            Label = _("P&anel"),
            // VS Code's.
            Shortcut = "Ctrl+J",
            // Checked while it's shown.
            Kind = MenuItemKind.Check,
            Run = TogglePanel,
            IsChecked = () => PanelSplitter.IsPaneShown,
        });
        // The arrow says where the sash goes, as the side bar's do: the panel's is at its top.
        Commands.Add(new AppCommand {
            Id = CommandId.TallerPanel,
            Menu = CommandMenu.View,
            Group = -1,
            Label = _("Talle&r Panel"),
            Shortcut = "Ctrl+K Up",
            Run = () => ResizePanel(PanelSplitter.Enlarge(), _("The panel can't get any taller.")),
            IsEnabled = () => PanelSplitter.IsPaneShown,
            Refused = RefuseHiddenPanel,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.ShorterPanel,
            Menu = CommandMenu.View,
            Group = -1,
            Label = _("&Shorter Panel"),
            Shortcut = "Ctrl+K Down",
            Run = () => ResizePanel(PanelSplitter.Shrink(), _("The panel can't get any shorter.")),
            IsEnabled = () => PanelSplitter.IsPaneShown,
            Refused = RefuseHiddenPanel,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Search,
            Menu = CommandMenu.View,
            Group = -1,
            // TRANSLATORS: Shows the page of the panel where all the files of the open folder are searched: a noun.
            Label = _("Sear&ch"),
            // VS Code's.
            Shortcut = "Ctrl+Shift+F",
            Run = ShowSearch,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Notifications,
            Menu = CommandMenu.View,
            Group = -1,
            // TRANSLATORS: Shows the list of notifications, in the panel.
            Label = _("N&otifications"),
            // The user's choice.
            Shortcut = "Ctrl+K N",
            Run = () => ShowNotifications(null),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.CommandPalette,
            Menu = CommandMenu.View,
            // First, as VS Code's View menu has it.
            Group = -3,
            // TRANSLATORS: Opens a list of every command of the menus, to find one by its name and run it.
            Label = _("Co&mmand Palette..."),
            // VS Code's; its other one, F1, is kept for Help, User Manual.
            Shortcut = "Ctrl+Shift+P",
            Run = ShowCommandPalette,
        });
        // Moving between the panes comes next, as VS Code's F6 and Shift+F6.
        Commands.Add(new AppCommand {
            Id = CommandId.NextPane,
            Menu = CommandMenu.View,
            Group = -2,
            // TRANSLATORS: Moves the focus to the next part of the window: the explorer, the editor or the panel.
            Label = _("Ne&xt Pane"),
            Shortcut = "F6",
            Run = Navigator.Next,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.PreviousPane,
            Menu = CommandMenu.View,
            Group = -2,
            // TRANSLATORS: Moves the focus to the part of the window before this one.
            Label = _("&Previous Pane"),
            Shortcut = "Shift+F6",
            Run = Navigator.Previous,
        });
        AddExplorerCommands();
        Commands.Add(new AppCommand {
            Id = CommandId.WordWrap,
            // View, Word Wrap, as VS Code has it.
            Menu = CommandMenu.View,
            Group = 0,
            Label = _("&Word Wrap"),
            Shortcut = "Alt+Z",
            Kind = MenuItemKind.Check,
            Run = ToggleWordWrap,
            IsEnabled = () => Tabs.Current is not null,
            IsChecked = () => Tabs.Current?.IsWordWrapped == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.ChangeLanguage,
            Menu = CommandMenu.View,
            Group = 1,
            // TRANSLATORS: The programming language the open file is colored as.
            Label = _("Change &Language..."),
            // VS Code's chord.
            Shortcut = "Ctrl+K M",
            Run = ChangeLanguage,
            // A large file, or a binary one opened anyway, is never colored.
            IsEnabled = () => Tabs.Current is { Document.IsLargeFile: false, Document.IsBinary: false },
        });
        Commands.Add(new AppCommand {
            Id = CommandId.ImportLanguage,
            Menu = CommandMenu.View,
            Group = 1,
            // TRANSLATORS: Adds a programming language from a VS Code extension.
            Label = _("&Import Language..."),
            Run = ImportLanguage,
            IsEnabled = () => catalog.CanImport,
        });

        Commands.Add(new AppCommand {
            Id = CommandId.FollowWindowsTheme,
            Menu = CommandMenu.View,
            Group = 2,
            // TRANSLATORS: On the Theme menu: a light or a dark theme, whichever Windows uses.
            Label = _("&Follow Windows"),
            Kind = MenuItemKind.Radio,
            // ThemeMenu puts it there, among the themes.
            Submenu = ThemeMenu.Title,
            HasMenuItem = false,
            Run = FollowWindowsTheme,
            IsChecked = () => settings.Current.Appearance.ThemeMode == ThemeMode.FollowWindows,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.ImportTheme,
            Menu = CommandMenu.View,
            Group = 2,
            // TRANSLATORS: Adds a color theme from a file.
            Label = _("&Import Theme..."),
            Submenu = ThemeMenu.Title,
            HasMenuItem = false,
            Run = ImportTheme,
            IsEnabled = () => themes.CanImport,
        });

        Commands.Add(new AppCommand {
            Id = CommandId.GoToFile,
            Menu = CommandMenu.Go,
            Group = 0,
            // TRANSLATORS: Finds a file of the open folder by part of its name, and opens it.
            Label = _("Go to &File..."),
            // VS Code's.
            Shortcut = "Ctrl+P",
            Run = async () => await QuickOpen.ShowAsync(),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.GoToLine,
            Menu = CommandMenu.Go,
            Group = 0,
            Label = _("&Go to Line..."),
            Shortcut = "Ctrl+G",
            Run = GoToLine,
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.NextSearchResult,
            Menu = CommandMenu.Go,
            Group = 1,
            // TRANSLATORS: Opens the file of the next result of the search in the open folder's files, at that result.
            Label = _("&Next Search Result"),
            // VS Code's.
            Shortcut = "F4",
            Run = async () => await Search.GoAsync(forward: true),
            IsEnabled = () => SearchPane.Results.Files.Count > 0,
            Refused = Search.RefuseNoResults,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.PreviousSearchResult,
            Menu = CommandMenu.Go,
            Group = 1,
            Label = _("&Previous Search Result"),
            Shortcut = "Shift+F4",
            Run = async () => await Search.GoAsync(forward: false),
            IsEnabled = () => SearchPane.Results.Files.Count > 0,
            Refused = Search.RefuseNoResults,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.NextTab,
            Menu = CommandMenu.Window,
            Group = 0,
            Label = _("&Next Tab"),
            Shortcut = "Ctrl+Tab",
            Run = Switcher.Next,
            IsEnabled = () => Switcher.CanSwitch,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.PreviousTab,
            Menu = CommandMenu.Window,
            Group = 0,
            Label = _("&Previous Tab"),
            Shortcut = "Ctrl+Shift+Tab",
            Run = Switcher.Previous,
            IsEnabled = () => Switcher.CanSwitch,
        });

        Commands.Add(new AppCommand {
            Id = CommandId.OpenSettingsFolder,
            Menu = CommandMenu.Help,
            Group = 1,
            Label = _("Open &Settings Folder"),
            Run = () => OpenInExplorer(() => folders.Settings),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.OpenLogFolder,
            Menu = CommandMenu.Help,
            Group = 1,
            Label = _("Open &Log Folder"),
            Run = () => OpenInExplorer(() => folders.Logs),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.CheckForUpdates,
            Menu = CommandMenu.Help,
            Group = 2,
            Label = _("Check for &Updates"),
            Run = async () => {
                if (updates is not null) {
                    await updates.CheckAsync(this);
                }
            },
            IsEnabled = () => updates is not null,
            Refused = () => Announcer.Announce(_("This copy of Stilion doesn't look for updates."), AnnouncementPriority.Medium),
        });
        Commands.Add(new AppCommand {
            Id = CommandId.About,
            Menu = CommandMenu.Help,
            Group = 2,
            Label = _("&About Stilion"),
            Run = () => ShowAboutBox(CreateAboutInfo()),
        });
    }

    /// <summary>
    /// Adds the explorer's commands, on its context menu (<see cref="CommandMenu.Explorer"/>), each on
    /// the explorer's selected item.
    /// </summary>
    private void AddExplorerCommands() {
        Commands.Add(new AppCommand {
            Id = CommandId.NewFile,
            Menu = CommandMenu.Explorer,
            Group = 0,
            Label = _("New &File..."),
            Run = async () => {
                if (Explorer.SelectedNode is { } node) {
                    await Explorer.CreateAsync(node, isFolder: false);
                }
            },
            IsEnabled = () => Explorer.SelectedNode is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.NewFolder,
            Menu = CommandMenu.Explorer,
            Group = 0,
            Label = _("New F&older..."),
            Run = async () => {
                if (Explorer.SelectedNode is { } node) {
                    await Explorer.CreateAsync(node, isFolder: true);
                }
            },
            IsEnabled = () => Explorer.SelectedNode is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.RevealInFileExplorer,
            Menu = CommandMenu.Explorer,
            Group = 1,
            // TRANSLATORS: Shows the file or folder in Windows' File Explorer: use the name Windows gives it.
            Label = _("&Reveal in File Explorer"),
            Run = () => {
                if (Explorer.SelectedNode is { } node) {
                    Explorer.Reveal(node);
                }
            },
            // File Explorer shows only this machine's files.
            IsEnabled = () => Explorer.SelectedNode is not null && Workspace is { Kind: WorkspaceKind.Local },
        });
        Commands.Add(new AppCommand {
            Id = CommandId.CopyPath,
            Menu = CommandMenu.Explorer,
            Group = 2,
            Label = _("Copy &Path"),
            Run = () => {
                if (Explorer.SelectedNode is { } node) {
                    Explorer.CopyPath(node, isRelative: false);
                }
            },
            IsEnabled = () => Explorer.SelectedNode is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.CopyRelativePath,
            Menu = CommandMenu.Explorer,
            Group = 2,
            // TRANSLATORS: The path from the open folder, rather than the whole path.
            Label = _("Copy Relati&ve Path"),
            Run = () => {
                if (Explorer.SelectedNode is { } node) {
                    Explorer.CopyPath(node, isRelative: true);
                }
            },
            IsEnabled = () => Explorer.SelectedNode is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.RenameItem,
            Menu = CommandMenu.Explorer,
            Group = 3,
            Label = _("Re&name"),
            // The tree's own key, never an accelerator: on no menu of the bar, it reaches the editor.
            Shortcut = "F2",
            Run = () => {
                if (Explorer.SelectedNode is { } node) {
                    Explorer.BeginRename(node);
                }
            },
            IsEnabled = () => Explorer.SelectedNode is { Parent: not null },
            Refused = Explorer.RefuseRoot,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.DeleteItem,
            Menu = CommandMenu.Explorer,
            Group = 3,
            Label = _("&Delete"),
            Shortcut = "Delete",
            Run = async () => {
                if (Explorer.SelectedNode is { } node) {
                    await Explorer.DeleteAsync(node);
                }
            },
            IsEnabled = () => Explorer.SelectedNode is { Parent: not null },
            Refused = Explorer.RefuseRoot,
        });
    }

    /// <summary>
    /// Adds the item of File, Line Endings that gives the current document <paramref name="lineEnding"/>,
    /// checked when the document has it.
    /// </summary>
    private void AddLineEndingCommand(CommandId id, string label, LineEnding lineEnding) =>
        Commands.Add(new AppCommand {
            Id = id,
            Menu = CommandMenu.File,
            Group = 2,
            // TRANSLATORS: The submenu of the kinds of line endings: LF, CRLF and CR.
            Submenu = _("Line &Endings"),
            Label = label,
            Kind = MenuItemKind.Radio,
            Run = () => {
                if (Tabs.Current is { } page) {
                    Documents.SetLineEnding(page, lineEnding);
                }
            },
            IsEnabled = () => Tabs.Current?.Document.CanSave == true,
            IsChecked = () => Tabs.Current?.Document.Format.LineEnding == lineEnding,
        });

    /// <summary>
    /// Word Wrap: wraps the current editor's lines, or stops, says which, and keeps the choice in the
    /// settings as the default for new tabs. The other tabs stay as they are.
    /// </summary>
    private void ToggleWordWrap() {
        if (Tabs.Current is not { } page) {
            return;
        }

        var isWrapped = !page.IsWordWrapped;
        page.IsWordWrapped = isWrapped;
        Announcer.Announce(isWrapped ? _("Word wrap on.") : _("Word wrap off."), AnnouncementPriority.Medium);
        var current = settings.Current;
        if (current.Editor.WordWrap != isWrapped) {
            settings.Update(current with { Editor = current.Editor with { WordWrap = isWrapped } });
        }
    }

    /// <summary>
    /// Shows every editor in the theme the settings and Windows call for now
    /// (<see cref="ThemeCatalog.Choose"/>), if it isn't shown already, and checks its item on View,
    /// Theme. Each editor keeps its text, selection, undo history and modified flag.
    /// </summary>
    internal void ApplyTheme() {
        Tabs.Theme = themes.Choose(settings.Current.Appearance, ReadSystemTheme());
        ThemeMenu.ShowChecks();
    }

    /// <summary>
    /// When the settings change: the theme, the font, or what the explorer hides, takes the new
    /// values. A theme another window imported is listed first, on View, Theme too. The rest is read
    /// as it's needed: word wrap and the large-file limit as a file opens, Ctrl+Tab's order as it's
    /// pressed, asking before deleting as an item is deleted, and saving by itself by the
    /// <see cref="AutoSaver"/>, which follows the settings itself.
    /// </summary>
    private async void OnSettingsChanged(object? sender, SettingsChangedEventArgs e) {
        switch (e.Section) {
            case SettingsSection.Appearance:
                if (themes.Refresh()) {
                    ThemeMenu.Relist();
                }

                ApplyTheme();
                break;
            case SettingsSection.Editor:
                Tabs.TextFont = EditorFont.From(settings.Current.Editor);
                break;
            case SettingsSection.Files:
                QuickOpen.Files.ApplyExcludes();
                await Explorer.ApplyExcludesAsync(settings.Current.Files.Excludes);
                break;
        }
    }

    /// <summary>
    /// File, Settings: the Settings dialog (<see cref="SettingsDialog"/>), whose OK and Apply every
    /// open window follows through <see cref="SettingsService.Changed"/>. A theme it imported is listed
    /// on View, Theme. The focus goes back where it was as the dialog closes.
    /// </summary>
    /// <param name="isForFileAssociations">Whether it opens on its File Associations page rather than on the first.</param>
    private void ShowSettings(bool isForFileAssociations = false) {
        using SettingsDialog dialog = new(this, settings, themes, associations, Announcer);
        dialog.Appearance.ChooseThemeFile = ChooseThemeFile;
        dialog.Appearance.ShowError = ShowError;
        if (isForFileAssociations) {
            dialog.OpenOn(dialog.Associations);
        }

        ShowSettingsDialog(dialog);
        if (IsDisposed) {
            return;
        }

        if (dialog.Appearance.HasImported) {
            ThemeMenu.Relist();
        }

        if (dialog.ClosingNote is { } note) {
            // Posted, since whoever asked for the dialog may still give the focus back (ShowUnasked).
            Application.Post(() => {
                if (IsOpen) {
                    Announcer.Announce(note, AnnouncementPriority.Medium);
                }
            });
        }
    }

    /// <summary>
    /// What <c>--file-associations</c> asks for, as the installer's last page does: Settings on its File Associations page,
    /// unless a dialog is open already, whose place it can't take; then it says so.
    /// </summary>
    internal void ShowFileAssociations() {
        if (!IsOpen) {
            return;
        }

        if (!CanShowDialog) {
            // TRANSLATORS: The page is one of Settings. "Settings" and "File" are as the menus have them.
            Say(_("The File Associations page can't open while another dialog is open. Close it, then choose Settings on the File menu."));
            return;
        }

        ShowUnasked(() => ShowSettings(isForFileAssociations: true));
    }

    /// <summary>
    /// Shows a dialog that comes by itself, not at once after something the user did in this window: they may be typing here,
    /// and haven't left their document for it, so it isn't saved (<see cref="AutoSaver.BeginInterruption"/>).
    /// </summary>
    /// <param name="show">Makes the dialog, shows it until it closes, and destroys it.</param>
    internal void ShowUnasked(Action show) {
        ArgumentNullException.ThrowIfNull(show);

        var focused = FindFocusToGiveBack();
        AutoSaver.BeginInterruption();
        try {
            show();
        } finally {
            if (IsOpen) {
                // Windows gives it back as the dialog goes, but sometimes only once wxWidgets deletes the dialog, later: the
                // document would be taken for left, and saved.
                if (focused is { IsDisposed: true } or { HasFocus: false }) {
                    FocusAgain(focused);
                }

                AutoSaver.EndInterruption();
            }
        }
    }

    /// <summary>A theme's item on View, Theme: fixes the theme named <paramref name="name"/>.</summary>
    private void ChooseTheme(string name) {
        var current = settings.Current;
        settings.Update(current with {
            Appearance = current.Appearance with { ThemeMode = ThemeMode.Fixed, FixedTheme = name },
        });
        // Chosen again, it changes no setting, and its item stays checked.
        ThemeMenu.ShowChecks();
    }

    /// <summary>View, Theme, Follow Windows: the theme follows Windows' light, dark and high contrast.</summary>
    private void FollowWindowsTheme() {
        var current = settings.Current;
        settings.Update(current with { Appearance = current.Appearance with { ThemeMode = ThemeMode.FollowWindows } });
        ThemeMenu.ShowChecks();
    }

    /// <summary>
    /// View, Theme, Import Theme: asks for a VS Code theme file or extension package, imports its
    /// themes into the themes folder, lists them on View, Theme, and says which were imported, or
    /// why none was. The focus goes back where it was, the explorer's tree among them.
    /// </summary>
    private void ImportTheme() {
        var focused = Window.FindFocus();
        var path = ChooseThemeFile();
        if (path is not null) {
            try {
                var names = themes.Import(path);
                ThemeMenu.Relist();
                // TRANSLATORS: {0} is a theme's name or a programming language's, or several with commas between
                // them.
                Announcer.Announce(_("Imported {0}.", RightToLeftText.Join(names)), AnnouncementPriority.Medium);
            } catch (InvalidDataException error) {
                logger.Warning(error, "Unable to import the theme {Path}", path);
                ShowError(error.Message);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                logger.Warning(error, "Unable to import the theme {Path}", path);
                // TRANSLATORS: {0} is a sentence that says why.
                ShowError(_("Stilion couldn't import the theme. {0}", FailureMessages.Reason(error)));
            }
        }

        FocusAgain(focused);
    }

    /// <summary>
    /// What has the focus, for <see cref="FocusAgain"/> once a dialog closes; the explorer's tree for its rename field,
    /// which goes as it loses the focus.
    /// </summary>
    internal static Window? FindFocusToGiveBack() {
        var focused = FindFocus();
        return PaneNavigator.IsRenameField(focused) ? focused!.Parent : focused;
    }

    /// <summary>
    /// After a dialog: gives the focus back to <paramref name="focused"/>, which had it before, when
    /// it's still one of the window's own, or else to the current editor, or the empty area.
    /// </summary>
    internal void FocusAgain(Window? focused) {
        if (focused is { IsDisposed: false } && IsOwn(focused)) {
            focused.SetFocus();
        } else {
            Tabs.FocusCurrent();
        }
    }

    /// <summary>
    /// Whether <paramref name="window"/> is this window or inside it, an open dialog over it included. One just closed is
    /// still there until the next idle time, and may still have the focus.
    /// </summary>
    private bool IsOwn(Window window) {
        for (Window? at = window; at is not null; at = at.Parent) {
            if (ReferenceEquals(at, this)) {
                return true;
            }

            if (at.IsTopLevel && !at.IsShown) {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether nothing of the app that the user can be in has the focus: no window does, this one does itself, rather than
    /// something in it, or a dialog that is closed, but still there until the next idle time.
    /// </summary>
    private bool IsFocusNowhere() {
        var focused = FindFocus();
        for (var at = focused; at is not null; at = at.Parent) {
            if (at.IsTopLevel) {
                return ReferenceEquals(focused, this) || !at.IsShown;
            }
        }

        return true;
    }

    /// <summary>Asks for a VS Code theme file or extension package to import.</summary>
    private string? AskForThemeFile() {
        using FileDialog dialog = new(
            this,
            // TRANSLATORS: The title of Windows' dialog for choosing a file.
            _("Import Theme"),
            // TRANSLATORS: A kind of file, in the dialog that chooses one.
            wildcard: FileFilter.Join(FileFilter.For(_("VS Code themes"), "*.json", "*.vsix"), FileFilter.AllFiles),
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist
        );
        return dialog.ShowModal() == StandardId.Ok ? dialog.Path : null;
    }

    /// <summary>
    /// View, Import Language: asks for a VS Code extension package, imports its languages and
    /// grammars into the grammars folder, colors each open document, in every window, as the language
    /// that now takes it (<see cref="OnLanguagesChanged"/>), and says which languages were imported,
    /// or why none was. The focus goes back where it was, the explorer's tree among them.
    /// </summary>
    private void ImportLanguage() {
        var focused = Window.FindFocus();
        var path = ChooseLanguageFile();
        if (path is not null) {
            try {
                var names = catalog.Import(path);
                // TRANSLATORS: {0} is a theme's name or a programming language's, or several with commas between
                // them.
                Announcer.Announce(_("Imported {0}.", RightToLeftText.Join(names)), AnnouncementPriority.Medium);
            } catch (InvalidDataException error) {
                logger.Warning(error, "Unable to import the languages of {Path}", path);
                ShowError(error.Message);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                logger.Warning(error, "Unable to import the languages of {Path}", path);
                // TRANSLATORS: A programming language; {0} is a sentence that says why.
                ShowError(_("Stilion couldn't import the language. {0}", FailureMessages.Reason(error)));
            }
        }

        FocusAgain(focused);
    }

    /// <summary>
    /// Change Language's Remove: deletes the extension <paramref name="language"/> was imported from,
    /// colors each open document of its languages, in every window, as whatever now takes it
    /// (<see cref="OnLanguagesChanged"/>), and gives the languages left, for the dialog to list.
    /// </summary>
    /// <exception cref="IOException">The extension's folder couldn't be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The extension's folder can't be deleted.</exception>
    internal IReadOnlyList<CodeLanguage> RemoveLanguage(CodeLanguage language) {
        try {
            catalog.Remove(language);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to remove the imported language {Language}", language.Name);
            throw;
        }

        return catalog.Languages;
    }

    /// <summary>
    /// Before the languages change, imported or removed in this window or another: keeps the language
    /// each open document's name gives it, for <see cref="OnLanguagesChanged"/>.
    /// </summary>
    private void OnLanguagesChanging(object? sender, EventArgs e) =>
        languagesBefore = IsDisposed ? null : LanguagesByName();

    /// <summary>After the languages changed: colors the open documents as they now say (<see cref="Recolor"/>).</summary>
    private void OnLanguagesChanged(object? sender, EventArgs e) {
        var before = languagesBefore ?? [];
        languagesBefore = null;
        if (!IsDisposed) {
            Recolor(before);
        }
    }

    /// <summary>The language each open document's name gives it, before the languages change.</summary>
    private Dictionary<EditorPage, CodeLanguage?> LanguagesByName() =>
        Tabs.Pages.ToDictionary(page => page, page => catalog.FindLanguage(page.DocumentName));

    /// <summary>
    /// After languages were imported or removed: colors each open document that was colored as its
    /// name said (<paramref name="before"/>) as the language its name gives now, and each colored as an
    /// imported language it chose, which may have changed, again, or as its name says when that
    /// language is gone. A document colored as a bundled language chosen for it, or as plain text
    /// chosen for it, stays so. Each keeps its text, selection, undo history and modified flag.
    /// </summary>
    private void Recolor(Dictionary<EditorPage, CodeLanguage?> before) {
        foreach (var page in Tabs.Pages) {
            var current = page.Language;
            var byName = catalog.FindLanguage(page.DocumentName);
            CodeLanguage? language;
            if (before.TryGetValue(page, out var wasByName) && Equals(current, wasByName)) {
                language = byName;
            } else if (current is { IsImported: true }) {
                language = catalog.Languages.Contains(current) ? current : byName;
            } else {
                continue;
            }

            // An imported language's grammar may have changed with its extension imported again.
            if (!Equals(language, current) || current is { IsImported: true }) {
                page.ChangeLanguage(language);
            }
        }

        ShowStatus();
    }

    /// <summary>Asks for a VS Code extension package to import languages from.</summary>
    private string? AskForLanguageFile() {
        using FileDialog dialog = new(
            this,
            // TRANSLATORS: The title of Windows' dialog for choosing a file. A programming language.
            _("Import Language"),
            // TRANSLATORS: A kind of file, in the dialog that chooses one.
            wildcard: FileFilter.Join(FileFilter.For(_("VS Code extensions"), "*.vsix"), FileFilter.AllFiles),
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist
        );
        return dialog.ShowModal() == StandardId.Ok ? dialog.Path : null;
    }

    /// <summary>The themes folder, or null when it couldn't be made, which is logged: then nothing can be imported.</summary>
    private string? ThemesFolder(AppFolders appFolders) {
        try {
            return appFolders.Themes;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to create the themes folder");
            return null;
        }
    }

    /// <summary>
    /// View, Change Language: asks for the language the current document is colored as
    /// (<see cref="LanguageDialog"/>), colors it so, and shows it in the status bar, then gives its
    /// editor the focus back, whether the user chose or canceled.
    /// </summary>
    private void ChangeLanguage() {
        if (Tabs.Current is not { } page) {
            return;
        }

        // A file still being read may have come in the place of an empty page while the dialog was open: the language was
        // chosen for that page.
        if (ChooseLanguage(page.Language) is { } choice && !page.IsDisposed) {
            page.ChangeLanguage(choice.Language);
            ShowStatus();
        }

        Tabs.FocusCurrent();
    }

    /// <summary>
    /// View, Command Palette: lists the commands that can be done now (<see cref="CommandPaletteDialog"/>), gives the focus
    /// back to what had it, and then runs the command chosen, as its menu item would there.
    /// </summary>
    /// <remarks>
    /// What can be done depends on where the focus is, as Edit's commands do, so the commands are asked before the dialog
    /// takes it, and the one chosen again once it's back. The explorer's commands act on the item selected in its tree, so
    /// they're listed only from there: from the editor, "Explorer: Delete" would delete a file the user isn't on.
    /// </remarks>
    private void ShowCommandPalette() {
        var focused = FindFocusToGiveBack();
        if (PaneNavigator.IsRenameField(FindFocus())) {
            // The field goes as the dialog opens, and what is run then runs from the tree: so it is asked from there.
            focused!.SetFocus();
        }

        var isInExplorer = ReferenceEquals(Navigator.Current?.Window, Explorer);
        CommandId? chosen;
        using (CommandPaletteDialog dialog = new(
            this,
            [
                .. Commands.ListEnabled().Where(command =>
                    command.Id != CommandId.CommandPalette && (isInExplorer || command.Menu != CommandMenu.Explorer)),
            ],
            Announcer
        )) {
            chosen = ShowPaletteDialog(dialog) == StandardId.Ok ? dialog.Chosen : null;
        }

        if (!IsOpen) {
            return;
        }

        FocusAgain(focused);
        if (chosen is { } id) {
            Commands.NoteUsed(id);
            Commands.Run(id);
        }
    }

    /// <summary>
    /// Go to Line: asks for a line of the current document and moves its caret there
    /// (<see cref="GoToLineDialog"/>), then gives its editor the focus, whose line the screen reader
    /// reads, whether the user went or canceled.
    /// </summary>
    private void GoToLine() {
        if (Tabs.Current is not { } page) {
            return;
        }

        // A file still being read may have come over the page while the dialog was open.
        if (GoToLineDialog.Ask(this, page, Announcer, () => NotePlaceChosen()) && Tabs.Pages.Contains(page)) {
            Tabs.Select(page);
        } else {
            Tabs.FocusCurrent();
        }
    }

    /// <summary>Puts <paramref name="message"/> in the status bar's messages field; an empty one clears it.</summary>
    internal void ShowMessage(string message) {
        ArgumentNullException.ThrowIfNull(message);

        SetField(StatusBarField.Message, message);
    }

    /// <summary>Says <paramref name="message"/>, and shows it on the status bar.</summary>
    internal void Say(string message) {
        ShowMessage(message);
        Announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>Whether the window is there still, and isn't closing.</summary>
    internal bool IsOpen => !IsDisposed && !IsBeingDeleted;

    /// <summary>File, Open Folder: asks for a folder and opens it in the explorer.</summary>
    private async Task ChooseAndOpenFolderAsync() {
        if (ChooseFolder() is { } folder) {
            await OpenFolderAsync(folder);
        }
    }

    /// <summary>Asks for a folder to open, starting in the open one.</summary>
    private string? AskForFolder() {
        using DirDialog dialog = new(
            this,
            // TRANSLATORS: The title of Windows' dialog for choosing a folder.
            _("Open Folder"),
            Workspace?.Root ?? String.Empty,
            DirDialogStyle.Default | DirDialogStyle.DirectoryMustExist
        );
        return dialog.ShowModal() == StandardId.Ok ? dialog.Path : null;
    }

    /// <summary>
    /// Closes every tab, those with changes first, each asking whether to save them, without the
    /// focus passing through each editor in turn: the caller puts it where it goes. A tab kept, when
    /// the user canceled, takes the focus.
    /// </summary>
    /// <returns>Whether every tab closed: false when the user canceled, or a save didn't happen.</returns>
    private async Task<bool> CloseAllTabsAsync() {
        foreach (var page in Tabs.Pages.Where(page => page.Document.IsModified).ToList()) {
            if (Tabs.Pages.Contains(page) && !await Tabs.CloseAsync(page, moveFocus: false)) {
                return false;
            }
        }

        foreach (var page in Tabs.Pages.ToList()) {
            if (Tabs.Pages.Contains(page) && !await Tabs.CloseAsync(page, moveFocus: false)) {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// File, Open Recent: pops up the folders and files opened lately (<see cref="RecentMenu"/>), at
    /// the top left of the window; the one chosen opens.
    /// </summary>
    private void ShowRecentMenu() {
        using var menu = RecentMenu.Build(
            Recent.Folders,
            Recent.Files,
            async (path, isFolder) => await OpenRecentAsync(path, isFolder)
        );
        // Modal: the item chosen starts opening before it returns.
        PopupMenu(menu, new Point(0, 0));
    }

    /// <summary>
    /// Opens a folder or file of File, Open Recent; one that isn't there anymore says so, and leaves
    /// the list. One that can't be looked at stays there, and opening it says why.
    /// </summary>
    internal async Task OpenRecentAsync(string path, bool isFolder) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (isFolder) {
            await OpenFolderAsync(path);
            return;
        }

        if (await IsFileThereAsync(path) == false) {
            Recent.Remove(path);
            // TRANSLATORS: {0} is the file's path.
            ShowError(_("The file {0} isn't there anymore.", path));
            return;
        }

        await OpenAsync(path);
    }

    /// <summary>
    /// Whether a file this computer reaches is there still, at <paramref name="path"/>, a full path; null when it can't be
    /// told, as in a folder that denies access or on a share that doesn't answer.
    /// </summary>
    internal async Task<bool?> IsFileThereAsync(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        try {
            var info = await WorkspaceOf(path).GetInfoAsync(path, CancellationToken.None);
            return info is not null && !IgnoreRules.IsFolder(info.Kind);
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to look for the file {Path}", path);
            return error.Error == WorkspaceError.NotFound ? false : null;
        }
    }

    /// <summary>
    /// File, New Window: another main window, with the same settings and one new untitled document,
    /// shown with the focus in its editor.
    /// </summary>
    private void OpenNewWindow() {
        MainWindow window = new(folders, settings, createAnnouncer, associations, catalog, Notifications, updates, RipgrepController) {
            ShowNewWindow = ShowNewWindow,
        };
        Session?.Attach(window);
        WindowOpened?.Invoke(this, window);
        ShowNewWindow(window);
    }

    /// <summary>
    /// View, Explorer: shows the explorer, if it's hidden, and gives its tree the focus, which the
    /// screen reader names "Explorer"; with the focus in it already, hides it, the editor taking the
    /// focus, and says so.
    /// </summary>
    private void ToggleExplorer() {
        if (Workspace is null) {
            return;
        }

        if (Splitter.IsPaneShown && ReferenceEquals(Navigator.Current?.Window, Explorer)) {
            // The focus leaves first, so it never stays in a hidden window or falls to the frame.
            Navigator.FocusEditor();
            Splitter.HidePane();
            Announcer.Announce(_("The explorer is hidden."), AnnouncementPriority.Medium);
            return;
        }

        Splitter.ShowPane();
        Explorer.Tree.SetFocus();
    }

    /// <summary>
    /// After Wider Side Bar or Narrower Side Bar: says the side bar's new share of the window when the
    /// sash <paramref name="moved"/>, or else <paramref name="limit"/>, why it didn't.
    /// </summary>
    private void ResizeSideBar(bool moved, string limit) {
        // TRANSLATORS: {0} is a number, the side bar's share of the window's width.
        var message = moved ? _("The side bar takes {0}% of the window.", Splitter.PanePercentage) : limit;
        Announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>Wider Side Bar or Narrower Side Bar with the side bar hidden.</summary>
    private void RefuseHiddenSideBar() =>
        Announcer.Announce(_("The side bar is hidden."), AnnouncementPriority.Medium);

    /// <summary>
    /// View, Panel: shows the bottom pane and gives the focus to its current page's first control,
    /// whose name the screen reader says; or, wherever the focus is, hides it, as VS Code's Ctrl+J
    /// does, the editor taking the focus if it was in the pane, and says so.
    /// </summary>
    private void TogglePanel() {
        if (PanelSplitter.IsPaneShown) {
            if (ReferenceEquals(Navigator.Current?.Window, BottomPane)) {
                // The focus leaves first, so it never stays in a hidden window or falls to the frame.
                Navigator.FocusEditor();
            }

            var ofSearch = Search.Leave();
            PanelSplitter.HidePane();
            var hidden = _("The panel is hidden.");
            // The page that shows it is hidden with it, and the user may still be waiting for the search's end.
            Announcer.Announce(
                ofSearch.Length > 0 ? Sentences.Join(hidden, ofSearch) : hidden,
                AnnouncementPriority.Medium
            );
            return;
        }

        PanelSplitter.ShowPane();
        BottomPane.FocusCurrent();
    }

    /// <summary>
    /// View, Notifications: shows the bottom pane on its Notifications page, the focus in the list, on
    /// <paramref name="notification"/>, or on the newest one when it's null or gone.
    /// </summary>
    private void ShowNotifications(Notification? notification) {
        BottomPane.Select(NotificationsPane.PageName);
        PanelSplitter.ShowPane();
        NotificationsPane.ShowNotification(notification);
    }

    /// <summary>
    /// View, Search: shows the bottom pane on its search page, the focus in the field for what to search for, filled
    /// with the editor's selection when that is on one line. From the page itself, the field keeps what it holds: the
    /// user goes back to it to change it.
    /// </summary>
    private void ShowSearch() {
        var isThere = Window.FindFocus() is { } focused && SearchPane.IsDescendant(focused);
        var selected = !isThere && Tabs.Current is { } page ? FindReplaceController.SelectionOnOneLine(page) : null;
        BottomPane.Select(SearchPane.PageName);
        PanelSplitter.ShowPane();
        SearchPane.FocusQuery(
            // As Find does: the text itself, whatever it means in a regular expression.
            selected is not null && SearchPane.State.RegularExpression ? Regex.Escape(selected) : selected
        );
    }

    /// <summary>Whether no dialog is open over the window, which would have the focus.</summary>
    internal bool CanShowDialog => NativeMethods.IsWindowEnabled(NativeHandle);

    /// <summary>The native window that has the focus once this one comes forward: the dialog open over it, or else itself.</summary>
    internal nint Foremost => CanShowDialog ? NativeHandle : NativeMethods.GetLastActivePopup(NativeHandle);

    /// <inheritdoc/>
    IAnnouncer INotificationWindow.Announcer => Announcer;

    /// <inheritdoc/>
    bool INotificationWindow.IsReading(Notification notification) =>
        !IsDisposed && NotificationsPane.List is { HasFocus: true } && ReferenceEquals(NotificationsPane.Selected, notification);

    /// <inheritdoc/>
    void INotificationWindow.ShowNotification(Notification notification) {
        if (!IsOpen) {
            return;
        }

        BringForward();
        // A dialog over the window keeps the focus: the notification waits on the status bar and the page.
        if (CanShowDialog) {
            ShowNotifications(notification);
        }
    }

    /// <summary>
    /// A notification came or went, in any window: the page, if it's made, and the count on the status bar
    /// follow, silently, the focus where it is.
    /// </summary>
    private void OnNotificationsChanged(object? sender, EventArgs e) {
        if (!IsOpen) {
            return;
        }

        NotificationsPane.Relist();
        ShowNotificationCount();
    }

    /// <summary>Puts how many notifications the window lists on the status bar; nothing with none.</summary>
    private void ShowNotificationCount() {
        var count = Notifications.For(this).Count;
        SetField(StatusBarField.Notifications, count == 0 ? String.Empty : NotificationCountText(count));
    }

    private static string NotificationCountText(int count) =>
        // TRANSLATORS: On the status bar; {0} is how many notifications there are.
        _n("{0} notification", "{0} notifications", count, count);

    /// <summary>
    /// The width of <paramref name="field"/> in pixels, room for the longest texts it's expected to show in the
    /// interface language; -1 for the messages, which take what the others leave. The connection and the problems
    /// take next to nothing until Phases 5 and 4 fill them.
    /// </summary>
    private int WidthOf(StatusBarField field, StatusBar statusBar) {
        string[] texts = field switch {
            StatusBarField.Message => [],
            StatusBarField.Position => [PositionText((99999, 999))],
            StatusBarField.Encoding => [
                FormatNames.OfEncoding(new TextFileFormat(EngineCodePage.Utf8, true, LineEnding.Lf)),
                // As long as any legacy code page's name, which would load them all here.
                "Windows-1252",
            ],
            StatusBarField.LineEnding => [FormatNames.OfLineEnding(LineEnding.CrLf)],
            StatusBarField.Language => [EditorPage.LargeFileText],
            // Other languages have a form of their own for some of these.
            StatusBarField.Notifications => [NotificationCountText(21), NotificationCountText(22), NotificationCountText(99)],
            _ => [String.Empty],
        };
        return texts.Length == 0 ? -1 : texts.Max(text => statusBar.GetTextExtent(text).Width) + FromDip(FieldGap);
    }

    /// <summary>
    /// Brings the window to the front: shown, restored if it's minimized, and made the foreground window. With a dialog open
    /// over it, the dialog is made that, and takes the window along: the window itself would take the focus from the dialog,
    /// and no key does anything there then.
    /// </summary>
    private void BringToFront() {
        if (!IsOpen) {
            return;
        }

        if (IsMinimized) {
            Restore();
        } else if (!IsShown) {
            Show();
        }

        if (CanShowDialog) {
            Raise();
        } else {
            NativeMethods.SetForegroundWindow(Foremost);
        }
    }

    /// <summary>
    /// After Taller Panel or Shorter Panel: says the bottom pane's new share of the window when the
    /// sash <paramref name="moved"/>, or else <paramref name="limit"/>, why it didn't.
    /// </summary>
    private void ResizePanel(bool moved, string limit) {
        // TRANSLATORS: {0} is a number, the panel's share of the window's height.
        var message = moved ? _("The panel takes {0}% of the window.", PanelSplitter.PanePercentage) : limit;
        Announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>Taller Panel or Shorter Panel with the bottom pane hidden.</summary>
    private void RefuseHiddenPanel() =>
        Announcer.Announce(_("The panel is hidden."), AnnouncementPriority.Medium);

    /// <summary>
    /// Puts the bottom pane back as the session kept it, silently, the focus staying where it is. A
    /// page no longer there leaves the first one current.
    /// </summary>
    private void RestoreBottomPane(WindowState state) {
        if (state.BottomPaneHeight is { } height) {
            PanelSplitter.PaneSize = height;
        }

        if (state.Search is { } search) {
            SearchPane.State = search;
        }

        if (state.BottomPanePage is { } name && !BottomPane.Select(name)) {
            logger.Warning("Not restoring the bottom pane's page {Name}: there is no such page", name);
        }

        if (state.BottomPaneVisible) {
            PanelSplitter.ShowPane();
        }
    }

    /// <summary>File, Open: asks for a file and opens it; canceled, the focus goes back where it was.</summary>
    private async Task ChooseAndOpenAsync() {
        var focused = Window.FindFocus();
        string path;
        using (FileDialog dialog = new(
            this,
            // TRANSLATORS: The title of Windows' dialog for opening a file.
            _("Open"),
            wildcard: FileFilter.AllFiles,
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist
        )) {
            if (dialog.ShowModal() != StandardId.Ok) {
                FocusAgain(focused);
                return;
            }

            path = dialog.Path;
        }

        await OpenAsync(path);
    }

    /// <summary>
    /// Opens the folder <paramref name="getFolder"/> gives, creating it if it's missing, in File
    /// Explorer, or says why it can't.
    /// </summary>
    private void OpenInExplorer(Func<string> getFolder) {
        string folder;
        try {
            folder = getFolder();
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to create a folder to open");
            // TRANSLATORS: {0} is a sentence that says why.
            ShowError(_("Stilion couldn't create the folder. {0}", FailureMessages.Reason(error)));
            return;
        }

        if (!OpenFolder(folder)) {
            logger.Warning("Windows couldn't open the folder {Folder}", folder);
            // TRANSLATORS: {0} is the folder's path.
            ShowError(_("Windows couldn't open the folder {0}.", folder));
        }
    }

    /// <summary>
    /// Puts the document's name, and whether it's modified, in the title, unless it says that already.
    /// </summary>
    private void ShowTitle() {
        var folderName = Workspace?.DisplayName;
        var title = Tabs.Current is { } page
            ? FormatTitle(page.Document.ShownName, page.Document.IsModified, folderName)
            : folderName is null ? App.Name : _("{0} - {1}", folderName, App.Name);
        if (!String.Equals(title, Title, StringComparison.Ordinal)) {
            Title = title;
        }
    }

    /// <summary>Puts every field in the status bar, for the current document, or empty with none open.</summary>
    private void ShowStatus() {
        if (Tabs.Current is not { } page) {
            shownPosition = (-1, -1);
            SetField(StatusBarField.Position, String.Empty);
            SetField(StatusBarField.Encoding, String.Empty);
            SetField(StatusBarField.LineEnding, String.Empty);
            SetField(StatusBarField.Language, String.Empty);
            return;
        }

        var format = page.Document.Format;
        shownPosition = ReadPosition(page);
        SetField(StatusBarField.Position, PositionText(shownPosition));
        SetField(StatusBarField.Encoding, FormatNames.OfEncoding(format));
        SetField(StatusBarField.LineEnding, FormatNames.OfLineEnding(format.LineEnding));
        SetField(StatusBarField.Language, RightToLeftText.Show(page.LanguageName));
    }

    /// <summary>
    /// When the application is idle, after a key, a click or an edit: shows the insertion point's
    /// line and column again if either changed. Typing that stays on its line changes the column,
    /// scrolling changes neither.
    /// </summary>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        // Ctrl released where nothing heard it, after Ctrl+Tab: the switch it asked for happens now.
        Switcher.ReleaseIfControlUp();
        if (Tabs.Current is not { } page || page.IsDisposed) {
            return;
        }

        var position = ReadPosition(page);
        if (position == shownPosition) {
            return;
        }

        shownPosition = position;
        SetField(StatusBarField.Position, PositionText(position));
    }

    /// <summary>"Line 12, column 5", for a line and column counted from 1.</summary>
    private static string PositionText((int Line, int Column) position) =>
        // TRANSLATORS: On the status bar: where the insertion point is.
        _("Line {0}, column {1}", position.Line, position.Column);

    /// <summary>
    /// The insertion point's line and column, both counted from 1, as the file counts them
    /// (<see cref="EditorPage.Lines"/>): a wrapped line is one line, and a soft line break (VT) is a
    /// character of its line.
    /// </summary>
    private static (int Line, int Column) ReadPosition(EditorPage page) {
        var lines = page.Lines;
        var position = Math.Clamp(page.Editor.InsertionPoint, 0, lines.Length);
        return (lines.GetLine(position) + 1, lines.GetColumn(position));
    }

    /// <summary>Puts <paramref name="text"/> in <paramref name="field"/>, unless it shows that already.</summary>
    private void SetField(StatusBarField field, string text) {
        var index = (int)field;
        if (String.Equals(shownFields[index], text, StringComparison.Ordinal)) {
            return;
        }

        shownFields[index] = text;
        SetStatusText(text, index);
    }
}
