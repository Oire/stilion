namespace Oire.Stilion.Services.Session;

/// <summary>
/// What <c>session.json</c> holds: every main window open when the app last wrote it, in the order
/// they were opened, each with its folder, its place and its tabs (<see cref="WindowState"/>). The next
/// start opens them again, the unsaved text coming from the backups beside it.
/// </summary>
/// <remarks>
/// Written and read through <see cref="SessionJsonContext"/>. A value that's null or out of range in
/// the file is put back to its default as it's read (<see cref="SessionService.Normalize"/>).
/// </remarks>
internal sealed record SessionState {
    /// <summary>The version this build writes, which a later one may read differently.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The version of the format the file was written in.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>The windows, in the order they were opened.</summary>
    public IReadOnlyList<WindowState> Windows { get; set; } = [];
}
