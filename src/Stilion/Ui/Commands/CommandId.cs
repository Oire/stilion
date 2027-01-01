namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// The id of each command in the <see cref="CommandCatalog"/>, which its menu item sends. The
/// values start above the ids wxWidgets keeps for itself (up to <c>wxID_HIGHEST</c>, 5999) and stay
/// below <see cref="WindowMenu.FirstFileId"/>, where the Window menu's open documents start.
/// </summary>
internal enum CommandId {
    /// <summary>File, Open: asks for a file and opens it.</summary>
    Open = 6001,

    /// <summary>File, New: a new untitled document, in a tab of its own.</summary>
    New,

    /// <summary>File, Close Tab: closes the current tab, asking to save its changes.</summary>
    CloseTab,

    /// <summary>Window, Next Tab: in tab order, or most recently used first.</summary>
    NextTab,

    /// <summary>Window, Previous Tab: in tab order, or most recently used first.</summary>
    PreviousTab,

    /// <summary>File, Exit: every window, with hot exit; no shortcut, as VS Code's on Windows.</summary>
    Exit,

    /// <summary>Edit, Cut.</summary>
    Cut,

    /// <summary>Edit, Copy.</summary>
    Copy,

    /// <summary>Edit, Paste, as plain text.</summary>
    Paste,

    /// <summary>Edit, Select All.</summary>
    SelectAll,

    /// <summary>Help, Open Settings Folder: the roaming folder, in File Explorer.</summary>
    OpenSettingsFolder,

    /// <summary>Help, Open Log Folder: the local folder's logs, in File Explorer.</summary>
    OpenLogFolder,

    /// <summary>Help, About.</summary>
    About,

    /// <summary>File, Save: in the document's format, or where the user chooses while it's untitled.</summary>
    Save,

    /// <summary>File, Save As: where the user chooses.</summary>
    SaveAs,

    /// <summary>File, Save All: every modified document.</summary>
    SaveAll,

    /// <summary>File, Reopen with Encoding: reads the file again in the encoding the user chooses.</summary>
    ReopenWithEncoding,

    /// <summary>File, Save with Encoding: saves in the encoding the user chooses.</summary>
    SaveWithEncoding,

    /// <summary>File, Line Endings, LF.</summary>
    LineEndingLf,

    /// <summary>File, Line Endings, CRLF.</summary>
    LineEndingCrLf,

    /// <summary>File, Line Endings, CR.</summary>
    LineEndingCr,

    /// <summary>View, Word Wrap: wraps the current editor's lines to its window, or stops.</summary>
    WordWrap,

    /// <summary>Edit, Undo: the editor's last edit.</summary>
    Undo,

    /// <summary>Edit, Redo: the edit the last undo took back.</summary>
    Redo,

    /// <summary>Edit, Delete: the selected text, as the Delete key deletes it.</summary>
    Delete,

    /// <summary>Go, Go to Line: asks for a line of the file, or a line and a column, and moves the caret there.</summary>
    GoToLine,

    /// <summary>Edit, Find: the Find dialog, seeded with the selection or the word at the caret.</summary>
    Find,

    /// <summary>Edit, Find Next: the next match after the selection, the Find dialog open or not.</summary>
    FindNext,

    /// <summary>Edit, Find Previous: the previous match before the selection, the Find dialog open or not.</summary>
    FindPrevious,

    /// <summary>Edit, Replace: the Find dialog in Replace mode.</summary>
    Replace,

    /// <summary>View, Change Language: the language the current document is colored as.</summary>
    ChangeLanguage,

    /// <summary>
    /// View, Theme, Follow Windows: the light or the dark theme as Windows is light or dark, and the
    /// system's colors in high contrast.
    /// </summary>
    FollowWindowsTheme,

    /// <summary>View, Theme, Import Theme: a VS Code theme file or extension package, into the themes folder.</summary>
    ImportTheme,

    /// <summary>
    /// View, Import Language: the languages and grammars of a VS Code extension package, into the
    /// grammars folder.
    /// </summary>
    ImportLanguage,

    /// <summary>
    /// File, Open Folder: the folder the user chooses, in the explorer; one folder per window, so the
    /// tabs of a window that has one close first.
    /// </summary>
    OpenFolder,

    /// <summary>File, New Window: another main window, with one new untitled document.</summary>
    NewWindow,

    /// <summary>File, Open Recent: the folders and files opened lately, in a menu to choose from.</summary>
    OpenRecent,

    /// <summary>
    /// View, Explorer: shows the explorer and gives it the focus; with the focus in it already, hides
    /// it, and the editor takes the focus.
    /// </summary>
    Explorer,

    /// <summary>The explorer's New File: a file the user names, in the selected folder, opened in a tab.</summary>
    NewFile,

    /// <summary>The explorer's New Folder: a folder the user names, in the selected folder.</summary>
    NewFolder,

    /// <summary>The explorer's Reveal in File Explorer: the selected item, selected in a File Explorer window.</summary>
    RevealInFileExplorer,

    /// <summary>The explorer's Copy Path: the selected item's full path, on the clipboard.</summary>
    CopyPath,

    /// <summary>The explorer's Copy Relative Path: the selected item's path from the open folder, on the clipboard.</summary>
    CopyRelativePath,

    /// <summary>The explorer's Rename: the selected item's name, edited in place.</summary>
    RenameItem,

    /// <summary>The explorer's Delete: the selected item, to the Recycle Bin, asking first unless the user turned that off.</summary>
    DeleteItem,

    /// <summary>
    /// View, Command Palette (Ctrl+Shift+P): lists the commands that can be done now, and runs the one chosen.
    /// </summary>
    CommandPalette,

    /// <summary>View, Next Pane (F6): the focus to the next pane shown: the explorer, the editor or the bottom pane.</summary>
    NextPane,

    /// <summary>View, Previous Pane (Shift+F6): the focus to the previous pane shown.</summary>
    PreviousPane,

    /// <summary>View, Wider Side Bar (Ctrl+K Right): the explorer wider by a tenth of the window.</summary>
    WiderSideBar,

    /// <summary>View, Narrower Side Bar (Ctrl+K Left): the explorer narrower by a tenth of the window.</summary>
    NarrowerSideBar,

    /// <summary>File, Settings (Ctrl+Comma): the Settings dialog.</summary>
    Settings,

    /// <summary>
    /// File, Close Window (Alt+F4): this window, as its close button closes it: the last one exits
    /// with hot exit, and one of several asks to save its modified tabs.
    /// </summary>
    CloseWindow,

    /// <summary>
    /// View, Panel (Ctrl+J): shows the bottom pane and gives it the focus, or hides it, the editor
    /// taking the focus if it was there.
    /// </summary>
    Panel,

    /// <summary>View, Taller Panel (Ctrl+K Up): the bottom pane taller by a tenth of the window.</summary>
    TallerPanel,

    /// <summary>View, Shorter Panel (Ctrl+K Down): the bottom pane shorter by a tenth of the window.</summary>
    ShorterPanel,

    /// <summary>
    /// View, Notifications (Ctrl+K N): the bottom pane on its Notifications page, the newest notification
    /// selected.
    /// </summary>
    Notifications,

    /// <summary>
    /// View, Search (Ctrl+Shift+F): the bottom pane on its search page, the focus in the field for what to search the
    /// open folder's files for.
    /// </summary>
    Search,

    /// <summary>Help, Check for Updates: shows a newer version of Stilion, or says that there's none.</summary>
    CheckForUpdates,

    /// <summary>
    /// Go, Go to File (Ctrl+P), which is Quick Open: finds a file by part of its name and opens it, at the line typed
    /// after it.
    /// </summary>
    GoToFile,

    /// <summary>Go, Next Search Result (F4): the next match the search page's last search found, opened and selected.</summary>
    NextSearchResult,

    /// <summary>Go, Previous Search Result (Shift+F4): the match before.</summary>
    PreviousSearchResult,
}
