namespace Oire.Punctum.Documents;

/// <summary>
/// What became of a save: written, or not, and, for an automatic save that failed, what the user is
/// told; a save that didn't happen for a reason of its own (the user said no, or an automatic save
/// skipped a document it mustn't save) has no failure to tell.
/// </summary>
/// <param name="IsSaved">Whether the file was written.</param>
/// <param name="Failure">Why it wasn't, in one sentence, or null when it was, or there's nothing to tell.</param>
internal sealed record SaveOutcome(bool IsSaved, string? Failure) {
    /// <summary>Written.</summary>
    public static SaveOutcome Saved { get; } = new(true, null);

    /// <summary>Not written, with nothing to tell.</summary>
    public static SaveOutcome NotSaved { get; } = new(false, null);

    /// <summary>Not written, because of <paramref name="failure"/>, which the user is told.</summary>
    public static SaveOutcome Failed(string failure) {
        ArgumentException.ThrowIfNullOrEmpty(failure);

        return new SaveOutcome(false, failure);
    }
}
