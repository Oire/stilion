namespace Oire.Stilion.Ui;

/// <summary>
/// The fields of the main window's status bar, left to right; each one's value is its index.
/// Screen readers read them all on request: JAWS with Insert+Page Down, NVDA with Insert+End.
/// </summary>
internal enum StatusBarField {
    /// <summary>Messages, such as a chord waiting for its second key; empty most of the time. The wide one.</summary>
    Message,

    /// <summary>The insertion point's line and column: "Line 12, column 5".</summary>
    Position,

    /// <summary>The file's encoding: "UTF-8", "UTF-8 with BOM", "UTF-16 LE", "Windows-1252".</summary>
    Encoding,

    /// <summary>The file's line endings: "LF", "CRLF" or "CR".</summary>
    LineEnding,

    /// <summary>The file's language, such as "C#", or "Plain Text".</summary>
    Language,

    /// <summary>The connection of a remote workspace; empty locally, and until Phase 5.</summary>
    Connection,

    /// <summary>The problems a language server found; empty until Phase 4.</summary>
    Problems,

    /// <summary>How many notifications the window lists: "2 notifications"; empty with none.</summary>
    Notifications,
}
