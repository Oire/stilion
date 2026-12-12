namespace Oire.Punctum;

/// <summary>
/// One check of the smoke run: the first occurrence of <paramref name="Text"/> on line
/// <paramref name="Line"/> of the smoke sample must be tokenized with <paramref name="Scope"/>.
/// </summary>
/// <param name="Line">The line of the smoke sample, counted from 1.</param>
/// <param name="Text">Text on that line; the check looks at the token its first character is in.</param>
/// <param name="Scope">
/// A TextMate scope the token must carry, matched as TextMate matches selectors: the token's scope
/// equals it, or starts with it followed by a dot (<c>comment.block</c> matches
/// <c>comment.block.cs</c>).
/// </param>
internal sealed record SmokeExpectation(int Line, string Text, string Scope);
