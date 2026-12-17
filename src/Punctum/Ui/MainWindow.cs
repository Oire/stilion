using System.Reflection;
using Oire.Punctum.Coloring;
using Oire.Punctum.Documents;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Engine.Workspaces;
using Oire.Punctum.Services;
using Oire.Punctum.Ui.Commands;
using Oire.Punctum.Utils;
using Oire.Punctum.Utils.Constants;
using Serilog;
using TextMateSharp.Grammars;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Punctum.Utils.Constants.App;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Ui;

/// <summary>
/// Punctum's main window: the menus built from its <see cref="CommandCatalog"/>, the open documents
/// in <see cref="EditorTabs"/> filling the client area, and the native status bar with the fields of
/// <see cref="StatusBarField"/>, for the current document. Its title is <c>&lt;file&gt; - Punctum</c>,
/// with <c>*</c> before a modified file's name, as Notepad shows it, and Punctum alone with no
/// document open.
/// </summary>
/// <remarks>
/// <para>
/// It announces through <see cref="Announcer"/>: the app's one <see cref="PrismAnnouncer"/> first,
/// then a <see cref="LiveRegionAnnouncer"/> over a <see cref="LiveRegion"/> of its own.
/// </para>
/// <para>
/// The status bar changes a field only when its text changes, and the line and column only when
/// the insertion point moves to another one, at idle time: a screen reader may announce each
/// change. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class MainWindow: Frame {
    /// <summary>
    /// The size the window opens at, in device-independent pixels, until the session keeps it (Task 27).
    /// </summary>
    private static readonly Size InitialSize = new(900, 650);

    /// <summary>
    /// The width of each status bar field, in the order of <see cref="StatusBarField"/>, in
    /// device-independent pixels; the messages field, -1, takes what the others leave.
    /// </summary>
    private static readonly int[] FieldWidths = [-1, 150, 110, 50, 110, 100, 90];

    private readonly AppFolders folders;
    private readonly SettingsService settings;
    private readonly GrammarCatalog catalog = new();
    private readonly ILogger logger = Log.ForContext<MainWindow>();
    private readonly string[] shownFields = new string[FieldWidths.Length];
    private (int Line, int Column) shownPosition = (-1, -1);

    /// <summary>
    /// Creates the window with one new untitled document, announcing through <paramref name="prism"/> first.
    /// </summary>
    /// <param name="folders">The app's folders, which Help opens.</param>
    /// <param name="settings">The settings, read as they're needed, such as Ctrl+Tab's order.</param>
    /// <param name="prism">The app's one announcer through prism.</param>
    public MainWindow(AppFolders folders, SettingsService settings, PrismAnnouncer prism)
        : this(folders, settings, region => new CompositeAnnouncer(prism, new LiveRegionAnnouncer(region))) { }

    /// <summary>
    /// Creates the window with one new untitled document, announcing through what
    /// <paramref name="createAnnouncer"/> makes of the window's live region, so tests capture the
    /// announcements.
    /// </summary>
    internal MainWindow(AppFolders folders, SettingsService settings, Func<LiveRegion, IAnnouncer> createAnnouncer)
        : base(null, App.Name) {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(createAnnouncer);

        this.folders = folders;
        this.settings = settings;
        ShowAboutBox = info => AboutBox.Show(info, this);
        ShowError = message => MessageBox.Show(
            message,
            App.Name,
            MessageDialogStyle.Ok | MessageDialogStyle.IconError,
            this
        );
        ChooseSavePath = ChooseSavePathInDialog;
        Size = FromDip(InitialSize);

        Tabs = new EditorTabs(this, catalog, catalog.LoadTheme(ThemeName.LightPlus)) { Save = SaveAsync };
        // It shows nothing, so it stays out of the sizer.
        Announcer = createAnnouncer(new LiveRegion(this));
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(Tabs, new SizerFlags(1).Expand());
        Sizer = sizer;
        Switcher = new TabSwitcher(Tabs, Announcer, () => this.settings.Current.General.CtrlTabOrder);

        Commands = new CommandCatalog();
        AddCommands();
        MenuBuilder.Attach(this, Commands);
        WindowMenu = new WindowMenu(this, Commands, Tabs);

        // The native status bar, which screen readers read on request. Menu items have no help
        // text to show in it.
        CreateStatusBar(FieldWidths.Length);
        SetStatusWidths(FieldWidths.Select(width => width < 0 ? width : FromDip(width)));

        Idle += OnIdle;
        Tabs.CurrentChanged += (_, _) => {
            ShowTitle();
            ShowStatus();
        };
        Tabs.PageEdited += (sender, _) => {
            if (ReferenceEquals(sender, Tabs.Current)) {
                ShowTitle();
            }
        };
        // Ctrl may be released in another window, and the release never comes here.
        Activated += (_, e) => {
            e.Skip();
            if (!e.IsActive) {
                Switcher.Forget();
            }
        };

        Tabs.AddUntitled();
        ShowTitle();
        ShowStatus();
    }

    /// <summary>The open documents, each on a tab.</summary>
    internal EditorTabs Tabs { get; }

    /// <summary>Ctrl+Tab and Ctrl+Shift+Tab.</summary>
    internal TabSwitcher Switcher { get; }

    /// <summary>The Window menu's list of the open documents.</summary>
    internal WindowMenu WindowMenu { get; }

    /// <summary>The current document's editor page.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    internal EditorPage Page => Tabs.Current ?? throw new InvalidOperationException("No document is open.");

    /// <summary>The text control the current document is shown and edited in.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    internal TextCtrl Editor => Page.Editor;

    /// <summary>Keeps the editor's lines in view colored.</summary>
    /// <exception cref="InvalidOperationException">The file's language has no grammar.</exception>
    internal ColoringController Coloring => Page.Coloring;

    /// <summary>The window's commands, which its menus are built from.</summary>
    internal CommandCatalog Commands { get; }

    /// <summary>What the window announces through: prism's screen reader, or else its live region.</summary>
    internal IAnnouncer Announcer { get; }

    /// <summary>The format of the current document: how its file stores the text.</summary>
    /// <exception cref="InvalidOperationException">No document is open.</exception>
    internal TextFileFormat Format => Page.Document.Format;

    /// <summary>Opens a folder in File Explorer, false when Windows couldn't; tests replace it.</summary>
    internal Func<string, bool> OpenFolder { get; set; } = Desktop.Open;

    /// <summary>Shows the About box; tests replace it, since it waits for the user.</summary>
    internal Action<AboutDialogInfo> ShowAboutBox { get; set; }

    /// <summary>Tells the user something went wrong; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// Asks where to save the untitled document named so, null when the user canceled; tests replace
    /// it, since the dialog waits for the user.
    /// </summary>
    internal Func<string, string?> ChooseSavePath { get; set; }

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
    /// for <paramref name="extension"/> and with the focus in the editor (<see cref="EditorPage.ShowText"/>),
    /// and puts its language in the status bar.
    /// </summary>
    /// <param name="text">The file's text; its line breaks may be <c>\r\n</c>, <c>\r</c> or <c>\n</c>.</param>
    /// <param name="extension">
    /// The file's extension with its dot, as <see cref="Path.GetExtension(String)"/> gives it.
    /// </param>
    internal void ShowText(string text, string extension) {
        Page.ShowText(text, extension);
        ShowTitle();
        ShowStatus();
    }

    /// <summary>
    /// Opens the file at <paramref name="path"/> through a <see cref="LocalWorkspace"/> on its
    /// folder, in the encoding <see cref="TextFileDecoder"/> finds, or says why it can't. A file
    /// already open switches to its tab. The file goes on a tab of its own, unless the current tab
    /// holds an untitled document still empty and unchanged, which it takes the place of. Task 11
    /// opens files properly: binary files, large files, and the problems the decoder reports.
    /// </summary>
    internal async Task OpenAsync(string path) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var fullPath = Path.GetFullPath(path);
        if (Tabs.Find(WorkspaceKind.Local, fullPath) is { } open) {
            Tabs.Select(open);
            return;
        }

        // The document keeps it, to save through; a local workspace holds nothing to dispose.
        LocalWorkspace workspace = new(Path.GetDirectoryName(fullPath) ?? fullPath);
        var name = workspace.GetName(fullPath);
        DecodedTextFile file;
        try {
            file = TextFileDecoder.Decode(await workspace.ReadFileAsync(fullPath, DisposedToken));
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to open {Path}", fullPath);
            ShowError(OpenFailureMessage(name, error.Error));
            Tabs.FocusCurrent();
            return;
        }

        // Opened meanwhile, by a second Open of the same file.
        if (Tabs.Find(WorkspaceKind.Local, fullPath) is { } opened) {
            Tabs.Select(opened);
            return;
        }

        var page = Tabs.Current is { } current && IsUntouched(current) ? current : Tabs.Add();
        page.Document.Format = file.Format;
        // Before the text is shown and colored: the screen reader reads the title when the window
        // comes back to the front, which may be before then.
        page.SetFile(workspace, fullPath);
        Tabs.ShowLabel(page);
        Tabs.Select(page);
        ShowText(file.Text, Path.GetExtension(fullPath));
        logger.Information(
            "Opened {Path}: code page {CodePage}, {LineEnding}",
            fullPath,
            file.Format.CodePage,
            file.Format.LineEnding
        );
    }

    /// <summary>
    /// Saves <paramref name="page"/>'s document: encoded in its format and written through its
    /// workspace, or, while it's untitled, to the file the user chooses, which it then holds. The
    /// modified flag is cleared only once the write succeeded, and only if the text didn't change
    /// meanwhile. A failure is told in one sentence, and the text stays. Task 11 saves properly:
    /// Save As after access denied, and text the encoding can't hold.
    /// </summary>
    /// <returns>Whether the document was saved; false when the user canceled or the write failed.</returns>
    internal async Task<bool> SaveAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        var workspace = document.Workspace;
        var path = document.Path;
        if (workspace is null || path is null) {
            if (ChooseSavePath(document.Name) is not { } chosen) {
                return false;
            }

            path = Path.GetFullPath(chosen);
            workspace = new LocalWorkspace(Path.GetDirectoryName(path) ?? path);
        }

        var name = workspace.GetName(path);
        var text = page.Editor.Value;
        try {
            var bytes = TextFileEncoder.Encode(text, document.Format);
            await workspace.WriteFileAsync(path, bytes, DisposedToken);
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to save {Path}", path);
            ShowError(SaveFailureMessage(name, error.Error));
            return false;
        }

        if (page.IsDisposed) {
            return true;
        }

        if (document.IsUntitled) {
            page.SetFile(workspace, path);
            page.SetLanguage(Path.GetExtension(path));
        }

        if (String.Equals(page.Editor.Value, text, StringComparison.Ordinal)) {
            page.Editor.DiscardEdits();
        }

        Tabs.ShowLabel(page);
        if (ReferenceEquals(page, Tabs.Current)) {
            ShowTitle();
            ShowStatus();
        }

        logger.Information("Saved {Path}", path);
        return true;
    }

    /// <summary>
    /// Whether <paramref name="page"/> holds an untitled document still empty and unchanged, which a
    /// file opened takes the place of.
    /// </summary>
    private static bool IsUntouched(EditorPage page) =>
        page.Document.IsUntitled && !page.Document.IsModified && page.Editor.LastPosition == 0;

    /// <summary>
    /// The window's title: the document's name, with <c>*</c> before it when it's modified, then the
    /// folder's when one is open (Task 22), then Punctum.
    /// </summary>
    internal static string FormatTitle(string documentName, bool isModified, string? folderName) {
        ArgumentException.ThrowIfNullOrEmpty(documentName);

        var shownName = isModified ? "*" + documentName : documentName;
        return folderName is null
            ? _("{0} - {1}", shownName, App.Name)
            : _("{0} - {1} - {2}", shownName, folderName, App.Name);
    }

    /// <summary>What Help, About shows: the name, the version GitVersion gave the build, and the license.</summary>
    internal static AboutDialogInfo CreateAboutInfo() {
        var assembly = typeof(MainWindow).Assembly;
        // The description and the license go together: a license of its own would turn Windows'
        // message box into wxWidgets' own dialog, with the license behind a button.
        return new AboutDialogInfo {
            Name = App.Name,
            Version = VersionOf(assembly),
            Description = _("A light, fast, accessible code editor.") + "\n"
                + _("Licensed under the Apache License, Version 2.0."),
            Copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright,
        };
    }

    /// <summary>
    /// The informational version GitVersion writes, without build metadata after a "+", or the
    /// assembly version when there's none.
    /// </summary>
    internal static string VersionOf(Assembly assembly) {
        ArgumentNullException.ThrowIfNull(assembly);

        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (String.IsNullOrWhiteSpace(informational)) {
            return assembly.GetName().Version?.ToString() ?? String.Empty;
        }

        var metadata = informational.IndexOf('+', StringComparison.Ordinal);
        return metadata >= 0 ? informational[..metadata] : informational;
    }

    /// <summary>What the user is told when a file isn't saved, for <paramref name="error"/>.</summary>
    private static string SaveFailureMessage(string name, WorkspaceError error) => error switch {
        WorkspaceError.AccessDenied => _("Punctum couldn't save {0}: you may not write there.", name),
        WorkspaceError.NotFound => _("Punctum couldn't save {0}: its folder isn't there.", name),
        _ => _("Punctum couldn't save {0}. The log has the details.", name),
    };

    /// <summary>What the user is told when a file doesn't open, for <paramref name="error"/>.</summary>
    private static string OpenFailureMessage(string name, WorkspaceError error) => error switch {
        WorkspaceError.NotFound => _("Punctum couldn't open {0}: the file isn't there.", name),
        WorkspaceError.AccessDenied => _("Punctum couldn't open {0}: you may not read it.", name),
        _ => _("Punctum couldn't open {0}. The log has the details.", name),
    };

    /// <summary>Adds the window's commands to <see cref="Commands"/>.</summary>
    private void AddCommands() {
        // TRANSLATORS: The letter after & in each menu item is its mnemonic: on each menu, every
        // item's must differ from the others'.
        Commands.Add(new AppCommand {
            Id = CommandId.New,
            Menu = CommandMenu.File,
            Group = 0,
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
            Id = CommandId.CloseTab,
            Menu = CommandMenu.File,
            Group = 1,
            Label = _("&Close Tab"),
            Shortcut = "Ctrl+W",
            Run = async () => {
                if (Tabs.Current is { } page) {
                    await Tabs.CloseAsync(page);
                }
            },
            IsEnabled = () => Tabs.Current is not null,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Exit,
            Menu = CommandMenu.File,
            Group = 9,
            Label = _("E&xit"),
            Shortcut = "Alt+F4",
            Run = () => Close(),
        });

        Commands.Add(new AppCommand {
            Id = CommandId.Cut,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("Cu&t"),
            Shortcut = "Ctrl+X",
            Run = () => Tabs.Current?.Editor.Cut(),
            IsEnabled = () => Tabs.Current?.Editor.CanCut == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Copy,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("&Copy"),
            Shortcut = "Ctrl+C",
            Run = () => Tabs.Current?.Editor.Copy(),
            IsEnabled = () => Tabs.Current?.Editor.CanCopy == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.Paste,
            Menu = CommandMenu.Edit,
            Group = 1,
            Label = _("&Paste"),
            Shortcut = "Ctrl+V",
            // Through WM_PASTE, which the page turns into a plain-text paste.
            Run = () => Tabs.Current?.Editor.Paste(),
            IsEnabled = () => Tabs.Current?.Editor.CanPaste == true,
        });
        Commands.Add(new AppCommand {
            Id = CommandId.SelectAll,
            Menu = CommandMenu.Edit,
            Group = 2,
            Label = _("Select &All"),
            Shortcut = "Ctrl+A",
            // The text alone: SelectAll would take RichEdit's final paragraph mark too.
            Run = () => Tabs.Current?.Editor.SetSelection(0, Tabs.Current.Editor.LastPosition),
            IsEnabled = () => Tabs.Current?.Editor.LastPosition > 0,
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
            Id = CommandId.About,
            Menu = CommandMenu.Help,
            Group = 2,
            Label = _("&About {0}", App.Name),
            Run = () => ShowAboutBox(CreateAboutInfo()),
        });
    }

    /// <summary>File, Open: asks for a file and opens it.</summary>
    private async Task ChooseAndOpenAsync() {
        string path;
        using (FileDialog dialog = new(
            this,
            _("Open"),
            wildcard: _("All files (*.*)|*.*"),
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist
        )) {
            if (dialog.ShowModal() != StandardId.Ok) {
                Tabs.FocusCurrent();
                return;
            }

            path = dialog.Path;
        }

        await OpenAsync(path);
    }

    /// <summary>Asks with the native file dialog where to save the document <paramref name="name"/>.</summary>
    private string? ChooseSavePathInDialog(string name) {
        using FileDialog dialog = new(
            this,
            _("Save As"),
            defaultFileName: name,
            wildcard: _("All files (*.*)|*.*"),
            style: FileDialogStyle.Save | FileDialogStyle.OverwritePrompt
        );
        return dialog.ShowModal() == StandardId.Ok ? dialog.Path : null;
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
            ShowError(_("Punctum couldn't create the folder. {0}", error.Message));
            return;
        }

        if (!OpenFolder(folder)) {
            logger.Warning("Windows couldn't open the folder {Folder}", folder);
            ShowError(_("Windows couldn't open the folder {0}.", folder));
        }
    }

    /// <summary>
    /// Puts the document's name, and whether it's modified, in the title, unless it says that already.
    /// </summary>
    private void ShowTitle() {
        var title = Tabs.Current is { } page
            ? FormatTitle(page.DocumentName, page.Document.IsModified, folderName: null)
            : App.Name;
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
        shownPosition = ReadPosition(page.Editor);
        SetField(StatusBarField.Position, PositionText(shownPosition));
        SetField(StatusBarField.Encoding, FormatNames.OfEncoding(format));
        SetField(StatusBarField.LineEnding, FormatNames.OfLineEnding(format.LineEnding));
        SetField(StatusBarField.Language, page.LanguageName);
    }

    /// <summary>
    /// When the application is idle, after a key, a click or an edit: shows the insertion point's
    /// line and column again if either changed. Typing that stays on its line changes the column,
    /// scrolling changes neither.
    /// </summary>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        if (Tabs.Current is not { } page || page.IsDisposed) {
            return;
        }

        var position = ReadPosition(page.Editor);
        if (position == shownPosition) {
            return;
        }

        shownPosition = position;
        SetField(StatusBarField.Position, PositionText(position));
    }

    /// <summary>"Line 12, column 5", for a line and column counted from 0.</summary>
    private static string PositionText((int Line, int Column) position) =>
        _("Line {0}, column {1}", position.Line + 1, position.Column + 1);

    /// <summary>
    /// The insertion point's line and column, from 0, read from RichEdit: the line through
    /// <c>EM_EXLINEFROMCHAR</c>, which goes from characters to lines even where it hasn't laid them
    /// out yet, and its start through <c>EM_LINEINDEX</c>, or from the text when RichEdit hasn't
    /// laid the line out. The editor doesn't wrap and holds no soft line break, so its lines are the
    /// text's; Task 12 counts them from the text itself (<c>LineMap</c>).
    /// </summary>
    private static (int Line, int Column) ReadPosition(TextCtrl editor) {
        var handle = editor.NativeHandle;
        var position = editor.InsertionPoint;
        var line = (int)TomNativeMethods.SendMessage(handle, RichEdit.EmExLineFromChar, 0, position);
        var lineStart = (int)TomNativeMethods.SendMessage(handle, RichEdit.EmLineIndex, line, 0);
        if (lineStart < 0 || lineStart > position) {
            lineStart = position == 0 ? 0 : editor.Value.LastIndexOf('\n', position - 1) + 1;
        }

        return (line, position - lineStart);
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
