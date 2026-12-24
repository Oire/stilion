namespace Oire.Stilion.Measuring;

/// <summary>The searches <see cref="SearchMeasurer"/> times.</summary>
internal enum SearchKind {
    /// <summary>A word in every file, whose search stops at the most matches a search gives.</summary>
    CommonWord,

    /// <summary>
    /// A word in one file alone (<see cref="SampleProject.RareWord"/>): its first result may come only when most of the
    /// files were looked into.
    /// </summary>
    RareWord,

    /// <summary>A regular expression.</summary>
    RegularExpression,

    /// <summary>A whole word in its letter case, which is also there in the other case and inside longer words.</summary>
    CaseSensitiveWholeWord,
}
