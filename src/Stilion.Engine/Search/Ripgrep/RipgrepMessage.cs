using System.Text.Json;

namespace Oire.Stilion.Engine.Search.Ripgrep;

/// <summary>One line of what <c>rg --json</c> writes.</summary>
/// <param name="Type">What it tells: <c>begin</c>, <c>match</c>, <c>context</c>, <c>end</c> or <c>summary</c>.</param>
/// <param name="Data">What it says, in a form of its own for each type.</param>
internal sealed record RipgrepMessage(string Type, JsonElement? Data = null) {
    /// <summary>The <see cref="Type"/> of a message whose data is a <see cref="RipgrepMatch"/>.</summary>
    public const string MatchType = "match";

    /// <summary>The <see cref="Type"/> of the last message, written once every file was searched.</summary>
    public const string SummaryType = "summary";
}
