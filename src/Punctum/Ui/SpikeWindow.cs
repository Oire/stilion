using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Ui;

/// <summary>
/// The coloring spike's window: one <see cref="EditorPage"/> filling a frame, where the coloring
/// pipeline is built and measured, with a menu to open a file, switch between Light+ and Dark+,
/// and turn coloring off and on, and a status bar that shows the line of the insertion point, how
/// many lines the text has, and how long coloring the text took when it was loaded. Task 9 of plan
/// 002 replaces it with the main window.
/// </summary>
/// <remarks>
/// Every menu item has a mnemonic and its shortcut shown. The editor has the focus when the window
/// is shown with <see cref="ShowWithEditorFocused"/> and after a file opens. The status bar is
/// the native one, which JAWS reads with Insert+Page Down and NVDA with Insert+End.
/// </remarks>
internal sealed class SpikeWindow: Frame {
    /// <summary>The size the window opens at, in device-independent pixels.</summary>
    private static readonly Size InitialSize = new(800, 600);

    /// <summary>The extension of the language the window colors until a file is opened.</summary>
    private const string InitialExtension = ".cs";

    // Ids of the commands without a standard one, above the ids wxWidgets keeps for itself.
    internal const int DarkThemeId = 6001;
    internal const int ColoringId = 6002;

    private readonly GrammarCatalog catalog = new();
    private readonly ThemeColors lightPlus;
    private readonly ThemeColors darkPlus;
    private readonly MenuItem darkThemeItem;
    private readonly MenuItem coloringItem;
    private bool isDarkTheme;
    private string coloringStatus = String.Empty;
    private int shownLine;
    private int shownLineCount;

    public SpikeWindow() : base(null, App.Name) {
        Size = FromDip(InitialSize);
        lightPlus = catalog.LoadTheme(ThemeName.LightPlus);
        darkPlus = catalog.LoadTheme(ThemeName.DarkPlus);

        Page = new EditorPage(this, catalog, lightPlus);
        Page.SetLanguage(InitialExtension);

        Menu file = new();
        file.Append(StandardId.Open, _("&Open...\tCtrl+O")).Click += (_, _) => ChooseAndOpen();
        file.AppendSeparator();
        file.Append(StandardId.Exit, _("E&xit\tAlt+F4")).Click += (_, _) => Close();
        Menu view = new();
        darkThemeItem = view.Append(DarkThemeId, _("&Dark Theme\tCtrl+Shift+D"), kind: MenuItemKind.Check);
        darkThemeItem.Click += (_, _) => IsDarkTheme = !IsDarkTheme;
        coloringItem = view.Append(ColoringId, _("&Coloring\tCtrl+Shift+C"), kind: MenuItemKind.Check);
        coloringItem.Click += (_, _) => IsColoringOn = !IsColoringOn;
        coloringItem.IsChecked = true;
        MenuBar bar = new();
        bar.Append(file, _("&File"));
        bar.Append(view, _("&View"));
        MenuBar = bar;

        // The native status bar, which screen readers read on request. Menu items have no help
        // text to show in it.
        CreateStatusBar();
        // Beside the page's and the coloring controller's: each skips the event, so all run.
        Editor.Idle += OnEditorIdle;

        ShowColoringState();
    }

    /// <summary>The editor page filling the window.</summary>
    internal EditorPage Page { get; }

    /// <summary>The text control the code is shown and edited in.</summary>
    internal TextCtrl Editor => Page.Editor;

    /// <summary>
    /// Refuses the editor's own UI Automation provider, so UI Automation clients read it through UI
    /// Automation's own RichEdit proxy.
    /// </summary>
    internal UiaProviderBlocker UiaProviderBlocker => Page.UiaProviderBlocker;

    /// <summary>Keeps the editor's lines in view colored.</summary>
    /// <exception cref="InvalidOperationException">Coloring is off, or the file's language has no grammar.</exception>
    internal ColoringController Coloring => Page.Coloring;

    /// <summary>The theme the editor is colored with: Light+, or Dark+ when <see cref="IsDarkTheme"/> is set.</summary>
    internal ThemeColors Theme => isDarkTheme ? darkPlus : lightPlus;

    /// <summary>Whether the editor is colored with Dark+ rather than Light+. Setting it re-colors the text.</summary>
    internal bool IsDarkTheme {
        get => isDarkTheme;
        set {
            isDarkTheme = value;
            darkThemeItem.IsChecked = value;
            Page.Theme = Theme;
            ShowColoringState();
        }
    }

    /// <summary>
    /// Whether the editor is colored. Turned off, the text is all in the theme's default color, on
    /// the theme's background.
    /// </summary>
    internal bool IsColoringOn {
        get => Page.IsColoringOn;
        set {
            coloringItem.IsChecked = value;
            Page.IsColoringOn = value;
            ShowColoringState();
        }
    }

    /// <summary>The text the status bar shows.</summary>
    internal string StatusText => StatusBar?.GetStatusText() ?? String.Empty;

    /// <summary>Shows the window with the focus in the editor, where typing and the screen reader start.</summary>
    internal void ShowWithEditorFocused() {
        Show();
        Editor.SetFocus();
    }

    /// <summary>
    /// Shows <paramref name="text"/> in the editor as a file just opened: unmodified, with nothing
    /// to undo, the insertion point at the start, colored with the grammar for
    /// <paramref name="extension"/>, and the focus in the editor.
    /// </summary>
    /// <param name="text">The file's text; its line breaks may be <c>\r\n</c>, <c>\r</c> or <c>\n</c>.</param>
    /// <param name="extension">
    /// The file's extension with its dot, as <see cref="Path.GetExtension(String)"/> gives it.
    /// </param>
    internal void ShowText(string text, string extension) {
        Page.ShowText(text, extension);
        ShowColoringState();
    }

    /// <summary>Opens the file at <paramref name="path"/>, or says why it can't.</summary>
    internal void Open(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        string text;
        try {
            text = File.ReadAllText(path);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            MessageBox.Show(
                _("Punctum couldn't open {0}. {1}", path, error.Message),
                App.Name,
                MessageDialogStyle.Ok | MessageDialogStyle.IconError,
                this
            );
            Editor.SetFocus();
            return;
        }

        // Before the text is shown and colored: the screen reader reads the title when the window
        // comes back to the front, which may be before then.
        var name = Path.GetFileName(path);
        Title = _("{0} - {1}", name, App.Name);
        Page.DocumentName = name;
        ShowText(text, Path.GetExtension(path));
    }

    /// <summary>Asks for a file and opens it.</summary>
    private void ChooseAndOpen() {
        using FileDialog dialog = new(
            this,
            _("Open"),
            wildcard: _(
                "Code files (*.cs;*.php;*.cpp;*.h;*.hpp;*.js)|*.cs;*.php;*.cpp;*.h;*.hpp;*.js|All files (*.*)|*.*"
            ),
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist
        );
        if (dialog.ShowModal() == StandardId.Ok) {
            Open(dialog.Path);
        } else {
            Editor.SetFocus();
        }
    }

    /// <summary>
    /// After the page colored the text from the start (a file shown, the theme or coloring
    /// switched): puts what coloring did in the status bar.
    /// </summary>
    private void ShowColoringState() {
        if (Page.IsColored) {
            ShowColoringTime(Page.Coloring);
        } else {
            ShowColoringStatus(Page.IsColoringOn ? _("This kind of file has no coloring.") : _("Coloring is off."));
        }
    }

    /// <summary>
    /// Puts the theme and the time the controller took to color the text in the status bar: the
    /// theme, since switching it by its shortcut says nothing else. Only on loading: a file opened,
    /// the theme or coloring switched. Not after typing or scrolling, since a screen reader may
    /// announce the status bar's change, which would mix with what it says of the typing
    /// (<c>--measure-coloring</c> times each keystroke instead).
    /// </summary>
    private void ShowColoringTime(ColoringController controller) {
        var milliseconds = controller.LastColoring.Total.TotalMilliseconds;
        ShowColoringStatus(
            isDarkTheme
                ? _("Dark+, colored in {0:0.0} ms.", milliseconds)
                : _("Light+, colored in {0:0.0} ms.", milliseconds)
        );
    }

    /// <summary>
    /// Keeps <paramref name="text"/> as what the status bar says of coloring, and shows it after the
    /// insertion point's line and the line count, read again since the text may have changed.
    /// </summary>
    private void ShowColoringStatus(string text) {
        coloringStatus = text;
        (shownLine, shownLineCount) = ReadLines();
        ShowStatus();
    }

    /// <summary>
    /// When the application is idle, after a key, a click or an edit: shows the insertion point's
    /// line and the line count again if either changed. Not otherwise, so typing within a line or
    /// scrolling leaves the status bar alone (<see cref="ShowColoringTime"/>).
    /// </summary>
    private void OnEditorIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        var (line, lineCount) = ReadLines();
        if (line == shownLine && lineCount == shownLineCount) {
            return;
        }

        (shownLine, shownLineCount) = (line, lineCount);
        ShowStatus();
    }

    /// <summary>
    /// The insertion point's line, counted from 0, and how many lines the editor has, read from
    /// RichEdit (<c>EM_EXLINEFROMCHAR</c> and <c>EM_GETLINECOUNT</c>), which goes from characters to
    /// lines even where it hasn't laid the lines out yet. An empty editor has one line.
    /// </summary>
    private (int Line, int LineCount) ReadLines() {
        var handle = Editor.NativeHandle;
        var line = (int)NativeMethods.SendMessage(handle, RichEdit.EmExLineFromChar, 0, Editor.InsertionPoint);
        var lineCount = (int)NativeMethods.SendMessage(handle, RichEdit.EmGetLineCount, 0, 0);
        return (line, Math.Max(lineCount, line + 1));
    }

    /// <summary>
    /// Puts the line, the line count and what coloring did in the status bar, unless it already says
    /// that: a screen reader may announce each change.
    /// </summary>
    private void ShowStatus() {
        var text = _("Line {0} of {1}. {2}", shownLine + 1, shownLineCount, coloringStatus);
        if (!String.Equals(text, StatusText, StringComparison.Ordinal)) {
            SetStatusText(text);
        }
    }
}
