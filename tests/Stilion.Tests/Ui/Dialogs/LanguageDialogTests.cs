using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// Change Language: what it lists and selects, the filter, its names for screen readers, OK, Enter
/// and Escape, and removing an imported language.
/// </summary>
public sealed class LanguageDialogTests {
    /// <summary>The dialog's title, which <see cref="DialogCloser"/> finds it by.</summary>
    private const string Title = "Change Language";

    private static readonly GrammarCatalog Catalog = new();
    private static readonly CodeLanguage Kotlin = Catalog.FindLanguageById("kotlin")!;

    /// <summary>A language as if imported, with another of the same extension.</summary>
    private static readonly CodeLanguage Punk = new("punk", "Punk", "source.punk", Path.Combine(Path.GetTempPath(), "oire.punk"));

    private static readonly CodeLanguage PunkLyrics = new("lyrics", "Punk Lyrics", "text.lyrics", Punk.ImportFolder);

    /// <summary>The catalog's languages, with <see cref="Punk"/> and <see cref="PunkLyrics"/>.</summary>
    private static readonly IReadOnlyList<CodeLanguage> WithImported = [.. Catalog.Languages, Punk, PunkLyrics];

    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Shows the dialog over a frame, without waiting, with <paramref name="current"/> selected, runs
    /// <paramref name="body"/>, and destroys both.
    /// </summary>
    /// <remarks>
    /// The frame is shown, so destroying the dialog hides it at once: wxWidgets doesn't hide the last
    /// window shown, which would stay on screen until the next idle time.
    /// </remarks>
    private static Task WithDialog(CodeLanguage? current, Action<LanguageDialog, CapturingAnnouncer> body) =>
        Gui.Run(() => {
            Frame frame = new(null, nameof(LanguageDialogTests));
            try {
                frame.ShowWithoutActivating();
                CapturingAnnouncer announcer = new();
                using LanguageDialog dialog = new(frame, Catalog.Languages, current, announcer);
                dialog.ShowWithoutActivating();
                body(dialog, announcer);
            } finally {
                frame.Destroy();
            }
        });

    /// <summary>
    /// Shows the dialog over a frame, as <see cref="WithDialog"/> does, listing <see cref="WithImported"/>,
    /// with <paramref name="remove"/> removing.
    /// </summary>
    private static Task WithImportedDialog(
        Func<CodeLanguage, IReadOnlyList<CodeLanguage>>? remove,
        Action<LanguageDialog, CapturingAnnouncer> body
    ) => Gui.Run(() => {
        Frame frame = new(null, nameof(LanguageDialogTests));
        try {
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            using LanguageDialog dialog = new(frame, WithImported, null, announcer, remove);
            dialog.ShowWithoutActivating();
            body(dialog, announcer);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>Clicks Remove as the button does (<see cref="ButtonClicker"/>).</summary>
    private static void ClickRemove(LanguageDialog dialog) => ButtonClicker.Click(dialog, dialog.RemoveButton);

    /// <summary>Clicks OK as the button does (<see cref="ButtonClicker"/>).</summary>
    private static void ClickOk(LanguageDialog dialog) => ButtonClicker.Click(dialog, dialog.OkButton);

    [Fact]
    public Task ListsPlainTextFirstThenEveryLanguageByName() => WithDialog(null, (dialog, _) => {
        dialog.Shown.Should().HaveCount(Catalog.Languages.Count + 1);
        dialog.Shown[0].Should().BeNull("Plain Text comes first");
        dialog.Shown.Skip(1).Should().Equal(Catalog.Languages);
        dialog.List.Items[0].Should().Be("Plain Text");
        dialog.List.Items.Skip(1).Should().Equal(Catalog.Languages.Select(language => language.Name));
        dialog.Chosen.Should().Be(new LanguageChoice(null), "the document is plain text");
    });

    [Fact]
    public Task SelectsTheDocumentsLanguage() => WithDialog(Kotlin, (dialog, _) => {
        dialog.Chosen.Should().Be(new LanguageChoice(Kotlin));
        dialog.List.SelectedItem.Should().Be("Kotlin");
    });

    [Fact]
    public Task NamesItsControlsAfterTheirLabels() => WithDialog(null, (dialog, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be(Title);
        dialog.FilterLabel.Label.Should().Be("&Filter:");
        dialog.ListLabel.Label.Should().Be("&Language:");

        var filter = AccessibilityInfo.Of(dialog.Filter);
        filter.Name.Should().Be("Filter:", filter.ToString());
        filter.Role.Should().Be(AccessibleRole.Text, filter.ToString());
        var filterMsaa = MsaaReader.Read(dialog.Filter.NativeHandle, ObjectId.Client);
        filterMsaa.Name.Should().Be("Filter:");
        filterMsaa.Role.Should().Be(MsaaReader.RoleText);

        var list = AccessibilityInfo.Of(dialog.List);
        list.Name.Should().Be("Language", list.ToString());
        list.Role.Should().Be(AccessibleRole.List, list.ToString());
        var listMsaa = MsaaReader.Read(dialog.List.NativeHandle, ObjectId.Client);
        listMsaa.Name.Should().Be("Language");
        listMsaa.Role.Should().Be(MsaaReader.RoleList);

        var ok = MsaaReader.Read(dialog.OkButton.NativeHandle, ObjectId.Client);
        ok.Role.Should().Be(MsaaReader.RolePushButton);
        ok.Name.Should().Be("OK");
        var cancel = (Button)dialog.FindWindow(StandardId.Cancel)!;
        MsaaReader.Read(cancel.NativeHandle, ObjectId.Client).Name.Should().Be("Cancel");
        var remove = MsaaReader.Read(dialog.RemoveButton.NativeHandle, ObjectId.Client);
        remove.Role.Should().Be(MsaaReader.RolePushButton);
        remove.Name.Should().Be("Remove");
        AccessibilityInfo.Of(dialog.RemoveButton).IsEnabled.Should().BeFalse("Plain Text is selected, which isn't imported");
    });

    [Fact]
    public Task MarksImportedLanguagesAndEnablesRemoveForThemAlone() => WithImportedDialog(_ => [], (dialog, _) => {
        dialog.List.Items.Should().Contain("Punk (imported)").And.Contain("Kotlin");
        dialog.RemoveButton.IsEnabled.Should().BeFalse("Plain Text is selected");

        dialog.Filter.Value = "punk";

        dialog.Chosen.Should().Be(new LanguageChoice(Punk));
        dialog.RemoveButton.IsEnabled.Should().BeTrue();

        dialog.Filter.Value = "kotlin";

        dialog.RemoveButton.IsEnabled.Should().BeFalse("Kotlin is bundled");
    });

    [Fact]
    public Task RemoveStaysDisabledWhenNothingCanRemove() => WithImportedDialog(null, (dialog, _) => {
        dialog.Filter.Value = "punk";

        dialog.Chosen.Should().Be(new LanguageChoice(Punk));
        dialog.RemoveButton.IsEnabled.Should().BeFalse();
    });

    [Fact]
    public Task RemoveAsksThenRemovesTheExtensionsLanguagesAndSaysSo() {
        List<CodeLanguage> removed = [];
        return WithImportedDialog(
            language => {
                removed.Add(language);
                return Catalog.Languages;
            },
            (dialog, announcer) => {
                List<Question> questions = [];
                dialog.Confirm = question => {
                    questions.Add(question);
                    return true;
                };
                dialog.Filter.Value = "punk";
                dialog.List.SelectedIndex = dialog.Shown.ToList().IndexOf(Punk);

                ClickRemove(dialog);

                questions.Should().ContainSingle();
                questions[0].Text.Should().Be("Remove Punk, Punk Lyrics? Stilion will delete the imported files.");
                questions[0].Buttons.No.Should().Be("&Keep");
                questions[0].IsNoDefault.Should().BeTrue("removing loses the import");
                removed.Should().Equal(Punk);
                dialog.Shown.Should().NotContain(Punk).And.NotContain(PunkLyrics);
                dialog.RemoveButton.IsEnabled.Should().BeFalse();
                announcer.Messages.Should().Equal("Removed Punk, Punk Lyrics.");
                dialog.IsShown.Should().BeTrue("the dialog stays open to choose a language");
            }
        );
    }

    [Fact]
    public Task RemoveAnsweredNoRemovesNothing() {
        var removals = 0;
        return WithImportedDialog(
            _ => {
                removals++;
                return Catalog.Languages;
            },
            (dialog, announcer) => {
                var asked = 0;
                dialog.Confirm = _ => {
                    asked++;
                    return false;
                };
                dialog.Filter.Value = "punk";

                ClickRemove(dialog);

                asked.Should().Be(1);
                removals.Should().Be(0);
                dialog.Shown.Should().Contain(Punk);
                dialog.RemoveButton.IsEnabled.Should().BeTrue("Punk is still selected");
                announcer.Messages.Should().BeEmpty();
            }
        );
    }

    [Fact]
    public Task RemoveThatFailsSaysWhy() => WithImportedDialog(
        _ => throw new IOException("The folder is in use."),
        (dialog, announcer) => {
            List<string> errors = [];
            dialog.Confirm = _ => true;
            dialog.ShowError = errors.Add;
            dialog.Filter.Value = "punk lyrics";

            ClickRemove(dialog);

            errors.Should().Equal("Stilion couldn't remove Punk, Punk Lyrics. The log has the details.");
            dialog.Shown.Should().Contain(PunkLyrics);
            announcer.Messages.Should().BeEmpty();
        }
    );

    [Fact]
    public Task TheFilterKeepsTheLanguagesWhoseNameOrIdHoldsItAndSelectsTheFirst() => WithDialog(null, (dialog, _) => {
        dialog.Filter.Value = "KOT";

        dialog.Shown.Should().Equal(Kotlin);
        dialog.Chosen.Should().Be(new LanguageChoice(Kotlin));

        // C#'s id.
        dialog.Filter.Value = "csharp";

        dialog.Shown.Should().Equal(Catalog.FindLanguageById("csharp"));

        dialog.Filter.Value = "plain";

        dialog.Shown.Should().Equal([null]);
        dialog.Chosen.Should().Be(new LanguageChoice(null));

        dialog.Filter.Value = " ";

        dialog.Shown.Should().HaveCount(Catalog.Languages.Count + 1, "a blank filter keeps every language");
    });

    [Fact]
    public Task TheFilterKeepsTheSelectionWhileItIsListed() => WithDialog(null, (dialog, _) => {
        dialog.Filter.Value = "script";
        // Not the first TypeScript, which the filter would select anyway.
        var typeScriptReact = Catalog.FindLanguageById("typescriptreact")!;
        dialog.List.SelectedIndex = dialog.Shown.ToList().IndexOf(typeScriptReact);

        dialog.Filter.Value = "types";

        dialog.Shown.Should().HaveCount(2);
        dialog.Chosen.Should().Be(new LanguageChoice(typeScriptReact));
    });

    [Fact]
    public Task SaysWhatTheFilterLeftOnceTypingPauses() => WithDialog(null, (dialog, announcer) => {
        ManualDelayTimer timer = new();
        dialog.ResultTimer = timer;

        dialog.Filter.Value = "script";
        announcer.Messages.Should().BeEmpty("nothing is said while typing goes on");
        timer.Fire().Should().BeTrue("the filter changing starts the wait");
        dialog.Shown.Count.Should().BeGreaterThan(1);
        announcer.Messages.Should().Equal($"{dialog.Shown.Count} languages. {LanguageDialog.NameOf(dialog.Chosen!.Language)} selected.");

        announcer.Clear();
        dialog.Filter.Value = "no such language";
        timer.Fire().Should().BeTrue();
        announcer.Messages.Should().Equal("No language matches the filter.");
    });

    [Fact]
    public Task SaysOneLanguageInTheSingular() => WithDialog(null, (dialog, announcer) => {
        ManualDelayTimer timer = new();
        dialog.ResultTimer = timer;

        dialog.Filter.Value = "KOT";
        timer.Fire().Should().BeTrue();

        dialog.Shown.Should().ContainSingle();
        announcer.Messages.Should().Equal("1 language. Kotlin selected.");
    });

    [Fact]
    public Task DownInTheFilterGoesToTheSelectedLanguage() => WithDialog(Kotlin, (dialog, announcer) => {
        dialog.ResultTimer = new ManualDelayTimer();
        dialog.Filter.SetFocus();

        KeyPresser.PressKey(dialog.Filter.NativeHandle, KeyPresser.DownArrow);

        dialog.List.HasFocus.Should().BeTrue();
        dialog.Chosen.Should().Be(new LanguageChoice(Kotlin), "the document's language is read first");
        KeyPresser.PressKey(dialog.List.NativeHandle, KeyPresser.DownArrow);
        dialog.Chosen!.Language.Should().Be(Catalog.Languages[Catalog.Languages.ToList().IndexOf(Kotlin) + 1]);
        announcer.Messages.Should().BeEmpty("the screen reader reads the list by itself");
    });

    [Fact]
    public Task TypingInTheListGoesBackToTheFilter() => WithDialog(null, (dialog, _) => {
        dialog.ResultTimer = new ManualDelayTimer();
        dialog.Filter.Value = "ko";
        dialog.List.SetFocus();

        KeyPresser.PressKey(dialog.List.NativeHandle, 'T', 't');

        dialog.Filter.HasFocus.Should().BeTrue();
        dialog.Filter.Value.Should().Be("kot");
        dialog.Shown.Should().Equal(Kotlin);
        dialog.Chosen.Should().Be(new LanguageChoice(Kotlin));
    });

    [Fact]
    public Task OkWithNothingListedSaysSoAndStaysOpen() => WithDialog(null, (dialog, announcer) => {
        dialog.Filter.Value = "no such language";
        dialog.Shown.Should().BeEmpty();
        dialog.Chosen.Should().BeNull();

        ClickOk(dialog);

        dialog.IsShown.Should().BeTrue("there's nothing to choose");
        announcer.Messages.Should().Equal("No language matches the filter.");

        dialog.Filter.Value = "zig";
        ClickOk(dialog);

        dialog.IsShown.Should().BeFalse("OK closes it");
        dialog.Chosen.Should().Be(new LanguageChoice(Catalog.FindLanguageById("zig")));
    });

    [Theory]
    [InlineData(null, true)]
    [InlineData("Plain Text", true)]
    [InlineData("plain", true)]
    [InlineData("kotlin", false)]
    public void MatchesPlainTextByItsName(string? filter, bool matches) =>
        LanguageDialog.Matches(null, filter ?? String.Empty).Should().Be(matches);

    [Fact]
    public void RejectsANullFilter() {
        var match = () => LanguageDialog.Matches(Kotlin, null!);

        match.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public Task EscapeCancels() => Gui.Run(async () => {
        Frame frame = new(null, nameof(LanguageDialogTests));
        try {
            frame.ShowWithoutActivating();
            var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, Title, null);

            var chosen = LanguageDialog.Ask(frame, Catalog, Kotlin, new CapturingAnnouncer());

            (await escape).Should().BeTrue("the dialog was shown");
            chosen.Should().BeNull();
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task EnterChoosesTheLanguageSelected() => Gui.Run(async () => {
        Frame frame = new(null, nameof(LanguageDialogTests));
        try {
            frame.ShowWithoutActivating();
            var enter = DialogCloser.PressWhenShown(KeyPresser.Return, DialogTimeout, Title, null);

            var chosen = LanguageDialog.Ask(frame, Catalog, Kotlin, new CapturingAnnouncer());

            (await enter).Should().BeTrue("the dialog was shown");
            chosen.Should().Be(new LanguageChoice(Kotlin));
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task RefusesNullArguments() => Gui.Run(() => {
        Frame frame = new(null, nameof(LanguageDialogTests));
        try {
            var noLanguages = () => new LanguageDialog(frame, null!, null, new CapturingAnnouncer());
            var noAnnouncer = () => new LanguageDialog(frame, Catalog.Languages, null, null!);
            var noCatalog = () => LanguageDialog.Ask(frame, null!, null, new CapturingAnnouncer());

            noLanguages.Should().Throw<ArgumentNullException>();
            noAnnouncer.Should().Throw<ArgumentNullException>();
            noCatalog.Should().Throw<ArgumentNullException>();
        } finally {
            frame.Destroy();
        }
    });
}
