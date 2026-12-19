namespace Oire.Punctum;

/// <summary>What a path on the command line asks to open (<see cref="OpenRequest"/>).</summary>
internal enum OpenRequestKind {
    /// <summary>A folder that's there: it opens in a window of its own.</summary>
    Folder,

    /// <summary>A file that's there, perhaps at a line and a column.</summary>
    File,

    /// <summary>
    /// A file that isn't there, in a folder that is: it opens as a new document, unsaved and empty,
    /// which saving creates.
    /// </summary>
    NewFile,

    /// <summary>A folder, or the folder of a file, that isn't there: nothing opens, and the user is told.</summary>
    Missing,
}
