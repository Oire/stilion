namespace Oire.Stilion.Engine.Search.Ripgrep;

/// <summary>A path or lines in ripgrep's JSON: one of the two is there.</summary>
/// <param name="Text">The text, when its bytes are valid UTF-8.</param>
/// <param name="Bytes">The bytes themselves, written in base64, when they aren't.</param>
internal sealed record RipgrepText(string? Text = null, byte[]? Bytes = null);
