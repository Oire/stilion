using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Ui;

/// <summary>
/// The coloring spike's window: one rich text control filling a frame, where the coloring
/// pipeline is built and measured, with a menu to open a file, switch between Light+ and Dark+,
/// and turn coloring off and on, and a status bar that shows the line of the insertion point, how
/// many lines the text has, and how long coloring the text took when it was loaded.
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
    private readonly TextColorizer colorizer;
    private IGrammar? grammar;
    private ColoringController? coloring;
    private bool isDarkTheme;
    private bool isColoringOn = true;
    private bool canRedo;
    private int textEnd;
    private string coloringStatus = String.Empty;
    private int shownLine;
    private int shownLineCount;

    public SpikeWindow() : base(null, App.Name) {
        Size = FromDip(InitialSize);
        lightPlus = catalog.LoadTheme(ThemeName.LightPlus);
        darkPlus = catalog.LoadTheme(ThemeName.DarkPlus);
        grammar = catalog.FindGrammar(InitialExtension);

        // Rich2 is the Windows RichEdit control, which WxKit's SetStyles colors through TOM. On
        // Windows it counts a line break as one character, as Value does, so positions in one are
        // positions in the other. Tab types a tab, as in any editor; code lines don't wrap.
        Editor = new TextCtrl(
            this,
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap
        );
        // Before anything can ask for it: RichEdit's own UI Automation provider makes every color
        // noisy and slow once a client has it (docs/spikes/coloring.md).
        UiaProviderBlocker = UiaProviderBlocker.Attach(Editor);
        colorizer = new TextColorizer(Editor);
        // Every paste is plain text, in the format of the text around it.
        Editor.Bind(EventType.ControlTextPaste, OnPaste);
        // The editor has no name: it fills the frame, with no label before it, and wxWidgets'
        // SetAccessibleName replaces RichEdit's MSAA object, whose role then reads as a client
        // area rather than text. Phase 1 names it through MSAA's Dynamic Annotation
        // (docs/spikes/coloring.md).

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
        // Beside the coloring controller's: each skips the event, so both run.
        Editor.Idle += OnEditorIdle;

        Restart();
    }

    /// <summary>The text control the code is shown and edited in.</summary>
    internal TextCtrl Editor { get; }

    /// <summary>
    /// Refuses the editor's own UI Automation provider, so UI Automation clients read it through UI
    /// Automation's own RichEdit proxy.
    /// </summary>
    internal UiaProviderBlocker UiaProviderBlocker { get; }

    /// <summary>Keeps the editor's lines in view colored.</summary>
    /// <exception cref="InvalidOperationException">Coloring is off, or the file's language has no grammar.</exception>
    internal ColoringController Coloring =>
        coloring ?? throw new InvalidOperationException("Coloring is off, or the file's language has no grammar.");

    /// <summary>The theme the editor is colored with: Light+, or Dark+ when <see cref="IsDarkTheme"/> is set.</summary>
    internal ThemeColors Theme => isDarkTheme ? darkPlus : lightPlus;

    /// <summary>Whether the editor is colored with Dark+ rather than Light+. Setting it re-colors the text.</summary>
    internal bool IsDarkTheme {
        get => isDarkTheme;
        set {
            isDarkTheme = value;
            darkThemeItem.IsChecked = value;
            Restart();
        }
    }

    /// <summary>
    /// Whether the editor is colored. Turned off, the text is all in the theme's default color, on
    /// the theme's background.
    /// </summary>
    internal bool IsColoringOn {
        get => isColoringOn;
        set {
            isColoringOn = value;
            coloringItem.IsChecked = value;
            Restart();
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
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(extension);

        coloring?.Dispose();
        coloring = null;
        grammar = catalog.FindGrammar(extension);
        // The control knows only \n, which keeps its positions and Value's in step.
        Editor.ChangeValue(text.ReplaceLineEndings("\n"));
        Editor.EmptyUndoBuffer();
        Editor.DiscardEdits();
        Editor.InsertionPoint = 0;
        Restart();
        Editor.SetFocus();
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
        Title = _("{0} - {1}", Path.GetFileName(path), App.Name);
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
    /// Colors the editor from the start for the theme and whether coloring is on: the background,
    /// then either a new controller, which sets the default color and colors the lines in view, or
    /// the default color alone, set again after each undo or redo and on text written at the end.
    /// The text, the selection, the undo history and the modified flag stay as they are.
    /// </summary>
    private void Restart() {
        coloring?.Dispose();
        coloring = null;
        Editor.TextChanged -= OnTextChangedWithoutColoring;

        var theme = Theme;
        Editor.BackgroundColor = TextColorizer.ToColor(theme.DefaultBackground);
        if (isColoringOn && grammar is not null) {
            coloring = new ColoringController(Editor, grammar, theme);
            ShowColoringTime(coloring);
            return;
        }

        SetDefaultColor();
        canRedo = Editor.CanRedo;
        textEnd = Editor.LastPosition;
        Editor.TextChanged += OnTextChangedWithoutColoring;

        ShowColoringStatus(isColoringOn ? _("This kind of file has no coloring.") : _("Coloring is off."));
    }

    /// <summary>
    /// With no controller: after an undo or a redo, which bring text back in the formats it had
    /// when it went (another theme's colors, or the syntax colors from before coloring was turned
    /// off), sets the theme's default color again. As the controller does, an edit with anything to
    /// redo before or after it (<c>EM_CANREDO</c>) is taken for an undo or a redo; anything else
    /// is typed or pasted as plain text (<see cref="OnPaste"/>), which takes the format of the text
    /// around it, the default color, except at the end.
    /// </summary>
    /// <remarks>
    /// Text written at the end of the text, after a line break or into an empty editor, takes the
    /// format of RichEdit's final paragraph mark, which <see cref="TextCtrl.SetStyles"/> can't reach
    /// (it styles up to <see cref="TextCtrl.LastPosition"/>), so it would show in the control's own
    /// color. An edit that adds text and leaves the insertion point at the end added it there: that
    /// text gets the default color.
    /// </remarks>
    private void OnTextChangedWithoutColoring(object? sender, CommandEventArgs e) {
        e.Skip();
        var isUndoOrRedo = canRedo;
        canRedo = Editor.CanRedo;
        var previousEnd = textEnd;
        textEnd = Editor.LastPosition;
        if (isUndoOrRedo || canRedo) {
            SetDefaultColor();
        } else if (textEnd > previousEnd && Editor.InsertionPoint == textEnd) {
            colorizer.Apply([new ColorRun(previousEnd, textEnd - previousEnd, Theme.DefaultForeground)]);
        }
    }

    /// <summary>
    /// Pastes the clipboard's text alone (<c>EM_PASTESPECIAL</c> with <c>CF_UNICODETEXT</c>), so it
    /// takes the format of the text around it, as typing does. Left to itself, RichEdit pastes the
    /// richest format on the clipboard, the rich text Visual Studio, WordPad and Word put there,
    /// with its colors, background, font, size, bold and italic, which coloring doesn't set back
    /// and a screen reader may announce.
    /// </summary>
    /// <remarks>
    /// Ctrl+V, Shift+Insert and the context menu's Paste all go through wxWidgets' Paste, which
    /// sends the control <c>WM_PASTE</c>; wxWidgets raises it as this event first, and handling it
    /// keeps <c>WM_PASTE</c> from RichEdit. Text dragged in and dropped doesn't come here.
    /// </remarks>
    private void OnPaste(object? sender, CommandEventArgs e) =>
        NativeMethods.SendMessage(Editor.NativeHandle, RichEdit.EmPasteSpecial, ClipboardFormat.UnicodeText, 0);

    /// <summary>
    /// Sets the theme's default color on all of the text, through <see cref="TextCtrl.SetStyles"/>,
    /// as the controller does: out of the undo history, the modified flag kept, and raising no
    /// <see cref="TextCtrl.TextChanged"/>.
    /// </summary>
    private void SetDefaultColor() => colorizer.SetDefaultColor(Theme.DefaultForeground);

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
