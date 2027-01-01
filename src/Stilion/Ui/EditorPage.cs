using System.Diagnostics;
using Indentation = Oire.Stilion.Engine.EditorConfig.Indentation;
using Oire.Stilion.Coloring;
using Oire.Stilion.Coloring.Tom;
using Oire.Stilion.Documents;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Utils.Constants;
using Serilog;
using TextMateSharp.Grammars;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using ControlText = Oire.Stilion.Engine.Utils.Constants.ControlText;

namespace Oire.Stilion.Ui;

/// <summary>
/// One document's editor: a panel holding the RichEdit text control the code is shown and edited
/// in, named for screen readers after its document, with the one <see cref="TextChangeTracker"/>
/// that turns each edit into a <see cref="TextChange"/> for coloring, undo announcements and
/// language servers alike (<see cref="Edited"/>), the text's lines as the file counts them
/// (<see cref="Lines"/>), and its coloring.
/// </summary>
/// <remarks>
/// <para>
/// Text goes into the control through <see cref="ShowText"/> or <see cref="SetText"/>, never the
/// control's own <see cref="TextCtrl.ChangeValue"/>, which would leave the tracker behind: its next
/// edit would then be taken for everything that differs from the text the tracker last saw.
/// </para>
/// <para>
/// Every paste and every drop is plain text (<see cref="TextCtrl.AcceptsOnlyPlainText"/>), and
/// nothing typed or pasted is a soft line break (VT), which RichEdit counts as a line
/// of its own while the text, the tokenizer and the tracker don't: Shift+Enter types a line break
/// as Enter does, and a pasted VT or <c>\r</c> becomes <c>\n</c>. A file, or text dropped, may
/// still hold one; every line the user sees comes from <see cref="Lines"/>, which counts it as an
/// ordinary character, never from RichEdit's display lines.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class EditorPage: Panel {
    /// <summary>
    /// How many characters on either side of where an edit can be the page reads besides, to see
    /// that the edit lay within what it read (<see cref="TryFindChangeNearSelection"/>).
    /// </summary>
    private const int EditMargin = 64;

    /// <summary>Millimeters in an inch.</summary>
    private const double MillimetersPerInch = 25.4;

    private readonly GrammarCatalog catalog;
    private readonly TextColorizer colorizer;
    private readonly TextChangeTracker changes = new(String.Empty);
    private readonly ILogger logger = Log.ForContext<EditorPage>();
    private ThemeColors theme;
    private IGrammar? grammar;
    private ColoringController? coloring;
    private bool isColoringOn = true;
    private int selectionStart;
    private int selectionLength;
    private bool canRedo;
    private Indentation indentation = Indentation.Default;
    private EditorFont textFont = EditorFont.Default;

    /// <summary>
    /// Whether the font changed since the page was made, so text an undo or a redo brings back may
    /// be in a font it had before.
    /// </summary>
    private bool hasFontChanged;

    /// <summary>
    /// What the edits raised now are: an undo or a redo while <see cref="Undo"/> or <see cref="Redo"/>
    /// runs the control's, otherwise <see cref="EditKind.Edit"/>.
    /// </summary>
    private EditKind runningKind = EditKind.Edit;

    /// <summary>
    /// Whether a key, a paste or a cut has come since the last idle time and the last edit, so the
    /// next edit is one made at the selection (<see cref="TryFindChangeNearSelection"/>).
    /// </summary>
    private bool isEditExpected;

    /// <summary>
    /// Creates the page in <paramref name="parent"/>, empty and untitled, in
    /// <paramref name="theme"/>'s default color until a language is chosen (<see cref="SetLanguage"/>
    /// or <see cref="ShowText"/>).
    /// </summary>
    /// <param name="parent">The window the page fills.</param>
    /// <param name="catalog">Where the grammars come from.</param>
    /// <param name="theme">The theme the text is colored with.</param>
    public EditorPage(Window parent, GrammarCatalog catalog, ThemeColors theme) : base(parent) {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(theme);

        this.catalog = catalog;
        this.theme = theme;

        // Rich2 is the Windows RichEdit control, which WxKit's SetStyles colors through TOM. On
        // Windows it counts a line break as one character, as Value does, so positions in one are
        // positions in the other. Tab types a tab, as in any editor. DontWrap gives the horizontal
        // scroll bar, which RichEdit shows only with it; lines wrap through IsWordWrapped. The
        // selection stays shown without the focus, so a match Find selects shows while the Find
        // dialog has it. Code stays left to right in a window laid out right to left.
        Editor = TextDirection.MakeLeftToRight(this, () => new TextCtrl(
            this,
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap
                | TextCtrlStyle.NoHideSelection
        ));
        // Before anything can ask for it: RichEdit's own UI Automation provider makes every color
        // noisy and slow once a client has it (docs/spikes/coloring.md).
        UiaProviderBlocker = UiaProviderBlocker.Attach(Editor);
        // Unwrapped, RichEdit scrolls one character and repaints per key past the edge; by thirds, as
        // the Edit control does, the keys in between scroll nothing.
        SidewaysScroller = SidewaysScroller.Attach(Editor);
        // A paste goes through OnPaste, a drop through this alone.
        Editor.AcceptsOnlyPlainText = true;
        // TRANSLATORS: The name of a new file until it's saved.
        Document = new Document(Editor, _("Untitled"));
        NameEditor();
        Indenter = new AutoIndenter(this);
        colorizer = new TextColorizer(Editor);
        Viewport = new Viewport(Editor, Lines);

        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(Editor, new SizerFlags(1).Expand());
        Sizer = sizer;

        Editor.TextChanged += OnTextChanged;
        Editor.KeyDown += OnKeyDown;
        Editor.CharTyped += OnCharTyped;
        Editor.Cutting += OnCut;
        // Beside the coloring controller's: each skips the event, so both run.
        Editor.Idle += OnIdle;
        // A paste's line breaks and VT become \n.
        Editor.Pasting += OnPaste;
        ClipboardHandler = ClipboardHandler.AttachToEditor(Editor);

        ApplyFont(0, Editor.LastPosition);
        SetTabStop();

        Restart();
    }

    /// <summary>Raised after each edit of the text, typed, pasted, undone or redone, with what changed.</summary>
    /// <remarks>
    /// Raised before the page's own handling of the edit, coloring with no controller, and never for
    /// text put in with <see cref="ShowText"/> or <see cref="SetText"/>. Coloring raises none.
    /// </remarks>
    public event EventHandler<EditedEventArgs>? Edited;

    /// <summary>The text control the code is shown and edited in.</summary>
    internal TextCtrl Editor { get; }

    /// <summary>
    /// How many times the text changed since the page was made: once for each edit, one there was too little memory to
    /// find included (<see cref="IsBehind"/>), and for text put in with <see cref="SetText"/>. A save compares it before
    /// and after its write to know whether the text it wrote is still the text shown.
    /// </summary>
    internal int EditCount { get; private set; }

    /// <summary>
    /// Whether an input method is composing text in the editor now (Windows' IME, for Chinese,
    /// Japanese or Korean): the characters being composed are in the text, not yet chosen, so nothing
    /// saves them meanwhile.
    /// </summary>
    internal bool IsComposing {
        get {
            var handle = Editor.NativeHandle;
            var context = NativeMethods.ImmGetContext(handle);
            if (context == 0) {
                return false;
            }

            try {
                return NativeMethods.ImmGetCompositionStringW(context, InputMethod.GcsCompStr, 0, 0) > 0;
            } finally {
                NativeMethods.ImmReleaseContext(handle, context);
            }
        }
    }

    /// <summary>
    /// Refuses the editor's own UI Automation provider, so UI Automation clients read it through UI
    /// Automation's own RichEdit proxy.
    /// </summary>
    internal UiaProviderBlocker UiaProviderBlocker { get; }

    /// <summary>
    /// Scrolls the editor sideways by a third of its width ahead of the caret, while lines don't
    /// wrap (<see cref="IsWordWrapped"/>).
    /// </summary>
    internal SidewaysScroller SidewaysScroller { get; }

    /// <summary>
    /// The editor's context menu, which the window gives it, since its items run the window's
    /// commands; null until then.
    /// </summary>
    internal EditorContextMenu? EditorContextMenu { get; set; }

    /// <summary>The document the editor holds: its file, its format, its language, and whether it's modified.</summary>
    internal Document Document { get; }

    /// <summary>Runs the editor's Cut and Copy, and says when another program has the clipboard, for a paste too.</summary>
    internal ClipboardHandler ClipboardHandler { get; }

    /// <summary>What Enter, Tab and Shift+Tab do in the editor.</summary>
    internal AutoIndenter Indenter { get; }

    /// <summary>
    /// How the text is indented: what Tab puts in and Shift+Tab takes away, and how wide a tab shows,
    /// which the editor's default tab stop follows (<see cref="TextCtrl.SetDefaultTabInterval"/>). 4 spaces, and a tab
    /// 4 columns wide, until the document's <c>.editorconfig</c> says otherwise
    /// (<see cref="ApplyEditorConfig"/>).
    /// </summary>
    internal Indentation Indentation {
        get => indentation;
        set {
            ArgumentNullException.ThrowIfNull(value);
            var isSameWidth = value.TabWidth == indentation.TabWidth;
            indentation = value;
            if (!isSameWidth) {
                SetTabStop();
            }
        }
    }

    /// <summary>
    /// The text's lines as the file has them, split at <c>\n</c> alone, kept up to date with each
    /// edit before <see cref="Edited"/> is raised: every line and column the user sees comes from here.
    /// The change tracker keeps them, the same object for the page's life. While the page <see cref="IsBehind"/>, they are
    /// those of the text before.
    /// </summary>
    internal LineMap Lines => changes.Lines;

    /// <summary>
    /// The text as the editor holds it, its line breaks <c>\n</c>, kept up to date with each edit
    /// before <see cref="Edited"/> is raised. Each read builds the string anew, and first catches up with the editor if
    /// the page <see cref="IsBehind"/> (<see cref="CatchUp"/>): it's never an older text.
    /// </summary>
    /// <exception cref="OutOfMemoryException">It's a large one, and there's too little memory.</exception>
    internal string Text {
        get {
            CatchUp();
            return changes.Text;
        }
    }

    /// <summary>
    /// Whether the editor holds an edit the page couldn't find, since comparing the whole text takes more memory than was
    /// free: <see cref="Lines"/> and <see cref="GetText"/> are of the text before it, and <see cref="Edited"/> wasn't
    /// raised. The next edit, or <see cref="CatchUp"/>, finds both as one change.
    /// </summary>
    internal bool IsBehind { get; private set; }

    /// <summary>Called before the editor's whole text is read to find an edit; null for nothing. Tests have it fail.</summary>
    internal Action? BeforeReadingWhole { get; set; }

    /// <summary>
    /// How many edits the page found by reading only around the selection, never the whole text
    /// (<see cref="TryFindChangeNearSelection"/>), for tests.
    /// </summary>
    internal int EditsFoundNearSelection { get; private set; }

    /// <summary>The text lines in view, counted as <see cref="Lines"/> counts them.</summary>
    internal Viewport Viewport { get; }

    /// <summary>
    /// Whether the editor wraps long lines to its window, through
    /// <see cref="TextCtrlStyle.DontWrap"/>. Off when the page is created; the window
    /// sets it from the settings. Changing it keeps the text line at the top of the view at the top,
    /// and leaves the text, the selection, the undo history and the modified flag as they are,
    /// raising no <see cref="Edited"/>. Wrapped, the horizontal scroll bar, with nothing to scroll,
    /// is hidden, and <see cref="SidewaysScroller"/> is off. The lines that came into view are
    /// colored at once.
    /// </summary>
    internal bool IsWordWrapped {
        get => !Editor.Style.HasFlag(TextCtrlStyle.DontWrap);
        set {
            if (value == IsWordWrapped) {
                return;
            }

            var firstLine = Viewport.FirstVisibleLine;
            Editor.Style = value ? Editor.Style & ~TextCtrlStyle.DontWrap : Editor.Style | TextCtrlStyle.DontWrap;
            Viewport.ScrollToLine(firstLine);
            SidewaysScroller.IsOn = !value;
            // The first line and the selection stay, so the idle check would find nothing moved.
            coloring?.ColorVisibleLines();
        }
    }

    /// <summary>
    /// The name of the document the editor holds, which screen readers say as the editor's name:
    /// its file's name, or its untitled name (<see cref="UntitledName"/>) until it has a file.
    /// </summary>
    internal string DocumentName => Document.Name;

    /// <summary>
    /// The name the document goes by until it has a file: "Untitled" until the tabs number it, as
    /// "Untitled 1". Setting it renames the editor for screen readers while the document is untitled.
    /// </summary>
    internal string UntitledName {
        get => Document.UntitledName;
        set {
            Document.UntitledName = value;
            NameEditor();
        }
    }

    /// <summary>Keeps the editor's lines in view colored.</summary>
    /// <exception cref="InvalidOperationException">Coloring is off, or the file's language has no grammar.</exception>
    internal ColoringController Coloring =>
        coloring ?? throw new InvalidOperationException("Coloring is off, or the file's language has no grammar.");

    /// <summary>Whether a controller colors the text: coloring is on, and the language has a grammar.</summary>
    internal bool IsColored => coloring is not null;

    /// <summary>Whether the text's language has a grammar to color it with.</summary>
    internal bool HasGrammar => grammar is not null;

    /// <summary>
    /// The name of the text's language, as VS Code shows it, such as "C#": "Plain Text" until a
    /// language is chosen, and for an extension no bundled language takes.
    /// </summary>
    internal string LanguageName => Document.LanguageName;

    /// <summary>What stands for the language of a file too large to be colored: the longest the status bar shows.</summary>
    internal static string LargeFileText =>
        // TRANSLATORS: What the status bar says of a file that is too large to be colored.
        _("Plain Text, large file");

    /// <summary>The theme the editor is colored with. Setting it colors the text again.</summary>
    internal ThemeColors Theme {
        get => theme;
        set {
            ArgumentNullException.ThrowIfNull(value);
            theme = value;
            Restart();
        }
    }

    /// <summary>
    /// The font the text is shown in: the default settings' (<see cref="EditorFont.Default"/>) until
    /// the window sets the one its settings name. Setting it puts it on all of the text through
    /// <see cref="TextCtrl.SetStyles"/>, never through the control's own font, which would mark it
    /// modified, and sets the tab stop again, since a tab is as wide as so many spaces in it. The
    /// text, the selection, the undo history and the modified flag stay as they are, and the lines
    /// that came into view are colored at once.
    /// </summary>
    internal EditorFont TextFont {
        get => textFont;
        set {
            ArgumentNullException.ThrowIfNull(value);
            if (value == textFont) {
                return;
            }

            textFont = value;
            // Text the undo history holds may come back in the font before.
            hasFontChanged |= Editor.CanUndo || Editor.CanRedo;
            ApplyFont(0, Editor.LastPosition);
            SetTabStop();
            // Neither the first line nor the selection moved, so the idle check would find nothing.
            coloring?.ColorVisibleLines();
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
            Restart();
        }
    }

    /// <summary>
    /// Shows <paramref name="text"/> in the editor as a file just opened: unmodified, with nothing
    /// to undo, the insertion point at the start, colored with the grammar of the language of
    /// <paramref name="fileName"/> unless the document is a large or binary file, and the focus in
    /// the editor.
    /// </summary>
    /// <param name="text">The file's text; its line breaks may be <c>\r\n</c>, <c>\r</c> or <c>\n</c>.</param>
    /// <param name="fileName">
    /// The file's name, or an extension with its dot, such as <c>.cs</c>
    /// (<see cref="GrammarCatalog.FindLanguage"/>).
    /// </param>
    /// <param name="takeFocus">
    /// Whether the editor takes the focus; false for a page filled behind the current one, such as a
    /// tab of the session restored with the window shown.
    /// </param>
    internal void ShowText(string text, string fileName, bool takeFocus = true) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(fileName);

        coloring?.Dispose();
        coloring = null;
        UseLanguage(catalog.FindLanguage(fileName));
        // The control knows only \n, which keeps its positions and Value's in step.
        SetText(ToControlLineBreaks(text));
        ShowAsOpened();
        if (takeFocus) {
            Editor.SetFocus();
        }
    }

    /// <summary>
    /// Does what <see cref="ShowText"/> does for a large text, in pieces, with the GUI thread free in between, so a dialog
    /// can show how far it has come and be canceled, and the window goes on working. For a new page that isn't on a tab
    /// yet (<see cref="EditorTabs.CreatePage"/>): until it ends, the text, the lines and the undo history are none's. The
    /// focus stays where it is.
    /// </summary>
    /// <param name="text">The file's text; its line breaks may be <c>\r\n</c>, <c>\r</c> or <c>\n</c>.</param>
    /// <param name="fileName">The file's name, which its language goes by, as in <see cref="ShowText"/>.</param>
    /// <param name="turn">
    /// About how long the GUI thread may be taken at once. Each time it's let go takes some 15 ms more, so a user who only
    /// waits is served better by a longer one, and one who types meanwhile by a shorter one.
    /// </param>
    /// <param name="filled">Told what share of the text is in, from 0 to 1, after each turn; null to tell nobody.</param>
    /// <param name="cancellationToken">Stops it, as closing the window must; the page is of no use then.</param>
    /// <returns>Whether the editor holds the text as it is, its line breaks aside: RichEdit changes some characters.</returns>
    internal async Task<bool> FillAsync(
        string text,
        string fileName,
        TimeSpan turn,
        Action<double>? filled,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(fileName);

        if (Editor.LastPosition > 0) {
            throw new InvalidOperationException("Only a new page's editor is filled in pieces.");
        }

        coloring?.Dispose();
        coloring = null;
        UseLanguage(catalog.FindLanguage(fileName));
        Document.IsIncomplete = true;
        var given = await Task.Run(() => ToControlLineBreaks(text), cancellationToken);
        using TextFiller filler = new(Editor, given, textFont, theme.DefaultForeground);
        var started = Stopwatch.GetTimestamp();
        while (!filler.IsDone) {
            BeforePiece?.Invoke();
            filler.PutNext();
            if (Stopwatch.GetElapsedTime(started) >= turn) {
                filled?.Invoke(filler.Share);
                // Not a turn of the loop alone: what's posted comes before keys, painting and timers.
                await Task.Delay(1, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                started = Stopwatch.GetTimestamp();
            }
        }

        var held = filler.Finish();
        await Task.Run(() => changes.Reset(held), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        EditCount++;
        SetTabStop();
        ShowAsOpened();
        Document.IsIncomplete = false;
        return ReferenceEquals(held, given);
    }

    /// <summary>
    /// Makes the text just put in a file's just opened: unmodified, with nothing to undo, the insertion point at the start,
    /// and colored.
    /// </summary>
    private void ShowAsOpened() {
        Editor.EmptyUndoBuffer();
        // Nothing can come back in a font from before.
        hasFontChanged = false;
        Editor.IsModified = false;
        Editor.InsertionPoint = 0;
        RememberSelection();
        canRedo = false;
        Restart();
    }

    /// <summary>
    /// Colors the text with the grammar of the language of <paramref name="fileName"/>, from the
    /// start, or in the default color alone when no language takes it. The text, the selection, the
    /// undo history and the modified flag stay as they are.
    /// </summary>
    /// <param name="fileName">
    /// The file's name, or an extension with its dot, such as <c>.cs</c>
    /// (<see cref="GrammarCatalog.FindLanguage"/>).
    /// </param>
    internal void SetLanguage(string fileName) {
        ArgumentNullException.ThrowIfNull(fileName);

        ChangeLanguage(catalog.FindLanguage(fileName));
    }

    /// <summary>
    /// Colors the text as <paramref name="language"/>, from the start, or in the default color alone
    /// for plain text (null), as View, Change Language does. The text, the selection, the undo
    /// history and the modified flag stay as they are.
    /// </summary>
    internal void ChangeLanguage(CodeLanguage? language) {
        coloring?.Dispose();
        coloring = null;
        UseLanguage(language);
        Restart();
    }

    /// <summary>
    /// The language the text is colored as, or null for plain text, which a large file, or a binary
    /// one opened anyway, always is.
    /// </summary>
    internal CodeLanguage? Language { get; private set; }

    /// <summary>
    /// Gives the document its file, <paramref name="path"/> in <paramref name="workspace"/>, and names
    /// the editor after it for screen readers. The text, its language and its coloring stay as they are.
    /// </summary>
    internal void SetFile(IWorkspace workspace, string path) {
        Document.SetFile(workspace, path);
        NameEditor();
    }

    /// <summary>
    /// Names the editor for screen readers after its document: it has no label before it. Not through
    /// <see cref="Window.AccessibleName"/>, which tells screen readers of each change: JAWS and NVDA
    /// would say the name again as the document in the focused editor gets another, such as when a file
    /// opens in the blank tab or is saved under a new name.
    /// </summary>
    private void NameEditor() => AccessibleNamer.SetName(Editor.NativeHandle, Document.Name);

    /// <summary>
    /// After its file was renamed or moved: gives the document <paramref name="path"/> in
    /// <paramref name="workspace"/>, names the editor after it, and colors the text as the language
    /// of the new name when it was colored as the old name said; a language chosen by hand stays.
    /// The text, the selection, the undo history and the modified flag stay as they are.
    /// </summary>
    internal void FollowRename(IWorkspace workspace, string path) {
        var wasByName = Equals(Language, catalog.FindLanguage(DocumentName));
        SetFile(workspace, path);
        if (wasByName && !Equals(Language, catalog.FindLanguage(DocumentName))) {
            SetLanguage(DocumentName);
        }
    }

    /// <summary>
    /// Takes <paramref name="language"/>'s grammar and name, or none for plain text (null). A large
    /// file, or a binary one opened anyway, has neither: it's shown without coloring.
    /// </summary>
    private void UseLanguage(CodeLanguage? language) {
        if (Document.IsLargeFile || Document.IsBinary) {
            Language = null;
            grammar = null;
            Document.LanguageName = Document.IsLargeFile ? LargeFileText : _("Plain Text");
            return;
        }

        grammar = language is null ? null : catalog.LoadGrammar(language);
        Language = grammar is null ? null : language;
        Document.LanguageName = Language?.Name ?? _("Plain Text");
    }

    /// <summary>
    /// Puts <paramref name="text"/> into the control as it is, raising no
    /// <see cref="TextCtrl.TextChanged"/> and no <see cref="Edited"/>; the edits after it are counted
    /// from it. Colors nothing: the controller's <see cref="ColoringController.Load"/> does, and so
    /// does <see cref="ShowText"/>.
    /// </summary>
    /// <remarks>
    /// When it fails, as when the memory runs out, the text before is gone, and the new one is there in part. The page is
    /// then left empty and unmodified, and its document <see cref="Documents.Document.IsIncomplete"/>, so nothing saves or
    /// backs up what it shows until a whole text goes in. <see cref="DocumentService"/> closes its tab.
    /// </remarks>
    /// <param name="text">The text, its line breaks <c>\n</c> alone.</param>
    internal void SetText(string text) {
        ArgumentNullException.ThrowIfNull(text);

        Document.IsIncomplete = true;
        try {
            var held = text;
            if (text.Length == 0) {
                Editor.ChangeValue(text);
            } else {
                using TextFiller filler = new(Editor, text, textFont, theme.DefaultForeground);
                while (!filler.IsDone) {
                    BeforePiece?.Invoke();
                    filler.PutNext();
                }

                held = filler.Finish();
            }

            changes.Reset(held);
            // New text comes with RichEdit's own tab stop.
            SetTabStop();
            Document.IsIncomplete = false;
        } finally {
            if (Document.IsIncomplete) {
                Editor.ChangeValue(String.Empty);
                Editor.EmptyUndoBuffer();
                Editor.IsModified = false;
                changes.Reset(String.Empty);
            }

            // Whatever was missed is of the text before.
            IsBehind = false;
            EditCount++;
            RememberSelection();
            canRedo = Editor.CanRedo;
        }
    }

    /// <summary>
    /// Called before each piece of a text goes in (<see cref="TextFiller"/>), and before a reloaded file's does
    /// (<see cref="ReloadText"/>) or a tidied one's (<see cref="ApplyTidied"/>); null for nothing. Tests have it fail.
    /// </summary>
    internal Action? BeforePiece { get; set; }

    /// <summary>
    /// Takes what the document's <c>.editorconfig</c> files say: the document keeps it for saving
    /// (<see cref="Documents.Document.EditorConfig"/>), and the indentation follows it, what it
    /// doesn't say from <see cref="Indentation.Default"/>.
    /// </summary>
    internal void ApplyEditorConfig(EditorConfigProperties properties) {
        ArgumentNullException.ThrowIfNull(properties);

        Document.EditorConfig = properties;
        Indentation = properties.GetIndentation(Indentation.Default);
    }

    /// <summary>
    /// The <paramref name="length"/> characters of the text at <paramref name="start"/>, as the editor
    /// holds them.
    /// </summary>
    internal string GetText(int start, int length) => changes.GetText(start, length);

    /// <summary>
    /// Replaces the text from <paramref name="start"/> to <paramref name="end"/> with
    /// <paramref name="text"/>, as one undoable edit, without moving the selection to it
    /// (<see cref="TomDocument.Replace"/>); a selection after it moves along with the text. Raises
    /// <see cref="Edited"/>, as any edit does.
    /// </summary>
    /// <param name="start">Where the replaced text starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="text">What goes in its place, its line breaks <c>\n</c>.</param>
    internal void ReplaceRange(int start, int end, string text) {
        ArgumentNullException.ThrowIfNull(text);

        // Found by comparing the whole text: the edit needn't be near the selection.
        RememberSelection();
        isEditExpected = false;
        using var tom = TomDocument.Attach(Editor);
        tom.Replace(start, end, text);
    }

    /// <summary>
    /// Puts <paramref name="text"/>, its file's text as it is on disk now, in place of the text,
    /// replacing only the stretch where the two differ, as one edit Undo takes back
    /// (<see cref="ReplaceRange"/>), which raises <see cref="Edited"/>, so the lines and the coloring
    /// follow as they follow any edit. The caret, and each end of a selection, stays on its text line
    /// and column, or as near as the new text lets it, and the view on its first text line. The undo
    /// history before it stays; the modified flag is the caller's to clear. A read-only editor is
    /// written all the same.
    /// </summary>
    /// <param name="text">The file's text; its line breaks may be <c>\r\n</c>, <c>\r</c> or <c>\n</c>.</param>
    /// <returns>Whether the text changed: false when it was the same.</returns>
    /// <exception cref="OutOfMemoryException">
    /// There was too little memory. The editor may hold the new text all the same, modified (<see cref="IsBehind"/>).
    /// </exception>
    internal bool ReloadText(string text) {
        ArgumentNullException.ThrowIfNull(text);

        // The control knows only \n, as ShowText puts it in.
        var newText = ToControlLineBreaks(text);
        var oldText = Text;
        var prefix = oldText.AsSpan().CommonPrefixLength(newText);
        if (prefix == oldText.Length && prefix == newText.Length) {
            return false;
        }

        var suffix = 0;
        var most = Math.Min(oldText.Length, newText.Length) - prefix;
        while (suffix < most && oldText[^(suffix + 1)] == newText[^(suffix + 1)]) {
            suffix++;
        }

        var lines = Lines;
        var start = Editor.SelectionStart;
        var end = start + Editor.SelectionLength;
        var (startLine, startColumn) = (lines.GetLine(start), start - lines.GetLineStart(lines.GetLine(start)));
        var (endLine, endColumn) = (lines.GetLine(end), end - lines.GetLineStart(lines.GetLine(end)));
        var firstLine = Viewport.FirstVisibleLine;

        // TOM writes no text into a read-only control.
        var wasReadOnly = !Editor.IsEditable;
        if (wasReadOnly) {
            Editor.IsEditable = true;
        }

        try {
            BeforePiece?.Invoke();
            ReplaceRange(prefix, oldText.Length - suffix, newText[prefix..^suffix]);
        } finally {
            if (wasReadOnly) {
                Editor.IsEditable = false;
            }
        }

        // What the edit's own event throws never comes here.
        CatchUp();

        var newStart = PositionOf(startLine, startColumn);
        var newEnd = Math.Max(newStart, PositionOf(endLine, endColumn));
        if (Editor.SelectionStart != newStart || Editor.SelectionStart + Editor.SelectionLength != newEnd) {
            Editor.Select(newStart..newEnd);
        }

        if (Viewport.FirstVisibleLine != firstLine) {
            Viewport.ScrollToLine(firstLine);
        }

        RememberSelection();
        // The view may have moved back, which the idle check would find only later.
        coloring?.ColorVisibleLines();
        return true;
    }

    /// <summary>
    /// The position of <paramref name="column"/>, counted from 0, on text line <paramref name="line"/>,
    /// each taken to the nearest the text has.
    /// </summary>
    internal int PositionOf(int line, int column) {
        var lines = Lines;
        var shown = Math.Min(line, lines.LineCount - 1);
        return lines.GetLineStart(shown) + Math.Min(column, lines.GetLineLength(shown));
    }

    /// <summary>
    /// Makes in the text what saving did to it (<c>trim_trailing_whitespace</c> and
    /// <c>insert_final_newline</c>, <see cref="SaveTidier"/>), as one undoable edit, the selection
    /// kept on the same text. The text must be the one <paramref name="tidied"/> was made from.
    /// </summary>
    /// <exception cref="OutOfMemoryException">
    /// There was too little memory. The editor may hold the tidied text all the same, modified (<see cref="IsBehind"/>).
    /// </exception>
    internal void ApplyTidied(TidiedText tidied) {
        ArgumentNullException.ThrowIfNull(tidied);

        var start = Editor.SelectionStart;
        var end = start + Editor.SelectionLength;
        var replacement = tidied.Replacement;
        BeforePiece?.Invoke();
        ReplaceRange(replacement.Start, replacement.End, replacement.Text);
        var newStart = tidied.MapPosition(start);
        var newEnd = tidied.MapPosition(end);
        if (Editor.SelectionStart != newStart || Editor.SelectionStart + Editor.SelectionLength != newEnd) {
            Editor.Select(newStart..newEnd);
        }

        RememberSelection();
        // What the edit's own event throws never comes here.
        CatchUp();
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

        Editor.BackgroundColor = TextColorizer.ToColor(theme.DefaultBackground);
        if (isColoringOn && grammar is not null) {
            coloring = new ColoringController(this, grammar, theme);
            return;
        }

        SetDefaultColor();
    }

    /// <summary>
    /// Undoes the editor's last edit, as Edit, Undo does, and raises its <see cref="Edited"/> as an
    /// undo (<see cref="EditKind.Undo"/>), so coloring and the undo announcement know it for one.
    /// </summary>
    /// <returns>Whether there was anything to undo.</returns>
    internal bool Undo() => RunHistory(EditKind.Undo);

    /// <summary>
    /// Redoes the edit the last undo took back, as Edit, Redo does, and raises its
    /// <see cref="Edited"/> as a redo (<see cref="EditKind.Redo"/>).
    /// </summary>
    /// <returns>Whether there was anything to redo.</returns>
    internal bool Redo() => RunHistory(EditKind.Redo);

    /// <summary>
    /// Runs the control's undo or redo, <paramref name="kind"/> says which, with every edit it
    /// raises, synchronously, taken for one.
    /// </summary>
    private bool RunHistory(EditKind kind) {
        var canRun = kind == EditKind.Undo ? Editor.CanUndo : Editor.CanRedo;
        if (!canRun) {
            return false;
        }

        // Whatever was expected of a key is not this.
        isEditExpected = false;
        runningKind = kind;
        try {
            if (kind == EditKind.Undo) {
                Editor.Undo();
            } else {
                Editor.Redo();
            }
        } finally {
            runningKind = EditKind.Edit;
        }

        return true;
    }

    /// <summary>
    /// After an edit: finds what changed, with its slide and the selection it replaced, moves
    /// <see cref="Lines"/> along, and raises <see cref="Edited"/>. An undo or a redo run through
    /// <see cref="Undo"/> or <see cref="Redo"/> is raised as such, with exactly what it changed. An
    /// edit with anything to redo before or after it (<c>EM_CANREDO</c>) is taken for an undo or a
    /// redo too, one reached some other way, if one remains: either brings text back in the formats
    /// it had when it went, even when the text is the same.
    /// </summary>
    /// <remarks>
    /// An edit made at the selection, by a key, a paste or a cut, is found by reading only around
    /// the selection (<see cref="TryFindChangeNearSelection"/>), which costs the same in a file of
    /// any size. Anything else, an undo or a redo, a drop, text written by code elsewhere, and an
    /// edit that turns out not to lie around the selection, is found by comparing the whole text,
    /// which costs about 6.5 ms per megabyte. That takes several times the text's size in memory: when there's too little,
    /// the edit is counted, but not found yet (<see cref="IsBehind"/>). What is thrown here reaches nobody but the log.
    /// </remarks>
    private void OnTextChanged(object? sender, CommandEventArgs e) {
        e.Skip();
        var started = Stopwatch.GetTimestamp();
        var kind = runningKind;
        // An undo leaves something to redo, and a redo starts with something to redo. So does the
        // first edit after an undo, which then colors more than it needs to.
        var isUndoOrRedo = canRedo || kind != EditKind.Edit;
        canRedo = Editor.CanRedo;
        isUndoOrRedo |= canRedo;

        // One edit for each key, paste or cut: anything after it in the same turn is made by code.
        var isExpected = isEditExpected;
        isEditExpected = false;

        // An edit missed before this one is found with it, and may have brought other formats back.
        isUndoOrRedo |= IsBehind;

        string? value = null;
        TextChange? change;
        try {
            if (kind != EditKind.Edit || IsBehind) {
                // Exactly what the undo or the redo changed, which the announcement says: the selection
                // it left has nothing to do with it, and the formats it brings back, wider than any
                // change, make coloring take every line in view for changed anyway.
                value = ReadWhole();
                change = changes.Update(value);
            } else if (!isUndoOrRedo && isExpected && TryFindChangeNearSelection(out change)) {
                EditsFoundNearSelection++;
            } else {
                value = ReadWhole();
                change = changes.Update(value, selectionStart, selectionLength);
            }
        } catch (OutOfMemoryException error) {
            logger.Error(error, "Too little memory to find an edit of {Name}; it's looked for again later", DocumentName);
            IsBehind = true;
            // The text did change: a backup or a save made before is of an older one.
            EditCount++;
            RememberSelection();
            return;
        }

        IsBehind = false;
        if (change is not null && kind == EditKind.Edit) {
            change = IncludeSlide(change);
        }

        RememberSelection();
        if (change is null && !isUndoOrRedo) {
            // Nothing changed: RichEdit sent a change for formats alone.
            return;
        }

        EditCount++;
        RaiseEdited(change, kind, isUndoOrRedo, value, started);
    }

    /// <summary>The editor's whole text, to find an edit in.</summary>
    private string ReadWhole() {
        BeforeReadingWhole?.Invoke();
        return Editor.Value;
    }

    /// <summary>
    /// <paramref name="change"/> with its slide, which only coloring needs: without it when there's too little memory, as in
    /// one very long line, since the change is in the text and the lines already.
    /// </summary>
    private TextChange IncludeSlide(TextChange change) {
        try {
            return changes.IncludeSlide(change);
        } catch (OutOfMemoryException error) {
            logger.Warning(error, "Too little memory for all of an edit of {Name}; its colors may be wrong", DocumentName);
            return change;
        }
    }

    /// <summary>
    /// Finds the edits there was too little memory for (<see cref="IsBehind"/>), as one change, and raises
    /// <see cref="Edited"/> for them; does nothing when there are none. <see cref="EditCount"/> has them already.
    /// </summary>
    /// <exception cref="OutOfMemoryException">There's too little memory still.</exception>
    internal void CatchUp() {
        if (!IsBehind) {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        var value = ReadWhole();
        var change = changes.Update(value);
        IsBehind = false;
        // One of them may have been an undo, which brings other formats back.
        RaiseEdited(change, EditKind.Edit, isUndoOrRedo: true, value, started);
    }

    /// <summary><see cref="CatchUp"/>, for a key, which has nobody to tell of a failure but the log.</summary>
    /// <returns>Whether the page has the editor's text; false when there's too little memory still.</returns>
    internal bool TryCatchUp() {
        try {
            CatchUp();
            return true;
        } catch (OutOfMemoryException error) {
            logger.Error(error, "Too little memory still to find an edit of {Name}", DocumentName);
            return false;
        }
    }

    /// <summary>
    /// Raises <see cref="Edited"/> for an edit found, then gives the text it wrote the color and the font it may lack.
    /// </summary>
    /// <param name="change">What changed; null for an undo or a redo that left the text the same.</param>
    /// <param name="kind">Whether it was an undo or a redo.</param>
    /// <param name="isUndoOrRedo">Whether it may have been one.</param>
    /// <param name="value">The whole text after it, or null when it wasn't read.</param>
    /// <param name="started">When the page began to handle it.</param>
    private void RaiseEdited(TextChange? change, EditKind kind, bool isUndoOrRedo, string? value, long started) {
        var edited = value is null
            ? new EditedEventArgs(change, kind, isUndoOrRedo, () => changes.Text, started)
            : new EditedEventArgs(change, kind, isUndoOrRedo, value, started);
        Edited?.Invoke(this, edited);
        edited.EndRaising();
        if (coloring is null) {
            ColorWithoutController(change, isUndoOrRedo, changes.Length);
        }

        FontWrittenText(change, isUndoOrRedo, changes.Length);
    }

    /// <summary>
    /// Finds the change an edit made at the selection, reading only the text around it: the edit
    /// lies between the selection remembered before it and the selection after it, widened by the
    /// characters it took away, since Backspace and Delete take them from either side. With
    /// <see cref="EditMargin"/> characters more on each side, the page reads that stretch of the
    /// control's text (<see cref="TextCtrl.GetRange"/>), and the tracker compares it with what it held there
    /// (<see cref="TextChangeTracker.UpdateWithin"/>), finding the same change, slide and all, as
    /// comparing the whole text would.
    /// </summary>
    /// <remarks>
    /// The text's length after the edit comes from <c>EM_GETTEXTLENGTHEX</c>
    /// (<see cref="TextCtrl.LastPosition"/>), and before it from the tracker. The outer half of each
    /// margin must read as it did, or the edit reached past the stretch, as an edit made by code
    /// elsewhere would: then nothing is changed, and the whole text is compared.
    /// </remarks>
    /// <param name="change">The change, or null when the text is the same and nothing was selected.</param>
    /// <returns>Whether the edit lay around the selection, and <paramref name="change"/> is found.</returns>
    private bool TryFindChangeNearSelection(out TextChange? change) {
        change = null;
        var oldLength = changes.Length;
        var delta = Editor.LastPosition - oldLength;
        var newStart = Editor.SelectionStart;
        var newEnd = newStart + Editor.SelectionLength;
        var removedAtMost = Math.Max(0, -delta);

        var start = (int)Math.Clamp(
            (long)Math.Min(selectionStart, newStart) - removedAtMost - EditMargin,
            0,
            oldLength
        );
        var end = (int)Math.Clamp(
            (long)Math.Max(selectionStart + selectionLength, newEnd) + removedAtMost + EditMargin,
            start,
            oldLength
        );
        var windowLength = end - start + delta;
        if (windowLength < 0) {
            return false;
        }

        // Reads the range alone, however long the text.
        var window = Editor.GetRange(start..(start + windowLength));
        if (window.Length != windowLength) {
            return false;
        }

        var check = Math.Min(EditMargin / 2, Math.Min(windowLength, end - start));
        if (start > 0 && !window.AsSpan(0, check).SequenceEqual(changes.GetText(start, check))) {
            return false;
        }

        if (end < oldLength && !window.AsSpan(windowLength - check).SequenceEqual(changes.GetText(end - check, check))) {
            return false;
        }

        change = changes.UpdateWithin(start, end - start, window, selectionStart, selectionLength);
        return true;
    }

    /// <summary>
    /// With no controller: after an undo or a redo, which bring text back in the formats it had
    /// when it went (another theme's colors, or the syntax colors from before coloring was turned
    /// off), sets the theme's default color again. Anything else is typed or pasted as plain text
    /// (<see cref="OnPaste"/>), which takes the format of the text around it, the default color,
    /// except at the end.
    /// </summary>
    /// <remarks>
    /// Text written at the end of the text, after a line break or into an empty editor, takes the
    /// format of RichEdit's final paragraph mark, which <see cref="TextCtrl.SetStyles"/> can't reach
    /// (it styles up to <see cref="TextCtrl.LastPosition"/>), so it would show in the control's own
    /// color: text an edit put in up to the end gets the default color (trypsynth/wxkit#42).
    /// </remarks>
    private void ColorWithoutController(TextChange? change, bool isUndoOrRedo, int length) {
        if (isUndoOrRedo) {
            SetDefaultColor();
        } else if (change is { InsertedText.Length: > 0 } && change.Start + change.InsertedText.Length == length) {
            colorizer.Apply([new ColorRun(change.Start, change.InsertedText.Length, theme.DefaultForeground)]);
        }
    }

    /// <summary>
    /// Puts the font on text an edit wrote that may not have it: text written up to the end, after a
    /// final line break or into an empty editor, which takes the format of RichEdit's final paragraph
    /// mark, which <see cref="TextCtrl.SetStyles"/> can't reach, and so the control's own font; and,
    /// once the font has changed, all the text after an undo or a redo, which brings text back in
    /// the font it had when it went.
    /// </summary>
    /// <remarks>
    /// <see cref="TextCtrl.SetDefaultStyle"/> would give the final mark the font, but on Windows it
    /// selects the end of the text to do it, which scrolls a focused editor there and flips a
    /// backward selection (trypsynth/wxkit#42).
    /// </remarks>
    private void FontWrittenText(TextChange? change, bool isUndoOrRedo, int length) {
        if (isUndoOrRedo && hasFontChanged) {
            ApplyFont(0, length);
        } else if (change is { InsertedText.Length: > 0 } && change.Start + change.InsertedText.Length == length) {
            ApplyFont(change.Start, length);
        }
    }

    /// <summary>
    /// Shows the text from <paramref name="start"/> to <paramref name="end"/> in <see cref="TextFont"/>,
    /// through <see cref="TextCtrl.SetStyles"/>: out of the undo history, the modified flag kept, and
    /// raising no <see cref="TextCtrl.TextChanged"/>.
    /// </summary>
    private void ApplyFont(int start, int end) => colorizer.SetFont(start, end, textFont.FaceName, textFont.Size);

    /// <summary>
    /// Makes a tab <see cref="Indentation"/>'s tab width wide, in <see cref="TextFont"/>: out of the
    /// undo history, the modified flag kept, and raising no <see cref="TextCtrl.TextChanged"/>. The
    /// stop is a length, so it holds at any DPI, and it's set again whenever the font changes, and
    /// after other text is put in. Each time, the lines in view are laid out again.
    /// </summary>
    /// <remarks>
    /// The spaces are measured all at once, so a space's width, a fraction of a pixel, isn't rounded
    /// once per column. The control's own font isn't the text's, which is styled in its font through
    /// <see cref="TextCtrl.SetStyles"/>, so they're measured in a font made for it.
    /// </remarks>
    private void SetTabStop() {
        using Font font = new(
            textFont.Size,
            FontFamily.Teletype,
            FontStyle.Normal,
            FontWeight.Normal,
            faceName: textFont.FaceName
        );
        using ClientDC context = new(Editor);
        context.Font = font;
        var pixels = context.GetTextExtent(new string(' ', indentation.TabWidth)).Width;
        Editor.SetDefaultTabInterval(pixels * MillimetersPerInch / Editor.Dpi.Width);
    }

    /// <summary>
    /// Before the control handles a key, which may paste or type over the selection: remembers the
    /// selection, in case it changed since the last idle time (keys pressed faster than the
    /// application goes idle). Enter, Tab and Shift+Tab go to <see cref="Indenter"/>; Shift+Enter
    /// breaks the line as Enter does: left to RichEdit, it would type a soft line break (VT).
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e) {
        RememberSelection();
        isEditExpected = true;
        // Not skipped, so neither the key nor the character it makes reaches RichEdit.
        if ((Editor.IsEditable && HandleIndentationKey(e.KeyCode, e.Modifiers))
            || HandleNumpadClipboardKey(e.KeyCode, e.Modifiers)) {
            return;
        }

        e.Skip();
    }

    /// <summary>
    /// Ctrl+Insert, Shift+Delete and Shift+Insert of the numeric keypad: wxWidgets takes only the other Insert and
    /// Delete for a copy, a cut and a paste, and RichEdit would run these with no event raised.
    /// </summary>
    /// <returns>Whether the key was one of them.</returns>
    private bool HandleNumpadClipboardKey(KeyCode key, KeyModifiers modifiers) {
        Action? run = (key, modifiers) switch {
            (KeyCode.NumpadInsert, KeyModifiers.Control) => Editor.Copy,
            (KeyCode.NumpadDelete, KeyModifiers.Shift) => Editor.Cut,
            (KeyCode.NumpadInsert, KeyModifiers.Shift) => Editor.Paste,
            _ => null,
        };
        run?.Invoke();
        return run is not null;
    }

    /// <summary>
    /// Enter or Shift+Enter, Tab, and Shift+Tab, through <see cref="Indenter"/>; anything else, Ctrl+Tab
    /// among them, is left alone.
    /// </summary>
    /// <returns>Whether the key was one of them.</returns>
    private bool HandleIndentationKey(KeyCode key, KeyModifiers modifiers) {
        switch (key) {
            case KeyCode.Return or KeyCode.NumpadEnter when modifiers is KeyModifiers.None or KeyModifiers.Shift:
                Indenter.BreakLine();
                return true;
            case KeyCode.Tab when modifiers == KeyModifiers.None:
                Indenter.Indent();
                return true;
            case KeyCode.Tab when modifiers == KeyModifiers.Shift:
                Indenter.Outdent();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// When the application is idle, which follows a selection made with the mouse or the keyboard,
    /// before a menu or a context menu can paste over it: remembers the selection.
    /// </summary>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        RememberSelection();
        isEditExpected = false;
    }

    /// <summary>
    /// Before the control handles a character, which may come with no key down before it (one
    /// another program sends): the edit it makes is made at the selection.
    /// </summary>
    private void OnCharTyped(object? sender, KeyEventArgs e) {
        e.Skip();
        isEditExpected = true;
    }

    /// <summary>
    /// Before the control cuts, from a key, the context menu or the Edit menu: remembers the
    /// selection, which the cut takes away. Whether the event goes on to the control is
    /// <see cref="ClipboardHandler"/>'s to say.
    /// </summary>
    private void OnCut(object? sender, CommandEventArgs e) {
        RememberSelection();
        isEditExpected = true;
    }

    /// <summary>
    /// Deletes the selected text, undoably, as the Delete key does; nothing happens when nothing is
    /// selected or the editor is read-only. Found by reading only around the selection, as a key's
    /// edit is.
    /// </summary>
    internal void DeleteSelection() {
        if (!Editor.IsEditable || Editor.SelectionLength == 0) {
            return;
        }

        RememberSelection();
        isEditExpected = true;
        Editor.Remove(selectionStart..(selectionStart + selectionLength));
    }

    /// <summary>
    /// Puts back the selection and the view a session kept: the text from
    /// <paramref name="selectionStart"/> for <paramref name="selectionLength"/> characters selected, the
    /// caret at its end, and text line <paramref name="firstVisibleLine"/> at the top of the view, or as
    /// near as the text lets each. The text, the undo history and the modified flag stay as they are.
    /// </summary>
    internal void RestoreView(int selectionStart, int selectionLength, int firstVisibleLine) {
        var lines = Lines;
        var start = Math.Clamp(selectionStart, 0, lines.Length);
        var end = Math.Clamp((long)start + Math.Max(0, selectionLength), start, lines.Length);
        Editor.Select(start..(int)end);
        Viewport.ScrollToLine(Math.Clamp(firstVisibleLine, 0, lines.LineCount - 1));
        RememberSelection();
    }

    /// <summary>
    /// Moves the caret to <paramref name="position"/>, with nothing selected, as Go to Line does,
    /// scrolled into view as <see cref="Select"/> scrolls.
    /// </summary>
    /// <param name="position">A position in the text, from 0 to its length; one outside is taken to the nearest end.</param>
    internal void GoToPosition(int position) => Select(position, position);

    /// <summary>
    /// Selects the text from <paramref name="start"/> to <paramref name="end"/>, the caret at the end,
    /// as Find selects a match. When the start's line is already in view, it stays where it is; one
    /// out of view is scrolled to about the middle of the view, or as near as the text's ends let it,
    /// and the caret always into view. The text, the undo history and the modified flag stay as they are.
    /// </summary>
    /// <param name="start">Where the selection starts; one outside the text is taken to the nearest end.</param>
    /// <param name="end">Where it ends, the caret; taken into the text and to no less than the start.</param>
    internal void Select(int start, int end) {
        var lines = Lines;
        start = Math.Clamp(start, 0, lines.Length);
        end = Math.Clamp(end, start, lines.Length);
        var line = lines.GetLine(start);
        var visible = Viewport.GetVisibleLines(lines.LineCount);
        if (!visible.Contains(line)) {
            // Setting the selection alone would scroll as little as it can, which leaves the line at
            // the very edge of the view. These are text lines, not display lines: with lines wrapped,
            // the middle is a guess, which setting the selection then corrects if it must.
            Viewport.ScrollToLine(Math.Max(0, line - ((visible.Count - 1) / 2)));
        }

        // Scrolls the caret into view, sideways too, if it isn't.
        Editor.Select(start..end);
        RememberSelection();
    }

    /// <summary>
    /// Remembers the selection, which the next edit may replace: after text goes in, after each
    /// edit, at each idle time and before each key. Only a selection made by code and replaced
    /// before the next idle time goes unseen; one that is no longer there only makes the change
    /// wider (<see cref="TextChangeTracker.Update(String, Int32, Int32)"/>), which colors more, not
    /// less.
    /// </summary>
    private void RememberSelection() {
        selectionStart = Editor.SelectionStart;
        selectionLength = Editor.SelectionLength;
    }

    /// <summary>
    /// Pastes the clipboard's text, written as typing writes it, so it takes the format of the text
    /// around it. Its line breaks become <c>\n</c>, as a file's do when it opens, and so does a VT, which
    /// RichEdit would keep as a soft line break: <see cref="TextCtrl.AcceptsOnlyPlainText"/>, which
    /// takes the plain text of a paste too, leaves the text as it is.
    /// </summary>
    /// <remarks>
    /// Ctrl+V, Shift+Insert and the context menu's Paste all go through wxWidgets' Paste, which
    /// sends the control <c>WM_PASTE</c>; wxWidgets raises it as this event first, and handling it
    /// keeps <c>WM_PASTE</c> from RichEdit. Text dragged in and dropped doesn't come here. When the
    /// clipboard holds no text, nothing is pasted; nor when another program has it open, which the user is told.
    /// </remarks>
    private void OnPaste(object? sender, CommandEventArgs e) {
        if (!Editor.IsEditable) {
            return;
        }

        if (!SystemClipboard.TryGetText(Editor, out var text)) {
            ClipboardHandler.ShowInUse();
            return;
        }

        if (String.IsNullOrEmpty(text)) {
            return;
        }

        RememberSelection();
        isEditExpected = true;
        Editor.WriteText(ToPlainLines(text));
    }

    /// <summary>
    /// <paramref name="text"/> with the line breaks a file's text is read with, <c>\r\n</c> and
    /// <c>\r</c>, as <c>\n</c>, as the decoder turns them: a form feed, NEL, LINE SEPARATOR and
    /// PARAGRAPH SEPARATOR stay characters of the text, as VT does, so a file saved unchanged keeps
    /// its bytes.
    /// </summary>
    internal static string ToControlLineBreaks(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return text.Contains('\r', StringComparison.Ordinal)
            ? text.Replace("\r\n", ControlText.LineBreakText, StringComparison.Ordinal).Replace('\r', ControlText.LineBreak)
            : text;
    }

    /// <summary>
    /// <paramref name="text"/> with every line break, <c>\r\n</c>, <c>\r</c> and the others
    /// <see cref="String.ReplaceLineEndings(String)"/> knows, and every VT, as <c>\n</c>.
    /// </summary>
    internal static string ToPlainLines(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return text.ReplaceLineEndings(ControlText.LineBreakText).Replace('\v', ControlText.LineBreak);
    }

    /// <summary>
    /// Sets the theme's default color on all of the text, through <see cref="TextCtrl.SetStyles"/>,
    /// as the controller does: out of the undo history, the modified flag kept, and raising no
    /// <see cref="TextCtrl.TextChanged"/>.
    /// </summary>
    private void SetDefaultColor() => colorizer.SetDefaultColor(theme.DefaultForeground);
}
