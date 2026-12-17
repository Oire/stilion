using System.Diagnostics;
using Oire.Punctum.Coloring;
using Oire.Punctum.Documents;
using Oire.Punctum.Editing;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Engine.Workspaces;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using static WxKit.Gettext;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Ui;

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
/// Every paste is plain text, and nothing typed or pasted is a soft line break (VT), which RichEdit
/// counts as a line of its own while the text, the tokenizer and the tracker don't: Shift+Enter
/// types a line break as Enter does, and a pasted VT or <c>\r</c> becomes <c>\n</c>. A file may
/// still hold one; every line the user sees comes from <see cref="Lines"/>, which counts it as an
/// ordinary character, never from RichEdit's display lines.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class EditorPage: Panel {
    private readonly GrammarCatalog catalog;
    private readonly TextColorizer colorizer;
    private TextChangeTracker changes = new(String.Empty);
    private ThemeColors theme;
    private IGrammar? grammar;
    private ColoringController? coloring;
    private bool isColoringOn = true;
    private int selectionStart;
    private int selectionLength;
    private bool canRedo;
    private bool isWordWrapped;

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
        // scroll bar, which RichEdit shows only with it; lines wrap through IsWordWrapped.
        Editor = new TextCtrl(
            this,
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap
        );
        // Before anything can ask for it: RichEdit's own UI Automation provider makes every color
        // noisy and slow once a client has it (docs/spikes/coloring.md).
        UiaProviderBlocker = UiaProviderBlocker.Attach(Editor);
        // The editor has no label before it, and wxWidgets' SetAccessibleName would replace
        // RichEdit's MSAA object, whose role would then read as a client area rather than text.
        Namer = AccessibleNamer.Attach(Editor);
        // Unwrapped, RichEdit scrolls one character and repaints per key past the edge; by thirds, as
        // the Edit control does, the keys in between scroll nothing.
        SidewaysScroller = SidewaysScroller.Attach(Editor);
        Document = new Document(Editor, _("Untitled"));
        Namer.SetName(Document.Name);
        colorizer = new TextColorizer(Editor);
        Viewport = new Viewport(Editor, Lines);

        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(Editor, new SizerFlags(1).Expand());
        Sizer = sizer;

        Editor.TextChanged += OnTextChanged;
        Editor.KeyDown += OnKeyDown;
        // Beside the coloring controller's: each skips the event, so both run.
        Editor.Idle += OnIdle;
        // Every paste is plain text, in the format of the text around it.
        Editor.Bind(EventType.ControlTextPaste, OnPaste);

        // RichEdit holds 32,767 characters unless told otherwise. wxWidgets raises the limit only
        // when text put in or typed reaches it, and a key typed at the limit is lost; 0 raises it
        // to the most RichEdit takes (EM_EXLIMITTEXT), before any text goes in.
        Editor.SetMaxLength(0);

        Restart();
        // wxWidgets leaves a multiline RichEdit control marked modified once it's created, with no
        // text in it; nothing has been edited yet.
        Editor.DiscardEdits();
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
    /// Refuses the editor's own UI Automation provider, so UI Automation clients read it through UI
    /// Automation's own RichEdit proxy.
    /// </summary>
    internal UiaProviderBlocker UiaProviderBlocker { get; }

    /// <summary>Names the editor for screen readers after its document.</summary>
    internal AccessibleNamer Namer { get; }

    /// <summary>
    /// Scrolls the editor sideways by a third of its width ahead of the caret, while lines don't
    /// wrap (<see cref="IsWordWrapped"/>).
    /// </summary>
    internal SidewaysScroller SidewaysScroller { get; }

    /// <summary>The document the editor holds: its file, its format, its language, and whether it's modified.</summary>
    internal Document Document { get; }

    /// <summary>
    /// The text's lines as the file has them, split at <c>\n</c> alone, kept up to date with each
    /// edit before <see cref="Edited"/> is raised: every line and column the user sees comes from here.
    /// </summary>
    internal LineMap Lines { get; } = new(String.Empty);

    /// <summary>The text lines in view, counted as <see cref="Lines"/> counts them.</summary>
    internal Viewport Viewport { get; }

    /// <summary>
    /// Whether the editor wraps long lines to its window, through <c>EM_SETTARGETDEVICE</c>:
    /// wxWidgets can't change <see cref="TextCtrlStyle.DontWrap"/> once the control exists, and
    /// RichEdit takes no notice of the styles it gives. Off when the page is created; the window
    /// sets it from the settings. Changing it keeps the text line at the top of the view at the top,
    /// and leaves the text, the selection, the undo history and the modified flag as they are,
    /// raising no <see cref="Edited"/>. Wrapped, the horizontal scroll bar, with nothing to scroll,
    /// is hidden, and <see cref="SidewaysScroller"/> is off. The lines that came into view are
    /// colored at once.
    /// </summary>
    internal bool IsWordWrapped {
        get => isWordWrapped;
        set {
            if (value == isWordWrapped) {
                return;
            }

            var firstLine = Viewport.FirstVisibleLine;
            isWordWrapped = value;
            var handle = Editor.NativeHandle;
            TomNativeMethods.SendMessage(handle, RichEdit.EmSetTargetDevice, 0, value ? 0 : 1);
            TomNativeMethods.SendMessage(handle, RichEdit.EmShowScrollBar, RichEdit.SbHorz, value ? 0 : 1);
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
            Namer.SetName(Document.Name);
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
    /// to undo, the insertion point at the start, colored with the grammar for
    /// <paramref name="extension"/> unless the document is a large or binary file, and the focus in
    /// the editor.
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
        FindLanguage(extension);
        // The control knows only \n, which keeps its positions and Value's in step.
        SetText(text.ReplaceLineEndings("\n"));
        Editor.EmptyUndoBuffer();
        Editor.DiscardEdits();
        Editor.InsertionPoint = 0;
        RememberSelection();
        canRedo = false;
        Restart();
        Editor.SetFocus();
    }

    /// <summary>
    /// Colors the text with the grammar for <paramref name="extension"/>, from the start, or in the
    /// default color alone when no grammar takes it. The text, the selection, the undo history and
    /// the modified flag stay as they are.
    /// </summary>
    /// <param name="extension">
    /// The extension with its dot, as <see cref="Path.GetExtension(String)"/> gives it.
    /// </param>
    internal void SetLanguage(string extension) {
        ArgumentNullException.ThrowIfNull(extension);

        coloring?.Dispose();
        coloring = null;
        FindLanguage(extension);
        Restart();
    }

    /// <summary>
    /// Gives the document its file, <paramref name="path"/> in <paramref name="workspace"/>, and names
    /// the editor after it for screen readers. The text, its language and its coloring stay as they are.
    /// </summary>
    internal void SetFile(IWorkspace workspace, string path) {
        Document.SetFile(workspace, path);
        Namer.SetName(Document.Name);
    }

    /// <summary>
    /// Finds the grammar and the language name for <paramref name="extension"/>. A large file, or a
    /// binary one opened anyway, has neither: it's shown without coloring.
    /// </summary>
    private void FindLanguage(string extension) {
        if (Document.IsLargeFile || Document.IsBinary) {
            grammar = null;
            Document.LanguageName = Document.IsLargeFile ? _("Plain text, large file") : _("Plain Text");
            return;
        }

        grammar = catalog.FindGrammar(extension);
        Document.LanguageName = catalog.FindLanguageName(extension) ?? _("Plain Text");
    }

    /// <summary>
    /// Puts <paramref name="text"/> into the control as it is, raising no
    /// <see cref="TextCtrl.TextChanged"/> and no <see cref="Edited"/>; the edits after it are counted
    /// from it. Colors nothing: the controller's <see cref="ColoringController.Load"/> does, and so
    /// does <see cref="ShowText"/>.
    /// </summary>
    /// <param name="text">The text, its line breaks <c>\n</c> alone.</param>
    internal void SetText(string text) {
        ArgumentNullException.ThrowIfNull(text);

        Editor.ChangeValue(text);
        var value = Editor.Value;
        changes = new TextChangeTracker(value);
        Lines.Reset(value);
        RememberSelection();
        canRedo = Editor.CanRedo;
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
    /// After an edit: finds what changed, with its slide and the selection it replaced, moves
    /// <see cref="Lines"/> along, and raises <see cref="Edited"/>. An edit with anything to redo before or after it (<c>EM_CANREDO</c>) is
    /// taken for an undo or a redo, which brings text back in the formats it had when it went, even
    /// when the text is the same.
    /// </summary>
    private void OnTextChanged(object? sender, CommandEventArgs e) {
        e.Skip();
        var started = Stopwatch.GetTimestamp();
        var value = Editor.Value;
        var change = changes.Update(value, selectionStart, selectionLength)?.IncludingSlide(value);
        RememberSelection();
        // An undo leaves something to redo, and a redo starts with something to redo. So does the
        // first edit after an undo, which then colors more than it needs to.
        var isUndoOrRedo = canRedo;
        canRedo = Editor.CanRedo;
        isUndoOrRedo |= canRedo;
        if (change is null && !isUndoOrRedo) {
            // Nothing changed: RichEdit sent a change for formats alone.
            return;
        }

        if (change is not null) {
            Lines.Apply(change);
        }

        Edited?.Invoke(this, new EditedEventArgs(change, isUndoOrRedo, value, started));
        if (coloring is null) {
            ColorWithoutController(change, isUndoOrRedo, value.Length);
        }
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
    /// Before the control handles a key, which may paste or type over the selection: remembers the
    /// selection, in case it changed since the last idle time (keys pressed faster than the
    /// application goes idle). Shift+Enter types a line break, as Enter does: left to RichEdit, it
    /// would type a soft line break (VT).
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e) {
        RememberSelection();
        if (e.Modifiers == KeyModifiers.Shift
            && e.KeyCode is KeyCode.Return or KeyCode.NumpadEnter
            && Editor.IsEditable) {
            // Not skipped, so neither the key nor the character it makes reaches RichEdit.
            Editor.WriteText("\n");
            return;
        }

        e.Skip();
    }

    /// <summary>
    /// When the application is idle, which follows a selection made with the mouse or the keyboard,
    /// before a menu or a context menu can paste over it: remembers the selection.
    /// </summary>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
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
    /// Pastes the clipboard's text alone, written as typing writes it, so it takes the format of the
    /// text around it. Left to itself, RichEdit pastes the richest format on the clipboard, the rich
    /// text Visual Studio, WordPad and Word put there, with its colors, background, font, size, bold
    /// and italic, which coloring doesn't set back and a screen reader may announce. Its line breaks
    /// become <c>\n</c>, as a file's do when it opens, and so does a VT, which RichEdit would keep as
    /// a soft line break.
    /// </summary>
    /// <remarks>
    /// Ctrl+V, Shift+Insert and the context menu's Paste all go through wxWidgets' Paste, which
    /// sends the control <c>WM_PASTE</c>; wxWidgets raises it as this event first, and handling it
    /// keeps <c>WM_PASTE</c> from RichEdit. Text dragged in and dropped doesn't come here. When the
    /// clipboard holds no text, or another application has it open, nothing is pasted.
    /// </remarks>
    private void OnPaste(object? sender, CommandEventArgs e) {
        if (!Editor.IsEditable) {
            return;
        }

        var text = Clipboard.GetText();
        if (String.IsNullOrEmpty(text)) {
            return;
        }

        Editor.WriteText(ToPlainLines(text));
    }

    /// <summary>
    /// <paramref name="text"/> with every line break, <c>\r\n</c>, <c>\r</c> and the others
    /// <see cref="String.ReplaceLineEndings(String)"/> knows, and every VT, as <c>\n</c>.
    /// </summary>
    internal static string ToPlainLines(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return text.ReplaceLineEndings("\n").Replace('\v', '\n');
    }

    /// <summary>
    /// Sets the theme's default color on all of the text, through <see cref="TextCtrl.SetStyles"/>,
    /// as the controller does: out of the undo history, the modified flag kept, and raising no
    /// <see cref="TextCtrl.TextChanged"/>.
    /// </summary>
    private void SetDefaultColor() => colorizer.SetDefaultColor(theme.DefaultForeground);
}
