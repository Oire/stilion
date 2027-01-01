namespace Oire.Stilion.Services.Session;

/// <summary>What the fields of a window's search page held (<see cref="WindowState.Search"/>), as they were typed.</summary>
internal sealed record SearchState {
    /// <summary>What to search for.</summary>
    public string Text { get; set; } = String.Empty;

    /// <summary>Whether Match case was checked.</summary>
    public bool MatchCase { get; set; }

    /// <summary>Whether Whole word was checked.</summary>
    public bool WholeWord { get; set; }

    /// <summary>Whether Regular expression was checked.</summary>
    public bool RegularExpression { get; set; }

    /// <summary>The patterns of the files to include, with commas between them.</summary>
    public string Include { get; set; } = String.Empty;

    /// <summary>The patterns of the files to exclude, with commas between them.</summary>
    public string Exclude { get; set; } = String.Empty;
}
