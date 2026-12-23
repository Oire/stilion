namespace Oire.Stilion.Engine.EditorConfig;

/// <summary>How a document is indented: what one indentation level is made of, and how wide a tab is.</summary>
/// <param name="Style">Whether a level is spaces or a tab.</param>
/// <param name="Size">How many columns one level takes.</param>
/// <param name="TabWidth">How many columns a tab character takes.</param>
public sealed record Indentation(IndentStyle Style, int Size, int TabWidth) {
    /// <summary>What a document with no <c>.editorconfig</c> gets: 4 spaces, and a tab 4 columns wide.</summary>
    public static Indentation Default { get; } = new(IndentStyle.Space, 4, 4);

    /// <summary>One indentation level: a tab, or <see cref="Size"/> spaces.</summary>
    public string Unit => Style == IndentStyle.Tab ? "\t" : new string(' ', Size);
}
