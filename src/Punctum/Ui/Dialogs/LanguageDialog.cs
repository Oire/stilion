using Oire.Punctum.Coloring;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui.Dialogs;

/// <summary>
/// Asks for the language a document is colored as, for View, Change Language: a labeled filter box
/// and a labeled list of the languages, Plain Text first, then the others by name, with the
/// document's own selected, and OK and Cancel. Typing in the filter box keeps in the list the
/// languages whose name or id holds what's typed, and selects the first; Enter, or a double click
/// in the list, chooses; Escape cancels.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class LanguageDialog: Dialog {
    /// <summary>The list's smallest size, in device-independent pixels, so a dozen languages show at once.</summary>
    private static readonly Size ListSize = new(280, 260);

    private readonly IReadOnlyList<CodeLanguage> languages;
    private readonly IAnnouncer announcer;
    private readonly List<CodeLanguage?> shown = [];

    /// <summary>
    /// Creates the dialog over <paramref name="parent"/>, listing <paramref name="languages"/> after
    /// Plain Text, with <paramref name="current"/> selected, Plain Text when it's null.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="languages">The languages to list after Plain Text, in order.</param>
    /// <param name="current">The language selected at first, or null for Plain Text.</param>
    /// <param name="announcer">What says that no language is listed, when OK is pressed then.</param>
    public LanguageDialog(Window parent, IReadOnlyList<CodeLanguage> languages, CodeLanguage? current, IAnnouncer announcer)
        : base(parent, _("Change Language")) {
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(announcer);

        this.languages = languages;
        this.announcer = announcer;

        // Each label first: a control takes its accessible name from the StaticText just before it.
        FilterLabel = new StaticText(this, _("&Filter:"));
        Filter = new TextCtrl(this);
        ListLabel = new StaticText(this, _("&Language:"));
        List = new ListBox(this, [], style: ListBoxStyle.Single);
        List.SetAccessibleName(_("Language"));
        List.MinSize = FromDip(ListSize);
        List.ItemDoubleClicked += (_, _) => EndModal(StandardId.Ok);
        ShowMatching(String.Empty, current);
        Filter.TextChanged += (_, _) => ShowMatching(Filter.Value, Chosen?.Language);

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(FilterLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Filter, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(ListLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(List, new SizerFlags(1).Expand().Border(Direction.All, border));
        var buttons = CreateStdDialogButtonSizer(DialogButtons.Ok | DialogButtons.Cancel);
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, border));
        Sizer = sizer;
        // Before wxWidgets' own handler, which would close the dialog with nothing chosen.
        OkButton = buttons.AffirmativeButton ?? throw new InvalidOperationException("The dialog has no OK button.");
        OkButton.Click += (_, e) => {
            if (Chosen is not null) {
                e.Skip();
                return;
            }

            AnnounceNothingMatches();
        };
        Fit();
        CenterOnParent();
        Filter.SetFocus();
    }

    /// <summary>The label before the filter box, which names it.</summary>
    internal StaticText FilterLabel { get; }

    /// <summary>The filter box: the list keeps the languages whose name or id holds what's typed.</summary>
    internal TextCtrl Filter { get; }

    /// <summary>The label before the list, which names it.</summary>
    internal StaticText ListLabel { get; }

    /// <summary>The list of languages.</summary>
    internal ListBox List { get; }

    /// <summary>The OK button, the dialog's default, which Enter presses.</summary>
    internal Button OkButton { get; }

    /// <summary>The languages listed, in order, null for Plain Text.</summary>
    internal IReadOnlyList<CodeLanguage?> Shown => shown;

    /// <summary>The language selected, or null when none is, such as when nothing matches the filter.</summary>
    public LanguageChoice? Chosen =>
        List.Selection is var index and >= 0 && index < shown.Count ? new LanguageChoice(shown[index]) : null;

    /// <summary>
    /// Asks over <paramref name="parent"/> for the language a document is colored as, with
    /// <paramref name="current"/> selected, and waits for the answer.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="catalog">The languages to choose from.</param>
    /// <param name="current">The document's language, or null for plain text.</param>
    /// <param name="announcer">What says that no language is listed, when OK is pressed then.</param>
    /// <returns>The language chosen, or null when the user canceled.</returns>
    public static LanguageChoice? Ask(Window parent, GrammarCatalog catalog, CodeLanguage? current, IAnnouncer announcer) {
        ArgumentNullException.ThrowIfNull(catalog);

        using LanguageDialog dialog = new(parent, catalog.Languages, current, announcer);
        return dialog.ShowModal() == StandardId.Ok ? dialog.Chosen : null;
    }

    /// <summary>
    /// Whether <paramref name="language"/>, or Plain Text when it's null, matches
    /// <paramref name="filter"/>: its name or id holds it, whatever the case. An empty filter matches
    /// every language.
    /// </summary>
    internal static bool Matches(CodeLanguage? language, string filter) {
        ArgumentNullException.ThrowIfNull(filter);

        var trimmed = filter.Trim();
        if (trimmed.Length == 0) {
            return true;
        }

        return language is null
            ? NameOf(null).Contains(trimmed, StringComparison.CurrentCultureIgnoreCase)
            : language.Name.Contains(trimmed, StringComparison.CurrentCultureIgnoreCase)
                || language.Id.Contains(trimmed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Says that the filter left no language to choose.</summary>
    private void AnnounceNothingMatches() =>
        announcer.Announce(_("No language matches the filter."), AnnouncementPriority.High);

    /// <summary>What the list shows for <paramref name="language"/>: its name, or Plain Text for null.</summary>
    private static string NameOf(CodeLanguage? language) => language?.Name ?? _("Plain Text");

    /// <summary>
    /// Lists Plain Text and the languages that match <paramref name="filter"/>, and selects
    /// <paramref name="selected"/> if it's listed, or else the first.
    /// </summary>
    private void ShowMatching(string filter, CodeLanguage? selected) {
        shown.Clear();
        if (Matches(null, filter)) {
            shown.Add(null);
        }

        shown.AddRange(languages.Where(language => Matches(language, filter)));
        List.Set(shown.Select(NameOf));
        if (shown.Count == 0) {
            return;
        }

        var index = shown.IndexOf(selected);
        List.Selection = index >= 0 ? index : 0;
        List.EnsureVisible(List.Selection);
    }
}
