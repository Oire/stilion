namespace Oire.Stilion.Tools;

/// <summary>Why a tool couldn't be downloaded, as far as the user is told.</summary>
internal enum ToolDownloadError {
    /// <summary>Something else; the log has the details.</summary>
    Other,

    /// <summary>The server couldn't be reached, stopped answering or broke off.</summary>
    Connection,

    /// <summary>What came isn't the archive <c>tools.json</c> names, so it was deleted.</summary>
    WrongFile,

    /// <summary>The disk is full, or Stilion may not write there.</summary>
    Disk,
}
