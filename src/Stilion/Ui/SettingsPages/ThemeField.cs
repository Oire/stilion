using Oire.Stilion.Coloring;
using WxKit;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// A theme field of the Appearance page: a choice of every theme by the name it shows, and the theme
/// name the settings keep for it.
/// </summary>
/// <remarks>
/// A name the settings keep that no theme has shows as <c>defaultName</c>, which the editor shows in
/// its place, and is kept unless another theme is chosen, so opening Settings changes no setting by
/// itself. Every member must be called on the GUI thread.
/// </remarks>
/// <param name="choice">The choice the themes are listed in.</param>
/// <param name="shownName">The name the settings keep, shown at first.</param>
/// <param name="defaultName">The theme shown when no theme has <paramref name="shownName"/>.</param>
internal sealed class ThemeField(Choice choice, string shownName, string defaultName) {
    private List<ColorTheme> listed = [];
    private string? firstSelected;

    /// <summary>The choice the themes are listed in.</summary>
    public Choice Choice { get; } = choice;

    /// <summary>The theme name to keep: the one the settings kept until another theme is chosen.</summary>
    public string Setting {
        get {
            var selected = Selected?.Name;
            return selected is null || String.Equals(selected, firstSelected, StringComparison.OrdinalIgnoreCase)
                ? shownName
                : selected;
        }
    }

    /// <summary>The theme selected; null while none is listed.</summary>
    private ColorTheme? Selected =>
        Choice.SelectedIndex >= 0 && Choice.SelectedIndex < listed.Count ? listed[Choice.SelectedIndex] : null;

    /// <summary>Lists <paramref name="themes"/>, keeping the theme selected, or selecting the settings' the first time.</summary>
    public void List(IReadOnlyList<ColorTheme> themes) {
        ArgumentNullException.ThrowIfNull(themes);

        var name = Selected?.Name ?? shownName;
        listed = [.. themes];
        Choice.Set(listed.Select(theme => theme.DisplayName));
        var index = IndexOf(name);
        if (index < 0) {
            index = IndexOf(defaultName);
        }

        Choice.SelectedIndex = Math.Max(index, listed.Count > 0 ? 0 : -1);
        firstSelected ??= Selected?.Name;
    }

    private int IndexOf(string name) =>
        listed.FindIndex(theme => String.Equals(theme.Name, name, StringComparison.OrdinalIgnoreCase));
}
