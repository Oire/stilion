namespace Oire.Stilion.Engine.Workspaces;

/// <summary>What a <see cref="WorkspaceChangeBatch"/> knows of one path since the batch began.</summary>
/// <param name="path">The path.</param>
/// <param name="existedBefore">
/// Whether something was at the path when the batch began: true when the first event on it said
/// so (changed, deleted or renamed away), false when it was created, and null when the first event
/// renamed something onto it, which on Linux may replace a file that was there without a word.
/// </param>
internal sealed class PathHistory(string path, bool? existedBefore) {
    /// <summary>The path.</summary>
    public string Path { get; } = path;

    /// <summary>Whether something was at the path when the batch began; null when that isn't known.</summary>
    public bool? ExistedBefore { get; } = existedBefore;

    /// <summary>Whether something is at the path now.</summary>
    public bool Exists { get; set; } = existedBefore == true;

    /// <summary>
    /// Where the item at the path now was when the batch began; null when it is new in this batch,
    /// or nothing is there.
    /// </summary>
    public string? Item { get; set; } = existedBefore == true ? path : null;

    /// <summary>Whether the content of the item at the path changed since it came there.</summary>
    public bool ContentChanged { get; set; }
}
