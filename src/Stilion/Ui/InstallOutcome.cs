namespace Oire.Stilion.Ui;

/// <summary>What came of starting the installer of a downloaded update (<see cref="UpdateController"/>).</summary>
internal enum InstallOutcome {
    /// <summary>It runs and waits for Stilion to close.</summary>
    Started,

    /// <summary>The session or a backup couldn't be written, so it wasn't started: something unsaved could be lost.</summary>
    SessionNotKept,

    /// <summary>It didn't start: the file was refused, or the user didn't give Windows permission.</summary>
    NotStarted,
}
