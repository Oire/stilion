using AwesomeAssertions;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Utils.Constants;
using WxKit;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>
/// The explorer's New File and New Folder dialog: its labeled field with a name filled in and
/// selected, a name refused with the reason beside the field and announced, OK, Enter and Escape.
/// </summary>
public sealed class NameDialogTests {
    /// <summary>The dialog's title, which <see cref="DialogCloser"/> finds it by.</summary>
    private const string Title = "New File";

    /// <summary>The size the frame the dialog is shown over is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Refuses "taken.txt", as a folder holding it would, and takes any other name.</summary>
    private static string? Check(string name) =>
        name == "taken.txt" ? "There's already an item named taken.txt in src. Choose another name." : null;

    /// <summary>
    /// Shows the dialog over a frame, without waiting, with "New file.txt" filled in, runs
    /// <paramref name="body"/> with it and what it announced, and destroys both.
    /// </summary>
    private static Task WithDialog(Action<NameDialog, CapturingAnnouncer> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(NameDialogTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            using NameDialog dialog = new(frame, Title, "New file.txt", announcer, Check);
            dialog.ShowWithoutActivating();
            body(dialog, announcer);
        } finally {
            frame.Destroy();
        }
    });

    /// <summary>Shows the dialog modally over a frame, presses <paramref name="key"/> in it, and gives what it answered.</summary>
    private static Task<string?> AskPressing(int key) => Gui.Run(async () => {
        Frame frame = new(null, nameof(NameDialogTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            frame.ShowWithoutActivating();
            var press = DialogCloser.PressWhenShown(key, DialogTimeout, Title, null);

            var name = NameDialog.Ask(frame, Title, "New file.txt", new CapturingAnnouncer(), Check);

            (await press).Should().BeTrue("the dialog was shown, and the key closed it");
            return name;
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task NamesItsFieldAfterTheLabelBeforeIt() => WithDialog((dialog, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be(Title);
        dialog.FieldLabel.Label.Should().Be("&Name:");

        var field = AccessibilityInfo.Of(dialog.Field);
        field.Name.Should().Be("Name:", field.ToString());
        field.Role.Should().Be(AccessibleRole.Text, field.ToString());
        var msaa = MsaaReader.Read(dialog.Field.NativeHandle, ObjectId.Client);
        msaa.Role.Should().Be(MsaaReader.RoleText);
        msaa.Value.Should().Be("New file.txt");
    });

    [Fact]
    public Task FillsInTheNameSelected() => WithDialog((dialog, _) => {
        dialog.Field.Value.Should().Be("New file.txt");
        dialog.Field.SelectionStart.Should().Be(0);
        dialog.Field.SelectionLength.Should().Be("New file.txt".Length, "typing replaces it");
        dialog.Problem.Label.Should().BeEmpty();
    });

    [Fact]
    public Task TakesANameNothingIsWrongWith() => WithDialog((dialog, announcer) => {
        dialog.Field.Value = "main.cs";

        dialog.TryAccept().Should().BeTrue();

        dialog.AcceptedName.Should().Be("main.cs");
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task RefusesANameSayingWhyBesideTheFieldAndAloud() => WithDialog((dialog, announcer) => {
        dialog.Field.Value = "taken.txt";

        dialog.TryAccept().Should().BeFalse();

        const string Problem = "There's already an item named taken.txt in src. Choose another name.";
        dialog.Problem.Label.Replace("\n", " ", StringComparison.Ordinal).Should().Be(Problem);
        announcer.Messages.Should().Equal(Problem);
        dialog.AcceptedName.Should().BeNull();
        dialog.Field.Value.Should().Be("taken.txt", "the name typed stays");

        dialog.Field.Value = "free.txt";
        dialog.Problem.Label.Should().BeEmpty("typing clears the problem");
    });

    [Fact]
    public async Task EnterTakesTheNameFilledIn() => (await AskPressing(KeyPresser.Return)).Should().Be("New file.txt");

    [Fact]
    public async Task EscapeCancels() => (await AskPressing(KeyPresser.Escape)).Should().BeNull();
}
