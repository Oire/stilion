using System.Text.Json;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Services;
using Oire.Punctum.Services.Configuration;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Ui.Commands;
using Oire.Punctum.Ui.Dialogs;
using Oire.Punctum.Ui.SettingsPages;
using Oire.Punctum.Utils;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui.Dialogs;

/// <summary>
/// File, Settings: its pages and their fields' names for screen readers, the list of pages, Tab and
/// Ctrl+Tab, what each page shows and writes, OK, Apply, Cancel and Escape, a field that can't be
/// saved, and every open window following OK at once.
/// </summary>
/// <remarks>Its settings and themes are the test's own, under the temporary folder, never the user's.</remarks>
public sealed class SettingsDialogTests: IDisposable {
    /// <summary>MSAA's role of a list (<c>ROLE_SYSTEM_LIST</c>, <c>oleacc.h</c>).</summary>
    private const int RoleList = 0x21;

    /// <summary>MSAA's role of a list item (<c>ROLE_SYSTEM_LISTITEM</c>, <c>oleacc.h</c>).</summary>
    private const int RoleListItem = 0x22;

    /// <summary>MSAA's role of a push button (<c>ROLE_SYSTEM_PUSHBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RolePushButton = 0x2B;

    /// <summary>MSAA's role of a check box (<c>ROLE_SYSTEM_CHECKBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RoleCheckButton = 0x2C;

    /// <summary>MSAA's role of a radio button (<c>ROLE_SYSTEM_RADIOBUTTON</c>, <c>oleacc.h</c>).</summary>
    private const int RoleRadioButton = 0x2D;

    /// <summary>MSAA's role of a combo box (<c>ROLE_SYSTEM_COMBOBOX</c>, <c>oleacc.h</c>).</summary>
    private const int RoleComboBox = 0x2E;

    /// <summary><c>WM_COMMAND</c> (<c>WinUser.h</c>): a button's click, its window in <c>lParam</c>.</summary>
    private const int WmCommand = 0x0111;

    /// <summary><c>VK_NEXT</c> (<c>WinUser.h</c>): Page Down.</summary>
    private const int PageDown = 0x22;

    /// <summary><c>VK_PRIOR</c> (<c>WinUser.h</c>): Page Up.</summary>
    private const int PageUp = 0x21;

    /// <summary>How long a modal dialog is waited for before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The size the main windows are shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    private static readonly GrammarCatalog Grammars = new();

    /// <summary>The test's own folder, holding its settings, themes and a project to open.</summary>
    private readonly string root = Path.Combine(Path.GetTempPath(), "Punctum.Tests", nameof(SettingsDialogTests), Guid.NewGuid().ToString("N"));

    private readonly AppFolders folders;

    public SettingsDialogTests() {
        Directory.CreateDirectory(root);
        folders = new AppFolders(Path.Combine(root, "Roaming"), Path.Combine(root, "Local"));
    }

    public void Dispose() {
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Shows the dialog over a frame, without waiting, over settings of the test's own: the defaults
    /// with no file, or what <paramref name="start"/> makes of them, written to the file and loaded;
    /// runs <paramref name="body"/>, and destroys both.
    /// </summary>
    /// <remarks>
    /// The frame is shown, so destroying the dialog hides it at once: wxWidgets doesn't hide the last
    /// window shown, which would stay on screen until the next idle time.
    /// </remarks>
    private Task WithDialog(Func<SettingsDialog, Recorded, Task> body, Func<AppSettings, AppSettings>? start = null) =>
        Gui.Run(async () => {
            Frame frame = new(null, nameof(SettingsDialogTests));
            try {
                frame.ShowWithoutActivating();
                SettingsService settings = new(folders);
                if (start is not null) {
                    File.WriteAllText(settings.FilePath, Json(start(new AppSettings())));
                    settings.Load();
                }

                Recorded recorded = new(settings, new CapturingAnnouncer());
                settings.Changed += (_, e) => recorded.Changed.Add(e.Section);
                using SettingsDialog dialog = new(frame, settings, new ThemeCatalog(Grammars, folders.Themes), recorded.Announcer);
                dialog.ShowProblem = recorded.Problems.Add;
                dialog.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
                dialog.Editor.ChooseFont = _ => throw new InvalidOperationException("The font dialog isn't expected.");
                dialog.ShowWithoutActivating();
                await body(dialog, recorded);
            } finally {
                frame.Destroy();
            }
        });

    private Task WithDialog(Action<SettingsDialog, Recorded> body, Func<AppSettings, AppSettings>? start = null) =>
        WithDialog((dialog, recorded) => {
            body(dialog, recorded);
            return Task.CompletedTask;
        }, start);

    /// <summary>What a test's dialog did: the settings, what it announced, the problems it showed, the sections changed.</summary>
    private sealed record Recorded(SettingsService Settings, CapturingAnnouncer Announcer) {
        public List<string> Problems { get; } = [];

        public List<SettingsSection> Changed { get; } = [];

        public string SettingsFile => Settings.FilePath;
    }

    /// <summary>Clicks <paramref name="button"/>, as Windows tells its dialog of a click.</summary>
    private static void Click(Dialog dialog, Window button) =>
        // The id in the low word, BN_CLICKED (0) in the high word; wxWidgets' own ids are negative.
        TomNativeMethods.SendMessage(dialog.NativeHandle, WmCommand, (ushort)button.Id, button.NativeHandle);

    /// <summary><c>CBN_SELCHANGE</c> (<c>WinUser.h</c>): the user chose another item of a combo box.</summary>
    private const int CbnSelChange = 1;

    /// <summary><c>CBN_SELENDOK</c> (<c>WinUser.h</c>): the user's choice of an item stands.</summary>
    private const int CbnSelEndOk = 9;

    /// <summary><c>CB_SETCURSEL</c> (<c>WinUser.h</c>): selects an item of a combo box, telling nobody.</summary>
    private const int CbSetCurSel = 0x014E;

    /// <summary>
    /// Chooses item <paramref name="index"/> of <paramref name="choice"/>, as Windows does it and tells
    /// its dialog the user did. Not through <see cref="ControlWithItems.Selection"/>: wxWidgets takes
    /// the item it set for the one already chosen, and raises nothing for it.
    /// </summary>
    private static void Choose(Dialog dialog, Choice choice, int index) {
        TomNativeMethods.SendMessage(choice.NativeHandle, CbSetCurSel, index, 0);
        foreach (var notification in new[] { CbnSelChange, CbnSelEndOk }) {
            TomNativeMethods.SendMessage(dialog.NativeHandle, WmCommand, (notification << 16) | (ushort)choice.Id, choice.NativeHandle);
        }
    }

    /// <summary>Clicks Cancel.</summary>
    private static void ClickCancel(SettingsDialog dialog) => Click(dialog, dialog.FindWindow(StandardId.Cancel)!);

    /// <summary>Checks a control's MSAA name and role.</summary>
    private static void ShouldBe(Window control, int role, string name) {
        var msaa = MsaaReader.Read(control.NativeHandle, ObjectId.Client);
        msaa.Role.Should().Be(role, name);
        msaa.Name.Should().Be(name);
    }

    /// <summary>The settings as the file would hold them, to compare.</summary>
    private static string Json(AppSettings settings) => JsonSerializer.Serialize(settings, SettingsJsonContext.Readable.AppSettings);

    /// <summary>Whether the window that has the focus is <paramref name="window"/>.</summary>
    private static bool HasFocus(Window window) => Window.FindFocus()?.NativeHandle == window.NativeHandle;

    /// <summary>Changes a field on every page, without OK or Apply.</summary>
    private static void ChangeEveryPage(SettingsDialog dialog) {
        dialog.General.Order.Selection = 1;
        dialog.Editor.WordWrap.IsChecked = true;
        dialog.Editor.Limit.ChangeValue("12");
        dialog.Appearance.OneTheme.IsChecked = true;
        dialog.Files.ConfirmDelete.IsChecked = false;
    }

    [Fact]
    public Task ListsItsPagesInANamedListThatHasTheFocusFirst() => WithDialog((dialog, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be("Settings");
        dialog.PagesLabel.Label.Should().Be("&Pages:");
        Enumerable.Range(0, dialog.Pages.PageCount).Select(dialog.Pages.GetPageText)
            .Should().Equal("General", "Editor", "Appearance", "Files");
        dialog.Pages.Selection.Should().Be(0);

        ShouldBe(dialog.PageList, RoleList, "Pages");
        var selected = MsaaReader.ReadSelectedChild(dialog.PageList.NativeHandle, ObjectId.Client);
        selected.Should().NotBeNull();
        selected!.Role.Should().Be(RoleListItem);
        selected.Name.Should().Be("General");
        HasFocus(dialog.PageList).Should().BeTrue("the list of pages has the focus first");
    });

    [Fact]
    public Task TabGoesFromTheListIntoThePageChosen() => WithDialog(async (dialog, _) => {
        dialog.PageList.SetFocus();

        await KeyPresser.Post(dialog.PageList.NativeHandle, KeyPresser.Tab, () => HasFocus(dialog.General.Language));

        dialog.Pages.Selection = 1;
        dialog.PageList.SetFocus();
        await KeyPresser.Post(dialog.PageList.NativeHandle, KeyPresser.Tab, () => HasFocus(dialog.Editor.FontField));
        // The font is read in its field before the button that changes it.
        await KeyPresser.Post(dialog.Editor.FontField.NativeHandle, KeyPresser.Tab, () => HasFocus(dialog.Editor.FontButton));
    });

    [Fact]
    public Task CtrlTabAndCtrlPageDownChooseTheNextPageFromAnywhere() => WithDialog(async (dialog, _) => {
        dialog.General.Language.SetFocus();

        await KeyPresser.PostWithControl(dialog.General.Language.NativeHandle, KeyPresser.Tab, () => dialog.Pages.Selection == 1);
        HasFocus(dialog.PageList).Should().BeTrue("the list says the page's name");
        MsaaReader.ReadSelectedChild(dialog.PageList.NativeHandle, ObjectId.Client)!.Name.Should().Be("Editor");

        await KeyPresser.PostWithControl(dialog.PageList.NativeHandle, PageDown, () => dialog.Pages.Selection == 2);
        dialog.Pages.Selection = 3;
        dialog.Files.Excludes.SetFocus();
        await KeyPresser.PostWithControl(dialog.Files.Excludes.NativeHandle, KeyPresser.Tab, () => dialog.Pages.Selection == 0);
        dialog.Files.Excludes.Value.Should().NotContain("\t", "Ctrl+Tab chose a page rather than typing a tab");
    });

    [Fact]
    public Task CtrlShiftTabAndCtrlPageUpChooseThePageBefore() => WithDialog(async (dialog, _) => {
        dialog.PageList.SetFocus();

        await KeyPresser.PostWithControlAndShift(dialog.PageList.NativeHandle, KeyPresser.Tab, () => dialog.Pages.Selection == 3);
        await KeyPresser.PostWithControl(dialog.PageList.NativeHandle, PageUp, () => dialog.Pages.Selection == 2);
        HasFocus(dialog.PageList).Should().BeTrue();
    });

    [Fact]
    public Task GivesEveryLabelOnAPageAndEveryButtonALetterOfItsOwn() => WithDialog((dialog, _) => {
        List<string> shared = [dialog.PagesLabel.Label, dialog.ApplyButton.Label];
        foreach (var page in new Window[] { dialog.General, dialog.Editor, dialog.Appearance, dialog.Files }) {
            var labels = page.Children
                .Where(child => child is StaticText or CheckBox or RadioButton or Button)
                .Select(child => child.Label)
                .Where(label => label.Contains('&', StringComparison.Ordinal))
                .Concat(shared)
                .ToList();
            labels.Should().HaveCountGreaterThan(shared.Count + 1, "the page has labels of its own");
            labels.Select(label => Char.ToUpperInvariant(label[label.IndexOf('&', StringComparison.Ordinal) + 1]))
                .Should().OnlyHaveUniqueItems($"each letter on the page {page.Label} opens one field, {String.Join(", ", labels)}");
        }

        foreach (var control in new Window[] {
            dialog.Editor.WordWrap, dialog.Editor.FontButton, dialog.Appearance.FollowWindows, dialog.Appearance.OneTheme,
            dialog.Appearance.ImportButton, dialog.Files.ConfirmDelete,
        }) {
            control.Label.Should().Contain("&", "a check box, a radio button or a button carries its own letter");
        }
    });

    [Fact]
    public Task NamesTheGeneralPagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.General;
        page.LanguageLabel.Label.Should().Be("Interface &language:");
        ShouldBe(page.Language, RoleComboBox, "Interface language:");
        page.LanguageNote.Label.Should().Be("A new language applies the next time Punctum starts.");
        page.OrderLabel.Label.Should().Be("Ctrl+Tab &order:");
        ShouldBe(page.Order, RoleComboBox, "Ctrl+Tab order:");
        page.Order.Strings.Should().Equal("The tab used last first", "The order the tabs stand in");
        page.Order.Selection.Should().Be(0, "the tab used last comes first by default");
    });

    [Fact]
    public Task ListsSystemFirstThenEnglishAndSelectsSystemForAnEmptyLanguage() => WithDialog((dialog, _) => {
        var page = dialog.General;

        page.Language.Strings[0].Should().Be("System");
        page.Language.Strings[1].Should().Be("English");
        page.Language.Strings.Should().HaveCount(InterfaceLanguages.Codes.Count + 1);
        page.Language.Selection.Should().Be(0, "an empty interfaceLanguage follows Windows");
        page.LanguageSetting.Should().BeEmpty();
    });

    [Fact]
    public Task SelectsTheLanguageTheSettingsName() => WithDialog((dialog, _) => {
        dialog.General.Language.Selection.Should().Be(1);
        dialog.General.LanguageSetting.Should().Be("en");
    }, settings => settings with { General = settings.General with { InterfaceLanguage = "en" } });

    [Fact]
    public Task KeepsALanguageWithNoCatalogUnlessAnotherIsChosen() => WithDialog((dialog, _) => {
        dialog.General.Language.Selection.Should().Be(0, "a language with no catalog follows Windows");
        dialog.General.LanguageSetting.Should().Be("xx");

        dialog.General.Language.Selection = 1;
        dialog.General.LanguageSetting.Should().Be("en");
        dialog.General.Language.Selection = 0;
        dialog.General.LanguageSetting.Should().Be("xx", "System is what was shown");
    }, settings => settings with { General = settings.General with { InterfaceLanguage = "xx" } });

    [Fact]
    public Task NamesTheEditorPagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.Editor;
        dialog.Pages.Selection = 1;

        page.FontLabel.Label.Should().Be("&Font:");
        ShouldBe(page.FontField, MsaaReader.RoleText, "Font:");
        (MsaaReader.ReadState(page.FontField.NativeHandle, ObjectId.Client) & MsaaReader.StateReadOnly)
            .Should().Be(MsaaReader.StateReadOnly, "the field reads the font; the button changes it");
        page.FontField.Value.Should().Be(EditorSettingsPage.Describe(EditorFont.From(new EditorSettings())));
        page.FontField.IsEditable.Should().BeFalse("the button changes the font");
        page.FontField.IsMultiLine.Should().BeFalse("a single-line field, which Tab reaches all the same");
        ShouldBe(page.FontButton, RolePushButton, "Change Font...");
        ShouldBe(page.WordWrap, RoleCheckButton, "Wrap long lines in new tabs");
        page.WordWrap.IsChecked.Should().BeFalse();
        page.LimitLabel.Label.Should().Be("&Color files up to this size, in megabytes, 1 to 100:");
        ShouldBe(page.Limit, MsaaReader.RoleText, "Color files up to this size, in megabytes, 1 to 100:");
        page.Limit.Value.Should().Be("5");
    });

    [Fact]
    public void DescribesAFontByItsFaceAndSize() {
        EditorSettingsPage.Describe(new EditorFont("Consolas", 11)).Should().Be("Consolas, 11 points");
        EditorSettingsPage.Describe(new EditorFont("Consolas", 1)).Should().Be("Consolas, 1 point");
    }

    [Fact]
    public Task NamesTheAppearancePagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.Appearance;
        dialog.Pages.Selection = 2;

        ShouldBe(page.FollowWindows, RoleRadioButton, "Follow Windows: the light or the dark theme, as Windows is");
        ShouldBe(page.OneTheme, RoleRadioButton, "Always use one theme");
        page.FollowWindows.IsChecked.Should().BeTrue();
        ShouldBe(page.LightTheme, RoleComboBox, "Light theme:");
        ShouldBe(page.DarkTheme, RoleComboBox, "Dark theme:");
        ShouldBe(page.FixedTheme, RoleComboBox, "Theme:");
        ShouldBe(page.ImportButton, RolePushButton, "Import Theme...");
        page.LightTheme.StringSelection.Should().Be("Light+");
        page.DarkTheme.StringSelection.Should().Be("Dark+");
        page.FixedTheme.StringSelection.Should().Be("Dark+");
        page.LightTheme.IsEnabled.Should().BeTrue();
        page.DarkTheme.IsEnabled.Should().BeTrue();
        page.FixedTheme.IsEnabled.Should().BeFalse("the theme follows Windows");
    });

    [Fact]
    public Task NamesTheFilesPagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.Files;
        dialog.Pages.Selection = 3;

        page.ExcludesLabel.Label.Should().Be("&Hide in the explorer, one pattern per line, such as **/bin:");
        ShouldBe(page.Excludes, MsaaReader.RoleText, "Hide in the explorer, one pattern per line, such as **/bin:");
        page.Excludes.IsMultiLine.Should().BeTrue();
        FilesSettingsPage.SplitPatterns(page.Excludes.Value).Should().Equal(FilesSettings.DefaultExcludes);
        ShouldBe(page.ConfirmDelete, RoleCheckButton, "Ask before moving files and folders to the Recycle Bin");
        page.ConfirmDelete.IsChecked.Should().BeTrue();
        page.AutoSaveLabel.Label.Should().Be("&Save files automatically:");
        ShouldBe(page.AutoSave, RoleComboBox, "Save files automatically:");
        page.AutoSave.Strings.Should().Equal("Off", "After a delay", "When the focus leaves the editor");
        page.AutoSave.Selection.Should().Be(0, "files don't save themselves by default");
        page.DelayLabel.Label.Should().Be("&Delay after the last change, in milliseconds, 100 to 60000:");
        ShouldBe(page.Delay, MsaaReader.RoleText, "Delay after the last change, in milliseconds, 100 to 60000:");
        page.Delay.Value.Should().Be("1000");
        page.Delay.IsEnabled.Should().BeFalse("the delay is used only after a delay");
    });

    [Fact]
    public Task EnablesTheDelayOnlyForSavingAfterADelay() => WithDialog((dialog, _) => {
        var page = dialog.Files;
        dialog.Pages.Selection = 3;

        Choose(dialog, page.AutoSave, 1);
        page.Delay.IsEnabled.Should().BeTrue();
        Choose(dialog, page.AutoSave, 2);
        page.Delay.IsEnabled.Should().BeFalse();
        Choose(dialog, page.AutoSave, 0);
        page.Delay.IsEnabled.Should().BeFalse();
    });

    [Fact]
    public Task ShowsTheAutoSaveTheSettingsHold() => WithDialog((dialog, _) => {
        dialog.Files.AutoSave.Selection.Should().Be(1);
        dialog.Files.Delay.Value.Should().Be("2500");
        dialog.Files.Delay.IsEnabled.Should().BeTrue();
    }, settings => settings with {
        Files = settings.Files with { AutoSave = AutoSaveMode.AfterDelay, AutoSaveDelayMilliseconds = 2500 },
    });

    [Theory]
    [InlineData(1, "AfterDelay", 3000)]
    [InlineData(2, "OnFocusChange", 1000)]
    [InlineData(0, "Off", 1000)]
    public Task OkSavesTheAutoSaveAndItsDelayWhenUsed(int choice, string modeName, int delay) => WithDialog((dialog, recorded) => {
        var mode = Enum.Parse<AutoSaveMode>(modeName);
        Choose(dialog, dialog.Files.AutoSave, choice);
        dialog.Files.Delay.ChangeValue(" 3000 ");

        Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse();
        recorded.Settings.Current.Files.AutoSave.Should().Be(mode);
        recorded.Settings.Current.Files.AutoSaveDelayMilliseconds.Should().Be(delay, "a delay not used stays as it was");
        recorded.Problems.Should().BeEmpty();
    });

    [Theory]
    [InlineData("soon", "Type the delay as a whole number of milliseconds, from 100 to 60000.")]
    [InlineData("", "Type the delay as a whole number of milliseconds, from 100 to 60000.")]
    [InlineData("99", "A delay of 99 milliseconds can't be used. Type a delay from 100 to 60000.")]
    [InlineData("60001", "A delay of 60001 milliseconds can't be used. Type a delay from 100 to 60000.")]
    public Task ABadDelaySaysWhyAndKeepsTheDialogOpen(string delay, string problem) => WithDialog((dialog, recorded) => {
        var before = Json(recorded.Settings.Current);
        Choose(dialog, dialog.Files.AutoSave, 1);
        dialog.Files.Delay.ChangeValue(delay);

        Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue();
        recorded.Problems.Should().Equal(problem);
        dialog.Pages.Selection.Should().Be(3, "the Files page, which has the field, is chosen");
        HasFocus(dialog.Files.Delay).Should().BeTrue();
        Json(recorded.Settings.Current).Should().Be(before);
    });

    [Fact]
    public Task ABadDelayIsNoProblemWhenItIsntUsed() => WithDialog((dialog, recorded) => {
        Choose(dialog, dialog.Files.AutoSave, 2);
        dialog.Files.Delay.ChangeValue("soon");

        Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse();
        recorded.Problems.Should().BeEmpty();
        recorded.Settings.Current.Files.AutoSave.Should().Be(AutoSaveMode.OnFocusChange);
        recorded.Settings.Current.Files.AutoSaveDelayMilliseconds.Should().Be(FilesSettings.DefaultAutoSaveDelayMilliseconds);
    });

    [Fact]
    public void SplitsPatternsByLineLeavingOutEmptyLines() =>
        FilesSettingsPage.SplitPatterns("  **/bin \r\n\n**/obj\r\r\n  \nnode_modules/").Should().Equal("**/bin", "**/obj", "node_modules/");

    [Fact]
    public Task OkSavesEveryPageAndCloses() => WithDialog((dialog, recorded) => {
        dialog.General.Order.Selection = 1;
        dialog.Editor.WordWrap.IsChecked = true;
        dialog.Editor.Limit.ChangeValue(" 12 ");
        dialog.Appearance.OneTheme.IsChecked = true;
        dialog.Appearance.FixedTheme.StringSelection = "Monokai";
        dialog.Files.Excludes.ChangeValue("**/bin\n\n**/obj\n");
        dialog.Files.ConfirmDelete.IsChecked = false;

        Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse("OK closes the dialog");
        var current = recorded.Settings.Current;
        current.General.CtrlTabOrder.Should().Be(CtrlTabOrder.TabOrder);
        current.General.InterfaceLanguage.Should().BeEmpty();
        current.Editor.WordWrap.Should().BeTrue();
        current.Editor.LargeFileLimitMegabytes.Should().Be(12);
        current.Editor.FontFace.Should().Be(EditorSettings.DefaultFontFace, "a face not chosen stays, installed or not");
        current.Appearance.ThemeMode.Should().Be(ThemeMode.Fixed);
        current.Appearance.FixedTheme.Should().Be("Monokai");
        current.Appearance.LightTheme.Should().Be("Light+");
        current.Files.Excludes.Should().Equal("**/bin", "**/obj");
        current.Files.ConfirmDelete.Should().BeFalse();
        recorded.Changed.Should().Equal(SettingsSection.General, SettingsSection.Editor, SettingsSection.Appearance, SettingsSection.Files);

        var saved = new SettingsService(folders).Load();
        Json(saved).Should().Be(Json(current), "OK saved them to the file");
        recorded.Problems.Should().BeEmpty();
    });

    [Fact]
    public Task OkWithNothingChangedChangesNoSection() => WithDialog((dialog, recorded) => {
        var before = Json(recorded.Settings.Current);

        Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse();
        recorded.Changed.Should().BeEmpty("no value changed");
        Json(recorded.Settings.Current).Should().Be(before);
    });

    [Fact]
    public Task KeepsWhatTheFileHoldsThatThisVersionDoesntKnow() => WithDialog((dialog, recorded) => {
        dialog.Editor.WordWrap.IsChecked = true;

        dialog.Apply().Should().BeTrue();

        var json = File.ReadAllText(recorded.SettingsFile);
        json.Should().Contain("\"future\"").And.Contain("\"later\"");
        recorded.Settings.Current.Editor.WordWrap.Should().BeTrue();
    }, settings => settings with {
        UnknownProperties = new() { ["future"] = JsonElement.Parse("1") },
        Editor = settings.Editor with {
            UnknownProperties = new() { ["later"] = JsonElement.Parse("true") },
        },
    });

    [Fact]
    public Task ApplySavesStaysOpenAndSaysSo() => WithDialog((dialog, recorded) => {
        dialog.Editor.WordWrap.IsChecked = true;

        Click(dialog, dialog.ApplyButton);

        dialog.IsShown.Should().BeTrue("Apply leaves the dialog open");
        recorded.Settings.Current.Editor.WordWrap.Should().BeTrue();
        recorded.Changed.Should().Equal(SettingsSection.Editor);
        recorded.Announcer.Messages.Should().Equal("Settings applied.");
        File.Exists(recorded.SettingsFile).Should().BeTrue();
    });

    [Fact]
    public Task CancelChangesNothing() => WithDialog((dialog, recorded) => {
        var before = Json(recorded.Settings.Current);
        ChangeEveryPage(dialog);

        ClickCancel(dialog);

        dialog.IsShown.Should().BeFalse("Cancel closes the dialog");
        Json(recorded.Settings.Current).Should().Be(before);
        recorded.Changed.Should().BeEmpty();
        File.Exists(recorded.SettingsFile).Should().BeFalse("nothing was saved");
    });

    [Fact]
    public Task EscapeChangesNothing() => WithDialog(async (dialog, recorded) => {
        var before = Json(recorded.Settings.Current);
        ChangeEveryPage(dialog);
        dialog.Pages.Selection = 1;
        dialog.Editor.Limit.SetFocus();

        await KeyPresser.Post(dialog.Editor.Limit.NativeHandle, KeyPresser.Escape, () => !dialog.IsShown);

        Json(recorded.Settings.Current).Should().Be(before);
        recorded.Changed.Should().BeEmpty();
        File.Exists(recorded.SettingsFile).Should().BeFalse("nothing was saved");
    });

    [Theory]
    [InlineData("many", "Type the size of files to color as a whole number of megabytes, from 1 to 100.")]
    [InlineData("", "Type the size of files to color as a whole number of megabytes, from 1 to 100.")]
    [InlineData("2.5", "Type the size of files to color as a whole number of megabytes, from 1 to 100.")]
    [InlineData("0", "Files of 0 megabytes can't be colored. Type a size from 1 to 100.")]
    [InlineData("101", "Files of 101 megabytes can't be colored. Type a size from 1 to 100.")]
    public Task ABadLimitSaysWhyAndKeepsTheDialogOpen(string limit, string problem) => WithDialog((dialog, recorded) => {
        var before = Json(recorded.Settings.Current);
        dialog.Editor.WordWrap.IsChecked = true;
        dialog.Editor.Limit.ChangeValue(limit);
        dialog.Pages.Selection = 3;
        dialog.Files.Excludes.SetFocus();

        Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue("the limit can't be saved");
        recorded.Problems.Should().Equal(problem);
        dialog.Pages.Selection.Should().Be(1, "the Editor page, which has the field, is chosen");
        HasFocus(dialog.Editor.Limit).Should().BeTrue("the field to fix has the focus");
        Json(recorded.Settings.Current).Should().Be(before, "no page is saved while one can't be");
        recorded.Changed.Should().BeEmpty();

        Click(dialog, dialog.ApplyButton);
        recorded.Problems.Should().HaveCount(2, "Apply checks too");
        recorded.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task SaysANewLanguageAppliesAtTheNextStart() => WithDialog((dialog, recorded) => {
        dialog.General.Language.Selection = 1;

        dialog.Apply().Should().BeTrue();

        recorded.Settings.Current.General.InterfaceLanguage.Should().Be("en");
        recorded.Announcer.Messages.Should().Equal(GeneralSettingsPage.RestartNote);
    });

    [Fact]
    public Task ChangeFontShowsTheFontChosenAndOkSavesIt() => WithDialog((dialog, recorded) => {
        EditorFont? offered = null;
        dialog.Editor.ChooseFont = shown => {
            offered = shown;
            return new EditorFont("Consolas", 14);
        };

        dialog.Editor.ChangeFont();

        offered.Should().Be(EditorFont.From(new EditorSettings()), "the font shown is offered");
        dialog.Editor.FontField.Value.Should().Be("Consolas, 14 points");
        Click(dialog, dialog.OkButton);
        recorded.Settings.Current.Editor.FontFace.Should().Be("Consolas");
        recorded.Settings.Current.Editor.FontSize.Should().Be(14);
    });

    // Windows' own dialog, whose title is in Windows' language, found by its class alone.
    [Fact]
    public Task ChangeFontShowsWindowsFontDialogWhichEscapeCancels() => WithDialog(async (dialog, _) => {
        var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, null!, "#32770");

        var chosen = dialog.Editor.AskForFont(new EditorFont("Consolas", 11));

        (await escape).Should().BeTrue("the font dialog was shown, and Escape closed it");
        chosen.Should().BeNull();
    });

    [Fact]
    public Task CancelingTheFontDialogChangesNothing() => WithDialog((dialog, recorded) => {
        dialog.Editor.ChooseFont = _ => null;
        var shown = dialog.Editor.FontField.Value;

        dialog.Editor.ChangeFont();

        dialog.Editor.FontField.Value.Should().Be(shown);
        dialog.Apply().Should().BeTrue();
        recorded.Changed.Should().BeEmpty();
    });

    [Fact]
    public Task OneThemeEnablesItsFieldAndSavesTheModeAndTheThemes() => WithDialog((dialog, recorded) => {
        var page = dialog.Appearance;

        Click(dialog, page.OneTheme);

        page.OneTheme.IsChecked.Should().BeTrue();
        page.FixedTheme.IsEnabled.Should().BeTrue("the one theme is used");
        page.LightTheme.IsEnabled.Should().BeFalse();
        page.DarkTheme.IsEnabled.Should().BeFalse();
        page.LightTheme.StringSelection = "Quiet Light";
        page.DarkTheme.StringSelection = "Dracula";
        page.FixedTheme.StringSelection = "Solarized Dark";

        page.FollowWindows.IsChecked.Should().BeFalse();
        dialog.Apply().Should().BeTrue();
        var appearance = recorded.Settings.Current.Appearance;
        appearance.ThemeMode.Should().Be(ThemeMode.Fixed);
        appearance.LightTheme.Should().Be("Quiet Light");
        appearance.DarkTheme.Should().Be("Dracula");
        appearance.FixedTheme.Should().Be("Solarized Dark");
    });

    [Fact]
    public Task KeepsAThemeNoThemeHasUnlessAnotherIsChosen() => WithDialog((dialog, recorded) => {
        var page = dialog.Appearance;
        page.DarkTheme.StringSelection.Should().Be("Dark+", "the editor shows the default in its place");

        dialog.Apply().Should().BeTrue();
        recorded.Settings.Current.Appearance.DarkTheme.Should().Be("Gone Owl");

        page.DarkTheme.StringSelection = "Monokai";
        dialog.Apply().Should().BeTrue();
        recorded.Settings.Current.Appearance.DarkTheme.Should().Be("Monokai");
    }, settings => settings with { Appearance = settings.Appearance with { DarkTheme = "Gone Owl" } });

    [Fact]
    public Task ImportThemeListsTheThemeInEveryFieldAndSaysSo() => WithDialog((dialog, recorded) => {
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": { "editor.background": "#011627" } }""");
        var page = dialog.Appearance;
        page.ChooseThemeFile = () => path;
        page.LightTheme.StringSelection = "Quiet Light";

        page.Import();

        page.HasImported.Should().BeTrue();
        recorded.Announcer.Messages.Should().Equal("Imported Night Owl.");
        page.LightTheme.Strings.Should().Contain("Night Owl");
        page.DarkTheme.Strings.Should().Contain("Night Owl");
        page.FixedTheme.Strings.Should().Contain("Night Owl");
        page.LightTheme.StringSelection.Should().Be("Quiet Light", "each field keeps its choice");
        page.DarkTheme.StringSelection = "Night Owl";
        dialog.Apply().Should().BeTrue();
        recorded.Settings.Current.Appearance.DarkTheme.Should().Be("Night Owl");
    });

    [Fact]
    public Task ImportingAFileThatIsNotAThemeSaysSo() => WithDialog((dialog, recorded) => {
        var path = Path.Combine(root, "notes.json");
        File.WriteAllText(path, """{ "todo": "buy milk" }""");
        List<string> errors = [];
        var page = dialog.Appearance;
        page.ChooseThemeFile = () => path;
        page.ShowError = errors.Add;

        page.Import();

        errors.Should().Equal("notes.json isn't a VS Code color theme.");
        page.HasImported.Should().BeFalse();
        recorded.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task EscapeClosesFileSettingsAndChangesNothing() => WithWindows(1, async (windows, settings, _) => {
        var window = windows[0];
        var before = Json(settings.Current);
        List<SettingsSection> changed = [];
        settings.Changed += (_, e) => changed.Add(e.Section);
        var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, "Settings", null);

        window.Commands.Run(CommandId.Settings).Should().BeTrue();

        (await escape).Should().BeTrue("the dialog was shown, and Escape closed it");
        Json(settings.Current).Should().Be(before);
        changed.Should().BeEmpty();
    });

    [Fact]
    public Task EveryOpenWindowFollowsOkAtOnce() => WithWindows(2, async (windows, settings, _) => {
        var project = Path.Combine(root, "project");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "notes.tmp"), "");
        File.WriteAllText(Path.Combine(project, "main.cs"), "");
        foreach (var each in windows) {
            (await each.OpenFolderAsync(project)).Should().BeTrue();
            each.Explorer.RootNode!.Children.Select(child => child.Name).Should().Contain("notes.tmp");
        }

        windows[0].ShowSettingsDialog = dialog => {
            dialog.Editor.ChooseFont = _ => new EditorFont("Consolas", 15);
            dialog.Editor.ChangeFont();
            dialog.Editor.WordWrap.IsChecked = true;
            dialog.Appearance.OneTheme.IsChecked = true;
            dialog.Appearance.FixedTheme.StringSelection = "Monokai";
            dialog.Files.Excludes.ChangeValue("*.tmp");
            Click(dialog, dialog.OkButton);
            return StandardId.Ok;
        };

        windows[0].Commands.Run(CommandId.Settings).Should().BeTrue();

        foreach (var each in windows) {
            each.Tabs.TextFont.Should().Be(new EditorFont("Consolas", 15));
            each.Page.Theme.Should().BeSameAs(each.Themes.Load(each.Themes.Find("Monokai")!));
            await Gui.WaitUntil(() => each.Explorer.RootNode!.Children.All(child => child.Name != "notes.tmp"));
            each.Explorer.RootNode!.Children.Select(child => child.Name).Should().Contain("main.cs");
            each.Tabs.AddUntitled().IsWordWrapped.Should().BeTrue("a new tab wraps");
        }
    });

    [Fact]
    public Task AThemeImportedInOneWindowReachesTheOthersOnceChosen() => WithWindows(2, (windows, settings, _) => {
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": { "editor.background": "#011627" } }""");
        windows[0].ShowSettingsDialog = dialog => {
            dialog.Appearance.ChooseThemeFile = () => path;
            dialog.Appearance.Import();
            dialog.Appearance.OneTheme.IsChecked = true;
            dialog.Appearance.FixedTheme.StringSelection = "Night Owl";
            Click(dialog, dialog.OkButton);
            return StandardId.Ok;
        };

        windows[0].Commands.Run(CommandId.Settings).Should().BeTrue();

        foreach (var each in windows) {
            each.ThemeMenu.ListedThemes.Should().Contain(theme => theme.Name == "Night Owl", "View, Theme lists it");
            each.Page.Theme.DefaultBackground.Should().Be(0x271601);
        }

        return Task.CompletedTask;
    });

    /// <summary>
    /// Shows <paramref name="count"/> main windows over the test's settings and folders, in the
    /// background, runs <paramref name="body"/>, and destroys them.
    /// </summary>
    private Task WithWindows(int count, Func<List<MainWindow>, SettingsService, CapturingAnnouncer, Task> body) =>
        Gui.Run(async () => {
            SettingsService settings = new(folders);
            CapturingAnnouncer announcer = new();
            List<MainWindow> windows = [];
            try {
                for (var index = 0; index < count; index++) {
                    var window = MainWindowBuilder.Build(announcer, folders, settings);
                    windows.Add(window);
                    window.ReadSystemTheme = () => new SystemTheme(SystemThemeKind.Light, 0x000000, 0xFFFFFF);
                    window.ApplyTheme();
                    window.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
                    window.Size = window.FromDip(WindowSize);
                    MainWindowBuilder.ShowInBackground(window);
                }

                await body(windows, settings, announcer);
            } finally {
                foreach (var window in windows) {
                    window.Destroy();
                }
            }
        });
}
