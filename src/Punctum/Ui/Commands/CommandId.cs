namespace Oire.Punctum.Ui.Commands;

/// <summary>
/// The id of each command in the <see cref="CommandCatalog"/>, which its menu item sends. The
/// values start above the ids wxWidgets keeps for itself (up to <c>wxID_HIGHEST</c>, 5999) and stay
/// below 32768, the most a Windows menu item's id can be.
/// </summary>
internal enum CommandId {
    /// <summary>File, Open: asks for a file and opens it.</summary>
    Open = 6001,

    /// <summary>File, Exit.</summary>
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
}
