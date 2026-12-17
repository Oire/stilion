using AwesomeAssertions;
using Oire.Punctum.Engine.Text;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>
/// The Find dialog alone: its names for screen readers in Find and Replace mode, its buttons and keys,
/// and closing it. What it finds is <see cref="FindReplaceControllerTests"/>'.
/// </summary>
public sealed class FindDialogTests {
    /// <summary><c>WM_COMMAND</c> (<c>WinUser.h</c>): a button's click, its window in <c>lParam</c>.</summary>
    private const int WmCommand = 0x0111;

    /// <summary>MSAA's role of a push button (<c>ROLE_SYSTEM_PUSHBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RolePushButton = 0x2B;

    /// <summary>MSAA's role of a check box (<c>ROLE_SYSTEM_CHECKBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RoleCheckButton = 0x2C;

    /// <summary>The size the frame is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// Shows the dialog over a frame shown first, runs <paramref name="body"/> with it and the names
    /// of the events it raised, and destroys both.
    /// </summary>
    /// <remarks>
    /// The frame is shown first, so destroying the dialog hides it at once: wxWidgets doesn't hide the
    /// last window shown, which would stay on screen until the next idle time.
    /// </remarks>
    private static Task WithDialog(Func<FindDialog, List<string>, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(FindDialogTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            frame.ShowWithoutActivating();
            FindDialog dialog = new(frame);
            List<string> raised = [];
            dialog.FindNextRequested += (_, _) => raised.Add("next");
            dialog.FindPreviousRequested += (_, _) => raised.Add("previous");
            dialog.ReplaceRequested += (_, _) => raised.Add("replace");
            dialog.ReplaceAllRequested += (_, _) => raised.Add("all");
            dialog.Closed += (_, _) => raised.Add("closed");
            dialog.ShowWithoutActivating();
            dialog.FindField.SetFocus();
            await body(dialog, raised);
        } finally {
            frame.Destroy();
        }
    });

    private static Task WithDialog(Action<FindDialog, List<string>> body) => WithDialog((dialog, raised) => {
        body(dialog, raised);
        return Task.CompletedTask;
    });

    /// <summary>Clicks <paramref name="button"/>, as Windows tells its dialog of a click.</summary>
    private static void Click(FindDialog dialog, Button button) =>
        // The id in the low word, BN_CLICKED (0) in the high word; wxWidgets' own ids are negative.
        TomNativeMethods.SendMessage(dialog.NativeHandle, WmCommand, (ushort)button.Id, button.NativeHandle);

    /// <summary>Checks a field's name and role, from WxKit and from MSAA.</summary>
    private static void ShouldBeField(TextCtrl field, string name) {
        var info = AccessibilityInfo.Of(field);
        info.Name.Should().Be(name, info.ToString());
        info.Role.Should().Be(AccessibleRole.Text, info.ToString());
        var msaa = MsaaReader.Read(field.NativeHandle, ObjectId.Client);
        msaa.Name.Should().Be(name);
        msaa.Role.Should().Be(MsaaReader.RoleText);
    }

    /// <summary>Checks a control's MSAA name and role.</summary>
    private static void ShouldBe(Window control, int role, string name) {
        var msaa = MsaaReader.Read(control.NativeHandle, ObjectId.Client);
        msaa.Role.Should().Be(role, name);
        msaa.Name.Should().Be(name);
    }

    [Fact]
    public Task NamesItsControlsInFindMode() => WithDialog((dialog, _) => {
        dialog.IsReplaceMode.Should().BeFalse();
        AccessibilityInfo.Of(dialog).Name.Should().Be("Find");
        dialog.FindLabel.Label.Should().Be("Fi&nd what:");
        ShouldBeField(dialog.FindField, "Find what:");
        ShouldBe(dialog.MatchCaseBox, RoleCheckButton, "Match case");
        ShouldBe(dialog.WholeWordBox, RoleCheckButton, "Whole word");
        ShouldBe(dialog.RegularExpressionBox, RoleCheckButton, "Regular expression");
        AccessibilityInfo.Of(dialog.MatchCaseBox).Role.Should().Be(AccessibleRole.CheckButton);
        AccessibilityInfo.Of(dialog.MatchCaseBox).IsChecked.Should().BeFalse();
        ShouldBe(dialog.FindNextButton, RolePushButton, "Find Next");
        ShouldBe(dialog.FindPreviousButton, RolePushButton, "Find Previous");
        ShouldBe(dialog.CloseButton, RolePushButton, "Close");
        dialog.DefaultItem.Should().BeSameAs(dialog.FindNextButton, "Enter in a field finds");

        dialog.ReplaceLabel.IsShown.Should().BeFalse();
        dialog.ReplaceField.IsShown.Should().BeFalse();
        dialog.ReplaceButton.IsShown.Should().BeFalse();
        dialog.ReplaceAllButton.IsShown.Should().BeFalse();
        dialog.Message.Label.Should().BeEmpty();
    });

    [Fact]
    public Task NamesItsControlsInReplaceMode() => WithDialog((dialog, _) => {
        dialog.SetMode(isReplace: true);

        dialog.IsReplaceMode.Should().BeTrue();
        AccessibilityInfo.Of(dialog).Name.Should().Be("Replace");
        ShouldBeField(dialog.FindField, "Find what:");
        dialog.ReplaceLabel.Label.Should().Be("Re&place with:");
        ShouldBeField(dialog.ReplaceField, "Replace with:");
        ShouldBe(dialog.ReplaceButton, RolePushButton, "Replace");
        ShouldBe(dialog.ReplaceAllButton, RolePushButton, "Replace All");
        dialog.ReplaceField.IsShown.Should().BeTrue();
        dialog.ReplaceAllButton.IsShown.Should().BeTrue();

        dialog.SetMode(isReplace: false);
        AccessibilityInfo.Of(dialog).Name.Should().Be("Find");
        dialog.ReplaceField.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task GivesEveryControlItsOwnMnemonic() => WithDialog((dialog, _) => {
        dialog.SetMode(isReplace: true);
        Window[] labeled = [
            dialog.FindLabel, dialog.ReplaceLabel, dialog.MatchCaseBox, dialog.WholeWordBox,
            dialog.RegularExpressionBox, dialog.FindNextButton, dialog.FindPreviousButton,
            dialog.ReplaceButton, dialog.ReplaceAllButton,
        ];

        var mnemonics = labeled.Select(control => {
            var label = control.Label;
            var at = label.IndexOf('&', StringComparison.Ordinal);
            at.Should().BeGreaterThanOrEqualTo(0, $"{label} has a mnemonic");
            return Char.ToUpperInvariant(label[at + 1]);
        }).ToList();

        mnemonics.Should().OnlyHaveUniqueItems();
    });

    [Fact]
    public Task SaysItsOptions() => WithDialog((dialog, _) => {
        dialog.Options.Should().Be(new TextSearchOptions());

        dialog.MatchCaseBox.IsChecked = true;
        dialog.RegularExpressionBox.IsChecked = true;

        dialog.Options.Should().Be(new TextSearchOptions { MatchCase = true, IsRegularExpression = true });
        dialog.WholeWordBox.IsChecked = true;
        dialog.Options.WholeWord.Should().BeTrue();
        dialog.FindField.Value = "cat";
        dialog.ReplaceField.Value = "dog";
        dialog.Query.Should().Be("cat");
        dialog.Replacement.Should().Be("dog");
    });

    [Fact]
    public Task RaisesAnEventForEachButton() => WithDialog((dialog, raised) => {
        dialog.SetMode(isReplace: true);

        Click(dialog, dialog.FindNextButton);
        Click(dialog, dialog.FindPreviousButton);
        Click(dialog, dialog.ReplaceButton);
        Click(dialog, dialog.ReplaceAllButton);

        raised.Should().Equal("next", "previous", "replace", "all");
        dialog.IsShown.Should().BeTrue("none of them closes it");
    });

    [Fact]
    public Task FindsWithEnterInEitherField() => WithDialog(async (dialog, raised) => {
        await KeyPresser.Post(dialog.FindField.NativeHandle, KeyPresser.Return, () => raised.Count > 0);
        raised.Should().Equal("next");

        dialog.SetMode(isReplace: true);
        dialog.ReplaceField.SetFocus();
        await KeyPresser.Post(dialog.ReplaceField.NativeHandle, KeyPresser.Return, () => raised.Count > 1);
        raised.Should().Equal("next", "next");
        dialog.IsShown.Should().BeTrue();
    });

    [Fact]
    public Task FindsWithF3AndShiftF3() => WithDialog(async (dialog, raised) => {
        await KeyPresser.Post(dialog.FindField.NativeHandle, KeyPresser.F3, () => raised.Count > 0);
        await KeyPresser.PostWithShift(dialog.FindField.NativeHandle, KeyPresser.F3, () => raised.Count > 1);

        raised.Should().Equal("next", "previous");
    });

    [Fact]
    public Task SwitchesModesWithCtrlFAndCtrlH() => WithDialog(async (dialog, _) => {
        dialog.FindField.Value = "cat";

        await KeyPresser.PostWithControl(dialog.FindField.NativeHandle, KeyPresser.H, () => dialog.IsReplaceMode);

        dialog.ReplaceField.IsShown.Should().BeTrue();
        Window.FindFocus().Should().BeSameAs(dialog.ReplaceField);
        dialog.FindField.Value.Should().Be("cat", "Ctrl+H types nothing");

        await KeyPresser.PostWithControl(dialog.ReplaceField.NativeHandle, KeyPresser.F, () => !dialog.IsReplaceMode);

        Window.FindFocus().Should().BeSameAs(dialog.FindField);
        dialog.ReplaceField.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task EscapeHidesItAndKeepsWhatItHolds() => WithDialog(async (dialog, raised) => {
        dialog.FindField.Value = "cat";
        dialog.MatchCaseBox.IsChecked = true;

        await KeyPresser.Post(dialog.FindField.NativeHandle, KeyPresser.Escape, () => !dialog.IsShown);

        raised.Should().Equal("closed");
        dialog.IsDisposed.Should().BeFalse("it's kept for the next Find");
        dialog.FindField.Value.Should().Be("cat");
        dialog.MatchCaseBox.IsChecked.Should().BeTrue();
    });

    [Fact]
    public Task CloseAndTheTitleBarsCloseButtonHideIt() => WithDialog((dialog, raised) => {
        Click(dialog, dialog.CloseButton);

        dialog.IsShown.Should().BeFalse();
        raised.Should().Equal("closed");

        dialog.ShowWithoutActivating();
        dialog.Close().Should().BeFalse("closing is vetoed, and the dialog hidden");

        dialog.IsShown.Should().BeFalse();
        dialog.IsDisposed.Should().BeFalse();
        raised.Should().Equal("closed", "closed");
    });

    [Fact]
    public Task ShowsAMessageAfterTheFindFieldWithoutRenamingIt() => WithDialog((dialog, _) => {
        const string message = "The regular expression has a problem at character 2: a ( has no ) to close it.";

        dialog.ShowMessage(message);

        dialog.Message.Label.ReplaceLineEndings(" ").Should().Be(message);
        AccessibilityInfo.Of(dialog.Message).Name.ReplaceLineEndings(" ").Should().Be(message);
        ShouldBeField(dialog.FindField, "Find what:");

        dialog.SetMode(isReplace: true);
        ShouldBeField(dialog.ReplaceField, "Replace with:");
        dialog.ShowMessage(String.Empty);
        dialog.Message.Label.Should().BeEmpty();
    });
}
