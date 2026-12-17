using AwesomeAssertions;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>The encoding dialog: what it lists, what it selects, its names for screen readers, and Escape.</summary>
public sealed class EncodingDialogTests {
    /// <summary>MSAA's role of a list (<c>ROLE_SYSTEM_LIST</c>, <c>oleacc.h</c>).</summary>
    private const int RoleList = 0x21;

    /// <summary>Shows the dialog over a frame, without waiting, runs <paramref name="body"/>, and destroys both.</summary>
    /// <remarks>
    /// The frame is shown, so destroying the dialog hides it at once: wxWidgets doesn't hide the last
    /// window shown, which would stay on screen until the next idle time.
    /// </remarks>
    private static Task WithDialog(TextFileFormat current, bool withByteOrderMarks, Action<EncodingDialog> body) =>
        Gui.Run(() => {
            Frame frame = new(null, nameof(EncodingDialogTests));
            try {
                frame.ShowWithoutActivating();
                var choices = EncodingDialog.ChoicesFor(withByteOrderMarks);
                using EncodingDialog dialog = new(frame, "Reopen with Encoding", choices, EncodingDialog.ChoiceOf(choices, current));
                dialog.ShowWithoutActivating();
                body(dialog);
            } finally {
                frame.Destroy();
            }
        });

    [Fact]
    public Task ListsUtf8FirstThenTheOtherUnicodeEncodingsThenTheLegacyOnes() => Gui.Run(() => {
        var choices = EncodingDialog.ChoicesFor(withByteOrderMarks: true);

        choices.Take(4).Select(choice => choice.Name)
            .Should().Equal("UTF-8", "UTF-8 with BOM", "UTF-16 LE", "UTF-16 BE");
        choices[0].Should().Be(new EncodingChoice("UTF-8", 65001, false));
        choices[1].Should().Be(new EncodingChoice("UTF-8 with BOM", 65001, true));
        choices.Should().Contain(new EncodingChoice("Windows-1251, Cyrillic", 1251, false));
        choices.Should().Contain(choice => choice.Name == "KOI8-R, Russian");
        choices.Select(choice => choice.Name).Should().OnlyHaveUniqueItems();
        choices.Select(choice => (choice.CodePage, choice.HasByteOrderMark)).Should().OnlyHaveUniqueItems();
        EncodingDialog.ChoicesFor(withByteOrderMarks: false).Select(choice => choice.Name)
            .Should().NotContain("UTF-8 with BOM", "reading finds the byte order mark on its own");
    });

    [Fact]
    public Task FindsTheChoiceOfAFormat() => Gui.Run(() => {
        var withMarks = EncodingDialog.ChoicesFor(withByteOrderMarks: true);
        var withoutMarks = EncodingDialog.ChoicesFor(withByteOrderMarks: false);

        EncodingDialog.ChoiceOf(withMarks, new TextFileFormat(65001, true, LineEnding.Lf))!.Name.Should().Be("UTF-8 with BOM");
        EncodingDialog.ChoiceOf(withMarks, new TextFileFormat(65001, false, LineEnding.Lf))!.Name.Should().Be("UTF-8");
        EncodingDialog.ChoiceOf(withoutMarks, new TextFileFormat(65001, true, LineEnding.Lf))!.Name.Should().Be("UTF-8");
        EncodingDialog.ChoiceOf(withMarks, new TextFileFormat(1200, false, LineEnding.Lf))!.Name.Should().Be("UTF-16 LE");
        EncodingDialog.ChoiceOf(withMarks, new TextFileFormat(1251, false, LineEnding.Lf))!.CodePage.Should().Be(1251);
        EncodingDialog.ChoiceOf(withMarks, new TextFileFormat(37, false, LineEnding.Lf)).Should().BeNull();
    });

    [Fact]
    public Task SelectsTheDocumentsEncodingInALabeledList() => WithDialog(
        new TextFileFormat(1251, false, LineEnding.CrLf),
        withByteOrderMarks: false,
        dialog => {
            dialog.Chosen!.CodePage.Should().Be(1251);
            dialog.List.Strings[0].Should().Be("UTF-8");

            AccessibilityInfo.Of(dialog).Name.Should().Be("Reopen with Encoding");
            var info = AccessibilityInfo.Of(dialog.List);
            info.Name.Should().Be("Encoding", info.ToString());
            info.Role.Should().Be(AccessibleRole.List, info.ToString());
            var msaa = MsaaReader.Read(dialog.List.NativeHandle, ObjectId.Client);
            msaa.Name.Should().Be("Encoding");
            msaa.Role.Should().Be(RoleList);
        }
    );

    [Fact]
    public Task SelectsTheFirstWhenTheDocumentsEncodingIsNotListed() => WithDialog(
        new TextFileFormat(37, false, LineEnding.Lf),
        withByteOrderMarks: true,
        dialog => dialog.Chosen!.Name.Should().Be("UTF-8")
    );

    [Fact]
    public Task EscapeCancels() => Gui.Run(async () => {
        Frame frame = new(null, nameof(EncodingDialogTests));
        try {
            frame.ShowWithoutActivating();
            var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5), "Save with Encoding", null);

            var chosen = EncodingDialog.Ask(frame, "Save with Encoding", true, new TextFileFormat(65001, false, LineEnding.Lf));

            (await escape).Should().BeTrue("the dialog was shown");
            chosen.Should().BeNull();
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task EnterChoosesTheEncodingSelected() => Gui.Run(async () => {
        Frame frame = new(null, nameof(EncodingDialogTests));
        try {
            frame.ShowWithoutActivating();
            var enter = DialogCloser.PressWhenShown(KeyPresser.Return, TimeSpan.FromSeconds(5), "Save with Encoding", null);

            var chosen = EncodingDialog.Ask(frame, "Save with Encoding", true, new TextFileFormat(1200, true, LineEnding.Lf));

            (await enter).Should().BeTrue("the dialog was shown");
            chosen!.Name.Should().Be("UTF-16 LE");
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task RefusesNoChoices() => Gui.Run(() => {
        Frame frame = new(null, nameof(EncodingDialogTests));
        try {
            var create = () => new EncodingDialog(frame, "Save with Encoding", [], null);

            create.Should().Throw<ArgumentException>();
        } finally {
            frame.Destroy();
        }
    });
}
