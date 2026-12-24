using Oire.Stilion.Coloring;
using Oire.Stilion.Utils;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Asks for the language a document is colored as, for View, Change Language: a <see cref="FilterListDialog"/> of the
/// languages, Plain Text first, then the others by name, with the document's own selected. The filter keeps the
/// languages whose name or id holds what's typed, in their order, and the selected one stays selected while it's listed;
/// once typing pauses, how many are listed and which is selected is said. Up and Down in the filter box move the list's
/// selection, which is said too, since the focus stays in the box, and a letter typed in the list goes to a language
/// that starts with it. A language imported from a VS Code extension is listed with "(imported)" after its name, and
/// Remove, enabled while one is selected, deletes it with everything its extension brought, once the user says yes.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class LanguageDialog: FilterListDialog {
    /// <summary>The list's smallest size, in device-independent pixels, so a dozen languages show at once.</summary>
    private static readonly Size ListSize = new(280, 260);

    private readonly IAnnouncer announcer;
    private readonly Func<CodeLanguage, IReadOnlyList<CodeLanguage>>? remove;
    private IReadOnlyList<CodeLanguage> languages;

    /// <summary>
    /// Creates the dialog over <paramref name="parent"/>, listing <paramref name="languages"/> after
    /// Plain Text, with <paramref name="current"/> selected, Plain Text when it's null.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="languages">The languages to list after Plain Text, in order.</param>
    /// <param name="current">The language selected at first, or null for Plain Text.</param>
    /// <param name="announcer">What says that no language is listed, when OK is pressed then, and what was removed.</param>
    /// <param name="remove">
    /// Removes an imported language, with the others of its extension, and gives the languages left;
    /// it may throw <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>. Null when
    /// nothing can be removed: Remove stays disabled.
    /// </param>
    public LanguageDialog(
        Window parent,
        IReadOnlyList<CodeLanguage> languages,
        CodeLanguage? current,
        IAnnouncer announcer,
        Func<CodeLanguage, IReadOnlyList<CodeLanguage>>? remove = null
    ) : base(
        parent,
        new FilterListLabels(
            // TRANSLATORS: The dialog's title. In this dialog a language is a programming language, such as C#.
            _("Change Language"),
            // TRANSLATORS: The field over the list: only the languages with this text in their names are listed.
            _("&Filter:"),
            // TRANSLATORS: A programming language, such as C#.
            _("&Language:"),
            // TRANSLATORS: A programming language, such as C#.
            _("Language"),
            _("&Remove")
        ),
        ItemsOf(languages),
        announcer,
        selected: ItemOf(current),
        // What is listed, and typed, is languages' names, such as C#.
        isLeftToRight: true,
        listSize: ListSize
    ) {
        this.languages = languages;
        this.announcer = announcer;
        this.remove = remove;
        Confirm = question => QuestionDialog.Ask(this, question);
        ShowError = message => MessageBox.Show(message, App.Name, MessageDialogStyle.Ok | MessageDialogStyle.IconError, this);
        RemoveButton = ActionButton!;
        RemoveButton.Click += (_, _) => RemoveChosen();
        SelectedItemChanged += (_, _) => ShowCanRemove();
        ShowCanRemove();
    }

    /// <summary>Remove: enabled while an imported language is selected.</summary>
    internal Button RemoveButton { get; }

    /// <summary>Asks whether to remove, saying whether the answer was yes; tests replace it, since it waits for the user.</summary>
    internal Func<Question, bool> Confirm { get; set; }

    /// <summary>Tells the user a language couldn't be removed; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>The languages listed, in order, null for Plain Text.</summary>
    internal IReadOnlyList<CodeLanguage?> Shown => [.. Rows.Select(static item => (CodeLanguage?)item.Tag)];

    /// <summary>The language selected, or null when none is, such as when nothing matches the filter.</summary>
    public LanguageChoice? Chosen => ChosenItem is { } item ? new LanguageChoice((CodeLanguage?)item.Tag) : null;

    /// <inheritdoc/>
    protected override TimeSpan ResultDelay => TimeSpan.FromMilliseconds(400);

    /// <inheritdoc/>
    protected override AnnouncementPriority ResultPriority => AnnouncementPriority.Medium;

    /// <inheritdoc/>
    protected override bool IsSelectionKept => true;

    /// <summary>
    /// Asks over <paramref name="parent"/> for the language a document is colored as, with
    /// <paramref name="current"/> selected, and waits for the answer.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="catalog">The languages to choose from.</param>
    /// <param name="current">The document's language, or null for plain text.</param>
    /// <param name="announcer">What says that no language is listed, when OK is pressed then, and what was removed.</param>
    /// <param name="remove">
    /// Removes an imported language and gives the languages left (the constructor's
    /// <c>remove</c>), or null when nothing can be removed.
    /// </param>
    /// <returns>The language chosen, or null when the user canceled.</returns>
    public static LanguageChoice? Ask(
        Window parent,
        GrammarCatalog catalog,
        CodeLanguage? current,
        IAnnouncer announcer,
        Func<CodeLanguage, IReadOnlyList<CodeLanguage>>? remove = null
    ) {
        ArgumentNullException.ThrowIfNull(catalog);

        using LanguageDialog dialog = new(parent, catalog.Languages, current, announcer, remove);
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

    /// <summary>The languages that match, in their own order: there are too few for the best match to come first.</summary>
    protected override IReadOnlyList<FilterListItem> FindMatches(
        IReadOnlyList<FilterListItem> candidates,
        string filter,
        CancellationToken cancellationToken
    ) => [.. candidates.Where(item => Matches((CodeLanguage?)item.Tag, filter))];

    /// <summary>How many languages are listed and which is selected, or that none matches.</summary>
    protected override string DescribeResult() => Chosen is { } chosen
        // TRANSLATORS: {0} is how many programming languages the filter leaves in the list, {1} the name of the
        // selected one.
        ? _n("{0} language. {1} selected.", "{0} languages. {1} selected.", MatchCount, MatchCount, NameOf(chosen.Language))
        : DescribeNoMatch();

    /// <inheritdoc/>
    protected override string DescribeNoMatch() => _("No language matches the filter.");

    /// <summary>
    /// Up and Down in the filter box move the list's selection, which is said, as the focus stays in
    /// the filter box; any other key goes on.
    /// </summary>
    protected override bool HandleFilterKey(KeyEventArgs e) {
        ArgumentNullException.ThrowIfNull(e);

        var step = e.Modifiers == KeyModifiers.None
            ? e.KeyCode switch {
                KeyCode.Up or KeyCode.NumpadUp => -1,
                KeyCode.Down or KeyCode.NumpadDown => 1,
                _ => 0,
            }
            : 0;
        if (step == 0 || Rows.Count == 0) {
            return false;
        }

        var index = Math.Clamp(List.SelectedIndex + step, 0, Rows.Count - 1);
        if (index != List.SelectedIndex) {
            SelectRow(index);
            ShowCanRemove();
        }

        ForgetResult();
        announcer.Announce(Rows[index].Text, AnnouncementPriority.High);
        return true;
    }

    /// <summary>The list keeps its own way to a language by its first letters.</summary>
    protected override bool HandleListCharacter(KeyEventArgs e) => false;

    /// <summary>
    /// What the list shows for <paramref name="language"/>: its name, with "(imported)" after an
    /// imported language's, or Plain Text for null. It has no direction mark
    /// (<see cref="RightToLeftText"/>), since the list reads left to right.
    /// </summary>
    internal static string NameOf(CodeLanguage? language) => language switch {
        // TRANSLATORS: What the status bar and the list of languages say of a file in no programming language.
        null => _("Plain Text"),
        // TRANSLATORS: {0} is a programming language that the user imported.
        { IsImported: true } => RightToLeftText.Remove(_("{0} (imported)", language.Name)),
        _ => language.Name,
    };

    /// <summary>Enables Remove while an imported language is selected and something can remove it.</summary>
    private void ShowCanRemove() {
        var canRemove = remove is not null && Chosen?.Language is { IsImported: true };
        if (RemoveButton.IsEnabled != canRemove) {
            RemoveButton.IsEnabled = canRemove;
        }
    }

    /// <summary>
    /// Remove: asks whether to remove the imported language selected, with the others its extension
    /// brought, removes them, lists what's left, and says what was removed, or why it couldn't be.
    /// When Remove had the focus and is disabled now, the focus goes to the list, whose selection
    /// the screen reader reads.
    /// </summary>
    private void RemoveChosen() {
        if (remove is null || Chosen?.Language is not { IsImported: true } language) {
            return;
        }

        var names = RightToLeftText.Join(
            languages.Where(other => other.ImportFolder == language.ImportFolder).Select(static other => other.Name)
        );
        Question question = new(
            // TRANSLATORS: {0} is a programming language, or several with commas between them.
            _("Remove {0}? Stilion will delete the imported files.", names),
            QuestionButtons.Remove,
            IsNoDefault: true
        );
        if (!Confirm(question)) {
            return;
        }

        IReadOnlyList<CodeLanguage> left;
        try {
            left = remove(language);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            // TRANSLATORS: {0} is a programming language, or several; {1} is a sentence that says why.
            ShowError(_("Stilion couldn't remove {0}. {1}", names, FailureMessages.Reason(error)));
            return;
        }

        var hadFocus = RemoveButton.HasFocus;
        languages = left;
        // A bundled language the imported one took the place of is back, and selected.
        ReplaceItems(ItemsOf(left), selected: ItemOf(left.FirstOrDefault(other => other.Id == language.Id)));
        if (hadFocus && !RemoveButton.IsEnabled) {
            List.SetFocus();
        }

        // TRANSLATORS: {0} is a programming language, or several with commas between them.
        announcer.Announce(_("Removed {0}.", names), AnnouncementPriority.Medium);
    }

    /// <summary>The list's items: Plain Text, then <paramref name="languages"/>.</summary>
    private static IReadOnlyList<FilterListItem> ItemsOf(IReadOnlyList<CodeLanguage> languages) {
        ArgumentNullException.ThrowIfNull(languages);

        return [ItemOf(null), .. languages.Select(ItemOf)];
    }

    private static FilterListItem ItemOf(CodeLanguage? language) => new(NameOf(language), Tag: language);
}
