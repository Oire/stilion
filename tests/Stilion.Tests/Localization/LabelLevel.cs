namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// The labels whose letters Alt, or a letter in an open menu, chooses between at one time: a menu's items, or a
/// window's controls with one page of its tabs shown.
/// </summary>
/// <param name="Name">What the level is called in a failure, in English.</param>
/// <param name="Labels">Every label that may carry a mnemonic, as made, ampersands and shortcuts included.</param>
/// <param name="Required">Those that must carry one: menu items, buttons, check boxes and radio buttons.</param>
internal sealed record LabelLevel(string Name, IReadOnlyList<string> Labels, IReadOnlyList<string> Required) {
    /// <summary>A level whose every label must have a mnemonic.</summary>
    public LabelLevel(string name, IReadOnlyList<string> labels) : this(name, labels, labels) { }

    /// <summary>The letters two labels share, and the labels that lack one they need; empty when all is well.</summary>
    public IEnumerable<string> FindProblems() => Labels
        .GroupBy(MnemonicOf)
        .Where(static group => group.Key is not null && group.Count() > 1)
        .Select(group => $"{Name}: {group.Key} is taken by {String.Join(" and ", group)}")
        .Concat(Required.Where(static label => MnemonicOf(label) is null).Select(label => $"{Name}: {label} has no mnemonic"));

    /// <summary>The letter after the ampersand in <paramref name="label"/>, a capital, or null when it has none.</summary>
    public static char? MnemonicOf(string label) {
        var text = label.Split('\t')[0].Replace("&&", String.Empty, StringComparison.Ordinal);
        var index = text.IndexOf('&', StringComparison.Ordinal);
        return index >= 0 && index < text.Length - 1 ? Char.ToUpperInvariant(text[index + 1]) : null;
    }
}
