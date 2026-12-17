using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>
/// Change Language: what it lists and selects, the filter, its names for screen readers, OK, Enter
/// and Escape.
/// </summary>
public sealed class LanguageDialogTests {
    /// <summary>MSAA's role of a list (<c>ROLE_SYSTEM_LIST</c>, <c>oleacc.h</c>).</summary>
    private const int RoleList = 0x21;

    /// <summary>MSAA's role of a push button (<c>ROLE_SYSTEM_PUSHBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RolePushButton = 0x2B;

    /// <summary><c>WM_COMMAND</c> (<c>WinUser.h</c>): a button's click, its window in <c>lParam</c>.</summary>
    private const int WmCommand = 0x0111;

    /// <summary>The dialog's title, which <see cref="DialogCloser"/> finds it by.</summary>
    private const string Title = "Change Language";

    private static readonly GrammarCatalog Catalog = new();
    private static readonly CodeLanguage Kotlin = Catalog.FindLanguageById("kotlin")!;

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

    /// <summary>Clicks OK as the button does: <c>WM_COMMAND</c> to the dialog, from the button.</summary>
    private static void ClickOk(LanguageDialog dialog) =>
        TomNativeMethods.SendMessage(dialog.NativeHandle, WmCommand, StandardId.Ok, dialog.OkButton.NativeHandle);

    [Fact]
    public Task ListsPlainTextFirstThenEveryLanguageByName() => WithDialog(null, (dialog, _) => {
        dialog.Shown.Should().HaveCount(Catalog.Languages.Count + 1);
        dialog.Shown[0].Should().BeNull("Plain Text comes first");
        dialog.Shown.Skip(1).Should().Equal(Catalog.Languages);
        dialog.List.Strings[0].Should().Be("Plain Text");
        dialog.List.Strings.Skip(1).Should().Equal(Catalog.Languages.Select(language => language.Name));
        dialog.Chosen.Should().Be(new LanguageChoice(null), "the document is plain text");
    });

    [Fact]
    public Task SelectsTheDocumentsLanguage() => WithDialog(Kotlin, (dialog, _) => {
        dialog.Chosen.Should().Be(new LanguageChoice(Kotlin));
        dialog.List.StringSelection.Should().Be("Kotlin");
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
        listMsaa.Role.Should().Be(RoleList);

        var ok = MsaaReader.Read(dialog.OkButton.NativeHandle, ObjectId.Client);
        ok.Role.Should().Be(RolePushButton);
        ok.Name.Should().Be("OK");
        var cancel = (Button)dialog.FindWindow(StandardId.Cancel)!;
        MsaaReader.Read(cancel.NativeHandle, ObjectId.Client).Name.Should().Be("Cancel");
    });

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
        dialog.List.Selection = dialog.Shown.ToList().IndexOf(typeScriptReact);

        dialog.Filter.Value = "types";

        dialog.Shown.Should().HaveCount(2);
        dialog.Chosen.Should().Be(new LanguageChoice(typeScriptReact));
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
