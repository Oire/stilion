using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Services.Session;

namespace Oire.Stilion.Search;

/// <summary>One search of a <see cref="SearchController"/>: what it was for, and who asked for it.</summary>
/// <param name="workspace">The folder searched.</param>
/// <param name="state">What the page's fields held as it started.</param>
/// <param name="isAsked">Whether the user asked for it, with Enter or the button, rather than it starting as they typed.</param>
/// <param name="source">What stops it.</param>
internal sealed class SearchAttempt(
    IWorkspace workspace,
    SearchState state,
    bool isAsked,
    CancellationTokenSource source
) {
    /// <summary>What the page's fields held as it started.</summary>
    public SearchState State => state;

    /// <summary>
    /// Whether the user asked for it, with Enter or the button. They may still do so for one that started as they typed.
    /// </summary>
    public bool IsAsked { get; set; } = isAsked;

    /// <summary>What stops it.</summary>
    public CancellationTokenSource Source => source;

    /// <summary>How it ended, when the user typed on meanwhile, so it wasn't said; null for said, or for no end yet.</summary>
    public string? Unsaid { get; set; }

    /// <summary>Ends with the search, however that ends.</summary>
    public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether it's for <paramref name="asked"/> in <paramref name="folder"/>.</summary>
    public bool IsFor(IWorkspace folder, SearchState asked) => ReferenceEquals(workspace, folder) && state == asked;
}
