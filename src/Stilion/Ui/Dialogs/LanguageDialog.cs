using Oire.Stilion.Coloring;
using Oire.Stilion.Documents;
using Oire.Stilion.Utils;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Asks for the language a document is colored as, for View, Change Language: a labeled filter box
/// and a labeled list of the languages, Plain Text first, then the others by name, with the
/// document's own selected, and OK and Cancel. Typing in the filter box keeps in the list the
/// languages whose name or id holds what's typed, and selects the first; once typing pauses, how many
/// are listed and which is selected is said, since the screen reader is in the filter box, not the
/// list. Up and Down in the filter box move the list's selection, which is said too. Enter, or a
/// double click in the list, chooses; Escape cancels. A language imported from a VS Code extension is listed
/// with "(imported)" after its name, and Remove, enabled while one is selected, deletes it with
/// everything its extension brought, once the user says yes.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class LanguageDialog: Dialog {
    /// <summary>The list's smallest size, in device-independent pixels, so a dozen languages show at once.</summary>
    private static readonly Size ListSize = new(280, 260);

    /// <summary>How long typing in the filter box pauses before what it left listed is said.</summary>
    internal static readonly TimeSpan ResultDelay = TimeSpan.FromMilliseconds(400);

    private readonly IAnnouncer announcer;
    private readonly Func<CodeLanguage, IReadOnlyList<CodeLanguage>>? remove;
    private readonly List<CodeLanguage?> shown = [];
    private IReadOnlyList<CodeLanguage> languages;
    private IDelayTimer resultTimer = new DelayTimer();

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
    // TRANSLATORS: The dialog's title. In this dialog a language is a programming language, such as C#.
    ) : base(parent, _("Change Language")) {
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(announcer);

        this.languages = languages;
        this.announcer = announcer;
        this.remove = remove;
        Confirm = question => QuestionDialog.Ask(this, question);
        ShowError = message => MessageBox.Show(message, App.Name, MessageDialogStyle.Ok | MessageDialogStyle.IconError, this);

        // Each label first: a control takes its accessible name from the StaticText just before it.
        // TRANSLATORS: The field over the list: only the languages with this text in their names are listed.
        FilterLabel = new StaticText(this, _("&Filter:"));
        // What is typed is a language's name, such as C#, as the list shows it.
        Filter = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        ClipboardHandler.AttachToField(Filter);
        // TRANSLATORS: A programming language, such as C#.
        ListLabel = new StaticText(this, _("&Language:"));
        List = new ListBox(this, [], style: ListBoxStyle.Single);
        // TRANSLATORS: A programming language, such as C#.
        List.AccessibleName = _("Language");
        TextDirection.ReadLeftToRight(List);
        List.MinSize = FromDip(ListSize);
        List.ItemDoubleClicked += (_, _) => EndModal(StandardId.Ok);
        List.SelectionChanged += (_, e) => {
            e.Skip();
            ShowCanRemove();
        };
        // A button carries its own label.
        RemoveButton = new Button(this, _("&Remove"));
        RemoveButton.Click += (_, _) => RemoveChosen();
        ShowMatching(String.Empty, current);
        Filter.TextChanged += (_, _) => {
            ShowMatching(Filter.Value, Chosen?.Language);
            resultTimer.Start(ResultDelay);
        };
        Filter.KeyDown += OnFilterKeyDown;
        resultTimer.Elapsed += OnResultTimerElapsed;
        Disposed += (_, _) => resultTimer.Dispose();

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(FilterLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Filter, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(ListLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(List, new SizerFlags(1).Expand().Border(Direction.All, border));
        sizer.Add(RemoveButton, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Bottom, border));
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

    /// <summary>Remove: enabled while an imported language is selected.</summary>
    internal Button RemoveButton { get; }

    /// <summary>Asks whether to remove, saying whether the answer was yes; tests replace it, since it waits for the user.</summary>
    internal Func<Question, bool> Confirm { get; set; }

    /// <summary>Tells the user a language couldn't be removed; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// What says, once typing in the filter box pauses (<see cref="ResultDelay"/>), what it left
    /// listed: WxKit's timer, or one tests fire themselves. Setting it disposes the one before.
    /// </summary>
    internal IDelayTimer ResultTimer {
        get => resultTimer;
        set {
            ArgumentNullException.ThrowIfNull(value);
            resultTimer.Elapsed -= OnResultTimerElapsed;
            resultTimer.Dispose();
            resultTimer = value;
            resultTimer.Elapsed += OnResultTimerElapsed;
        }
    }

    /// <summary>The languages listed, in order, null for Plain Text.</summary>
    internal IReadOnlyList<CodeLanguage?> Shown => shown;

    /// <summary>The language selected, or null when none is, such as when nothing matches the filter.</summary>
    public LanguageChoice? Chosen =>
        List.SelectedIndex is var index and >= 0 && index < shown.Count ? new LanguageChoice(shown[index]) : null;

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

    /// <summary>Says that the filter left no language to choose.</summary>
    private void AnnounceNothingMatches() =>
        announcer.Announce(_("No language matches the filter."), AnnouncementPriority.High);

    /// <summary>
    /// Typing in the filter box paused: says how many languages are listed and which is selected, or
    /// that none matches, queued behind the screen reader's echo of what was typed.
    /// </summary>
    private void OnResultTimerElapsed(object? sender, EventArgs e) {
        if (IsDisposed) {
            return;
        }

        var message = Chosen is { } chosen
            // TRANSLATORS: {0} is how many programming languages the filter leaves in the list, {1} the name of the
            // selected one.
            ? _n("{0} language. {1} selected.", "{0} languages. {1} selected.", shown.Count, shown.Count, NameOf(chosen.Language))
            : _("No language matches the filter.");
        announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>
    /// Up and Down in the filter box move the list's selection, which is said, as the focus stays in
    /// the filter box; any other key goes on.
    /// </summary>
    private void OnFilterKeyDown(object? sender, KeyEventArgs e) {
        var step = e.Modifiers == KeyModifiers.None
            ? e.KeyCode switch {
                KeyCode.Up or KeyCode.NumpadUp => -1,
                KeyCode.Down or KeyCode.NumpadDown => 1,
                _ => 0,
            }
            : 0;
        if (step == 0 || shown.Count == 0) {
            e.Skip();
            return;
        }

        var index = Math.Clamp(List.SelectedIndex + step, 0, shown.Count - 1);
        if (index != List.SelectedIndex) {
            List.SelectedIndex = index;
            List.EnsureVisible(index);
            ShowCanRemove();
        }

        resultTimer.Stop();
        announcer.Announce(NameOf(shown[index]), AnnouncementPriority.High);
    }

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
        ShowMatching(Filter.Value, left.FirstOrDefault(other => other.Id == language.Id));
        if (hadFocus && !RemoveButton.IsEnabled) {
            List.SetFocus();
        }

        // TRANSLATORS: {0} is a programming language, or several with commas between them.
        announcer.Announce(_("Removed {0}.", names), AnnouncementPriority.Medium);
    }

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
        if (shown.Count > 0) {
            var index = shown.IndexOf(selected);
            List.SelectedIndex = index >= 0 ? index : 0;
            List.EnsureVisible(List.SelectedIndex);
        }

        // Setting the selection raises no SelectionChanged.
        ShowCanRemove();
    }
}
