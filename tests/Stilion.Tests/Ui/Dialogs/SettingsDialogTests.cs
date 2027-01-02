using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.SettingsPages;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// File, Settings: its pages and their fields' names for screen readers, the list of pages, Tab and
/// Ctrl+Tab, what each page shows and writes, OK, Apply, Cancel and Escape, a field that can't be
/// saved, and every open window following OK at once.
/// </summary>
/// <remarks>Its settings and themes are the test's own, under the temporary folder, never the user's.</remarks>
public sealed class SettingsDialogTests: IDisposable {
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
    private readonly string root = Path.Combine(Path.GetTempPath(), "Stilion.Tests", nameof(SettingsDialogTests), Guid.NewGuid().ToString("N"));

    private readonly AppFolders folders;

    public SettingsDialogTests() {
        Directory.CreateDirectory(root);
        folders = new AppFolders(Path.Combine(root, "Roaming"), Path.Combine(root, "Local"));
    }

    public void Dispose() => FolderDeleter.Delete(root);

    /// <summary>
    /// Shows the dialog over a frame, without waiting, over settings of the test's own: the defaults
    /// with no file, or what <paramref name="start"/> makes of them, written to the file and loaded;
    /// runs <paramref name="body"/>, and destroys both.
    /// </summary>
    /// <remarks>
    /// The frame is shown, so destroying the dialog hides it at once: wxWidgets doesn't hide the last
    /// window shown, which would stay on screen until the next idle time.
    /// </remarks>
    private Task WithDialog(
        Func<SettingsDialog, SettingsDialogRecord, Task> body,
        Func<AppSettings, AppSettings>? start = null,
        TimeSpan? timeout = null
    ) =>
        Gui.Run(async () => {
            Frame frame = new(null, nameof(SettingsDialogTests));
            try {
                frame.ShowWithoutActivating();
                SettingsService settings = new(folders);
                if (start is not null) {
                    File.WriteAllText(settings.FilePath, Json(start(new AppSettings())));
                    settings.Load();
                }

                SettingsDialogRecord recorded = new(settings, new CapturingAnnouncer());
                settings.Changed += (_, e) => recorded.Changed.Add(e.Section);
                using SettingsDialog dialog = new(
                    frame,
                    settings,
                    new ThemeCatalog(Grammars, folders.Themes),
                    new AssociationService(recorded.Associations, InstallationScope.User),
                    recorded.Announcer
                );
                dialog.ShowProblem = recorded.Problems.Add;
                dialog.ShowError = message => throw new InvalidOperationException($"Unexpected error: {message}");
                dialog.Editor.ChooseFont = _ => throw new InvalidOperationException("The font dialog isn't expected.");
                dialog.ShowWithoutActivating();
                await body(dialog, recorded);
            } finally {
                frame.Destroy();
            }
        }, timeout ?? Gui.Timeout);

    private Task WithDialog(Action<SettingsDialog, SettingsDialogRecord> body, Func<AppSettings, AppSettings>? start = null) =>
        WithDialog((dialog, recorded) => {
            body(dialog, recorded);
            return Task.CompletedTask;
        }, start);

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
        InteropMethods.SendMessage(choice.NativeHandle, CbSetCurSel, index, 0);
        foreach (var notification in new[] { CbnSelChange, CbnSelEndOk }) {
            ButtonClicker.Notify(dialog, choice, notification);
        }
    }

    /// <summary>Clicks Cancel.</summary>
    private static void ClickCancel(SettingsDialog dialog) => ButtonClicker.Click(dialog, dialog.FindWindow(StandardId.Cancel)!);

    /// <summary>The settings as the file would hold them, to compare.</summary>
    private static string Json(AppSettings settings) => JsonSerializer.Serialize(settings, SettingsJsonContext.Readable.AppSettings);

    /// <summary>Whether the window that has the focus is <paramref name="window"/>.</summary>
    private static bool HasFocus(Window window) => Window.FindFocus()?.NativeHandle == window.NativeHandle;

    /// <summary>Changes a field on every page, without OK or Apply.</summary>
    private static void ChangeEveryPage(SettingsDialog dialog) {
        dialog.General.Order.SelectedIndex = 1;
        dialog.Editor.WordWrap.IsChecked = true;
        dialog.Editor.Limit.ChangeValue("12");
        dialog.Appearance.OneTheme.IsChecked = true;
        dialog.Files.ConfirmDelete.IsChecked = false;
    }

    [Fact]
    public Task ListsItsPagesInANamedListThatHasTheFocusFirst() => WithDialog((dialog, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be("Settings");
        dialog.PagesLabel.Label.Should().Be("&Pages:");
        Enumerable.Range(0, dialog.Pages.Pages.Count).Select(dialog.Pages.GetPageText)
            .Should().Equal("General", "Editor", "Appearance", "Files", "File Associations");
        dialog.Pages.SelectedIndex.Should().Be(0);

        MsaaChecker.ShouldBe(dialog.PageList, MsaaReader.RoleList, "Pages");
        var selected = MsaaReader.ReadSelectedChild(dialog.PageList.NativeHandle, ObjectId.Client);
        selected.Should().NotBeNull();
        selected!.Role.Should().Be(MsaaReader.RoleListItem);
        selected.Name.Should().Be("General");
        HasFocus(dialog.PageList).Should().BeTrue("the list of pages has the focus first");
    });

    [Fact]
    public Task TabGoesFromTheListIntoThePageChosen() => WithDialog(async (dialog, _) => {
        dialog.PageList.SetFocus();

        await KeyPresser.Post(dialog.PageList.NativeHandle, KeyPresser.Tab, () => HasFocus(dialog.General.Language));

        dialog.Pages.SelectedIndex = 1;
        dialog.PageList.SetFocus();
        await KeyPresser.Post(dialog.PageList.NativeHandle, KeyPresser.Tab, () => HasFocus(dialog.Editor.FontField));
        // The font is read in its field before the button that changes it.
        await KeyPresser.Post(dialog.Editor.FontField.NativeHandle, KeyPresser.Tab, () => HasFocus(dialog.Editor.FontButton));
    });

    [Fact]
    public Task CtrlTabAndCtrlPageDownChooseTheNextPageFromAnywhere() => WithDialog(async (dialog, _) => {
        dialog.General.Language.SetFocus();

        await KeyPresser.PostWithControl(dialog.General.Language.NativeHandle, KeyPresser.Tab, () => dialog.Pages.SelectedIndex == 1);
        HasFocus(dialog.PageList).Should().BeTrue("the list says the page's name");
        MsaaReader.ReadSelectedChild(dialog.PageList.NativeHandle, ObjectId.Client)!.Name.Should().Be("Editor");

        await KeyPresser.PostWithControl(dialog.PageList.NativeHandle, PageDown, () => dialog.Pages.SelectedIndex == 2);
        dialog.Pages.SelectedIndex = 3;
        dialog.Files.Excludes.SetFocus();
        await KeyPresser.PostWithControl(dialog.Files.Excludes.NativeHandle, KeyPresser.Tab, () => dialog.Pages.SelectedIndex == 4);
        dialog.Files.Excludes.Value.Should().NotContain("\t", "Ctrl+Tab chose a page rather than typing a tab");
        await KeyPresser.PostWithControl(dialog.PageList.NativeHandle, KeyPresser.Tab, () => dialog.Pages.SelectedIndex == 0);
    });

    [Fact]
    public Task CtrlShiftTabAndCtrlPageUpChooseThePageBefore() => WithDialog(async (dialog, _) => {
        dialog.PageList.SetFocus();

        await KeyPresser.PostWithControlAndShift(dialog.PageList.NativeHandle, KeyPresser.Tab, () => dialog.Pages.SelectedIndex == 4);
        await KeyPresser.PostWithControl(dialog.PageList.NativeHandle, PageUp, () => dialog.Pages.SelectedIndex == 3);
        HasFocus(dialog.PageList).Should().BeTrue();
    });

    [Fact]
    public Task GivesEveryLabelOnAPageAndEveryButtonALetterOfItsOwn() => WithDialog((dialog, _) => {
        List<string> shared = [dialog.PagesLabel.Label, dialog.ApplyButton.Label];
        foreach (var page in new Window[] { dialog.General, dialog.Editor, dialog.Appearance, dialog.Files, dialog.Associations }) {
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
            dialog.Appearance.ImportButton, dialog.Files.SearchAsYouType, dialog.Files.ConfirmDelete, dialog.General.Toasts,
            dialog.General.Updates,
        }) {
            control.Label.Should().Contain("&", "a check box, a radio button or a button carries its own letter");
        }
    });

    [Fact]
    public Task NamesTheGeneralPagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.General;
        page.LanguageLabel.Label.Should().Be("Interface &language:");
        MsaaChecker.ShouldBe(page.Language, MsaaReader.RoleComboBox, "Interface language:");
        page.LanguageNote.Label.Should().Be("A new language applies the next time Stilion starts.");
        page.OrderLabel.Label.Should().Be("Ctrl+Tab &order:");
        MsaaChecker.ShouldBe(page.Order, MsaaReader.RoleComboBox, "Ctrl+Tab order:");
        page.Order.Items.Should().Equal("The most recently used tab first", "The order the tabs are shown in");
        page.Order.SelectedIndex.Should().Be(0, "the tab used last comes first by default");
        MsaaChecker.ShouldBe(page.Toasts, MsaaReader.RoleCheckButton, "Show Windows notifications when Stilion isn't active");
        page.Toasts.IsChecked.Should().BeTrue();
        MsaaChecker.ShouldBe(page.Updates, MsaaReader.RoleCheckButton, "Check for updates every day");
        page.Updates.IsChecked.Should().BeTrue();
    });

    [Fact]
    public Task CheckingForUpdatesCanBeTurnedOffAndTheVersionSkippedIsKept() => WithDialog((dialog, recorded) => {
        dialog.General.Updates.IsChecked.Should().BeTrue();
        dialog.General.Updates.IsChecked = false;

        dialog.Apply().Should().BeTrue();

        recorded.Settings.Current.Updates.Should().Be(new UpdateSettings { CheckAutomatically = false, SkippedVersion = "1.0.0.250" });
    }, settings => settings with { Updates = new UpdateSettings { SkippedVersion = "1.0.0.250" } });

    [Fact]
    public Task ListsSystemFirstThenEnglishAndSelectsSystemForAnEmptyLanguage() => WithDialog((dialog, _) => {
        var page = dialog.General;

        page.Language.Items[0].Should().Be("System");
        page.Language.Items[1].Should().Be("English");
        page.Language.Items.Should().HaveCount(InterfaceLanguages.Codes.Count + 1)
            .And.Contain(["Deutsch", "Français", "Русский", "Українська", "עברית"]);
        page.Language.SelectedIndex.Should().Be(0, "an empty interfaceLanguage follows Windows");
        page.LanguageSetting.Should().BeEmpty();
    });

    [Fact]
    public Task SelectsTheLanguageTheSettingsName() => WithDialog((dialog, _) => {
        dialog.General.Language.SelectedIndex.Should().Be(1);
        dialog.General.LanguageSetting.Should().Be("en");
    }, settings => settings with { General = settings.General with { InterfaceLanguage = "en" } });

    [Fact]
    public Task KeepsALanguageWithNoCatalogUnlessAnotherIsChosen() => WithDialog((dialog, _) => {
        dialog.General.Language.SelectedIndex.Should().Be(0, "a language with no catalog follows Windows");
        dialog.General.LanguageSetting.Should().Be("xx");

        dialog.General.Language.SelectedIndex = 1;
        dialog.General.LanguageSetting.Should().Be("en");
        dialog.General.Language.SelectedIndex = 0;
        dialog.General.LanguageSetting.Should().Be("xx", "System is what was shown");
    }, settings => settings with { General = settings.General with { InterfaceLanguage = "xx" } });

    [Fact]
    public Task NamesTheEditorPagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.Editor;
        dialog.Pages.SelectedIndex = 1;

        page.FontLabel.Label.Should().Be("&Font:");
        MsaaChecker.ShouldBe(page.FontField, MsaaReader.RoleText, "Font:");
        (MsaaReader.ReadState(page.FontField.NativeHandle, ObjectId.Client) & MsaaReader.StateReadOnly)
            .Should().Be(MsaaReader.StateReadOnly, "the field reads the font; the button changes it");
        page.FontField.Value.Should().Be(EditorSettingsPage.Describe(EditorFont.From(new EditorSettings())));
        page.FontField.IsEditable.Should().BeFalse("the button changes the font");
        page.FontField.IsMultiLine.Should().BeFalse("a single-line field, which Tab reaches all the same");
        MsaaChecker.ShouldBe(page.FontButton, MsaaReader.RolePushButton, "Change Font...");
        MsaaChecker.ShouldBe(page.WordWrap, MsaaReader.RoleCheckButton, "Wrap long lines in new tabs");
        page.WordWrap.IsChecked.Should().BeFalse();
        page.LimitLabel.Label.Should().Be("&Color files up to this size, in megabytes, 1 to 100:");
        MsaaChecker.ShouldBe(page.Limit, MsaaReader.RoleText, "Color files up to this size, in megabytes, 1 to 100:");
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
        dialog.Pages.SelectedIndex = 2;

        MsaaChecker.ShouldBe(page.FollowWindows, MsaaReader.RoleRadioButton, "Follow Windows: the light or the dark theme, whichever Windows uses");
        MsaaChecker.ShouldBe(page.OneTheme, MsaaReader.RoleRadioButton, "Always use one theme");
        page.FollowWindows.IsChecked.Should().BeTrue();
        MsaaChecker.ShouldBe(page.LightTheme, MsaaReader.RoleComboBox, "Light theme:");
        MsaaChecker.ShouldBe(page.DarkTheme, MsaaReader.RoleComboBox, "Dark theme:");
        MsaaChecker.ShouldBe(page.FixedTheme, MsaaReader.RoleComboBox, "Theme:");
        MsaaChecker.ShouldBe(page.ImportButton, MsaaReader.RolePushButton, "Import Theme...");
        page.LightTheme.SelectedItem.Should().Be("Light+");
        page.DarkTheme.SelectedItem.Should().Be("Dark+");
        page.FixedTheme.SelectedItem.Should().Be("Dark+");
        page.LightTheme.IsEnabled.Should().BeTrue();
        page.DarkTheme.IsEnabled.Should().BeTrue();
        page.FixedTheme.IsEnabled.Should().BeFalse("the theme follows Windows");
    });

    [Fact]
    public Task NamesTheFilesPagesFieldsAfterTheirLabels() => WithDialog((dialog, _) => {
        var page = dialog.Files;
        dialog.Pages.SelectedIndex = 3;

        page.ExcludesLabel.Label.Should().Be("&Hide from the explorer and searches, one pattern per line, such as **/bin:");
        MsaaChecker.ShouldBe(page.Excludes, MsaaReader.RoleText, "Hide from the explorer and searches, one pattern per line, such as **/bin:");
        page.Excludes.IsMultiLine.Should().BeTrue();
        FilesSettingsPage.SplitPatterns(page.Excludes.Value).Should().Equal(FilesSettings.DefaultExcludes);
        MsaaChecker.ShouldBe(page.SearchAsYouType, MsaaReader.RoleCheckButton, "Search as you type");
        page.SearchAsYouType.IsChecked.Should().BeTrue();
        MsaaChecker.ShouldBe(page.ConfirmDelete, MsaaReader.RoleCheckButton, "Ask before moving files and folders to the Recycle Bin");
        page.ConfirmDelete.IsChecked.Should().BeTrue();
        page.AutoSaveLabel.Label.Should().Be("&Save files automatically:");
        MsaaChecker.ShouldBe(page.AutoSave, MsaaReader.RoleComboBox, "Save files automatically:");
        page.AutoSave.Items.Should().Equal("Off", "After a delay", "When the focus leaves the editor");
        page.AutoSave.SelectedIndex.Should().Be(0, "files don't save themselves by default");
        page.DelayLabel.Label.Should().Be("&Delay after the last change, in milliseconds, 100 to 60000:");
        MsaaChecker.ShouldBe(page.Delay, MsaaReader.RoleText, "Delay after the last change, in milliseconds, 100 to 60000:");
        page.Delay.Value.Should().Be("1000");
        page.Delay.IsEnabled.Should().BeFalse("the delay is used only after a delay");
    });

    [Fact]
    public Task EnablesTheDelayOnlyForSavingAfterADelay() => WithDialog((dialog, _) => {
        var page = dialog.Files;
        dialog.Pages.SelectedIndex = 3;

        Choose(dialog, page.AutoSave, 1);
        page.Delay.IsEnabled.Should().BeTrue();
        Choose(dialog, page.AutoSave, 2);
        page.Delay.IsEnabled.Should().BeFalse();
        Choose(dialog, page.AutoSave, 0);
        page.Delay.IsEnabled.Should().BeFalse();
    });

    [Fact]
    public Task ShowsTheAutoSaveTheSettingsHold() => WithDialog((dialog, _) => {
        dialog.Files.AutoSave.SelectedIndex.Should().Be(1);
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

        ButtonClicker.Click(dialog, dialog.OkButton);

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

        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue();
        recorded.Problems.Should().Equal(problem);
        dialog.Pages.SelectedIndex.Should().Be(3, "the Files page, which has the field, is chosen");
        HasFocus(dialog.Files.Delay).Should().BeTrue();
        Json(recorded.Settings.Current).Should().Be(before);
    });

    [Fact]
    public Task ABadDelayIsNoProblemWhenItIsntUsed() => WithDialog((dialog, recorded) => {
        Choose(dialog, dialog.Files.AutoSave, 2);
        dialog.Files.Delay.ChangeValue("soon");

        ButtonClicker.Click(dialog, dialog.OkButton);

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
        dialog.General.Order.SelectedIndex = 1;
        dialog.General.Toasts.IsChecked = false;
        dialog.Editor.WordWrap.IsChecked = true;
        dialog.Editor.Limit.ChangeValue(" 12 ");
        dialog.Appearance.OneTheme.IsChecked = true;
        dialog.Appearance.FixedTheme.SelectedItem = "Monokai";
        dialog.Files.Excludes.ChangeValue("**/bin\n\n**/obj\n");
        dialog.Files.SearchAsYouType.IsChecked = false;
        dialog.Files.ConfirmDelete.IsChecked = false;

        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse("OK closes the dialog");
        var current = recorded.Settings.Current;
        current.General.CtrlTabOrder.Should().Be(CtrlTabOrder.TabOrder);
        current.General.InterfaceLanguage.Should().BeEmpty();
        current.Notifications.Toasts.Should().BeFalse();
        current.Editor.WordWrap.Should().BeTrue();
        current.Editor.LargeFileLimitMegabytes.Should().Be(12);
        current.Editor.FontFace.Should().Be(EditorSettings.DefaultFontFace, "a face not chosen stays, installed or not");
        current.Appearance.ThemeMode.Should().Be(ThemeMode.Fixed);
        current.Appearance.FixedTheme.Should().Be("Monokai");
        current.Appearance.LightTheme.Should().Be("Light+");
        current.Files.Excludes.Should().Equal("**/bin", "**/obj");
        current.Files.SearchAsYouType.Should().BeFalse();
        current.Files.ConfirmDelete.Should().BeFalse();
        recorded.Changed.Should().Equal(
            SettingsSection.General,
            SettingsSection.Editor,
            SettingsSection.Appearance,
            SettingsSection.Files,
            SettingsSection.Notifications
        );

        var saved = new SettingsService(folders).Load();
        Json(saved).Should().Be(Json(current), "OK saved them to the file");
        recorded.Problems.Should().BeEmpty();
    });

    [Fact]
    public Task OkWithNothingChangedChangesNoSection() => WithDialog((dialog, recorded) => {
        var before = Json(recorded.Settings.Current);

        ButtonClicker.Click(dialog, dialog.OkButton);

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

        ButtonClicker.Click(dialog, dialog.ApplyButton);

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
        dialog.Pages.SelectedIndex = 1;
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
        dialog.Pages.SelectedIndex = 3;
        dialog.Files.Excludes.SetFocus();

        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue("the limit can't be saved");
        recorded.Problems.Should().Equal(problem);
        dialog.Pages.SelectedIndex.Should().Be(1, "the Editor page, which has the field, is chosen");
        HasFocus(dialog.Editor.Limit).Should().BeTrue("the field to fix has the focus");
        Json(recorded.Settings.Current).Should().Be(before, "no page is saved while one can't be");
        recorded.Changed.Should().BeEmpty();

        ButtonClicker.Click(dialog, dialog.ApplyButton);
        recorded.Problems.Should().HaveCount(2, "Apply checks too");
        recorded.Announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task SaysANewLanguageAppliesAtTheNextStart() => WithDialog((dialog, recorded) => {
        dialog.General.Language.SelectedIndex = 1;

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
        ButtonClicker.Click(dialog, dialog.OkButton);
        recorded.Settings.Current.Editor.FontFace.Should().Be("Consolas");
        recorded.Settings.Current.Editor.FontSize.Should().Be(14);
    });

    // Windows' own dialog, whose title is in Windows' language, found by its class alone. It looks at every font before it
    // shows, which takes a second on a quick computer and has taken more than 5 on CI.
    [Fact]
    public Task ChangeFontShowsWindowsFontDialogWhichEscapeCancels() => WithDialog(async (dialog, _) => {
        var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, 5 * DialogTimeout, null!, DialogCloser.DialogClass);

        var chosen = dialog.Editor.AskForFont(new EditorFont("Consolas", 11));

        (await escape).Should().BeTrue("the font dialog was shown, and Escape closed it");
        chosen.Should().BeNull();
    }, timeout: 6 * DialogTimeout);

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

        ButtonClicker.Click(dialog, page.OneTheme);

        page.OneTheme.IsChecked.Should().BeTrue();
        page.FixedTheme.IsEnabled.Should().BeTrue("the one theme is used");
        page.LightTheme.IsEnabled.Should().BeFalse();
        page.DarkTheme.IsEnabled.Should().BeFalse();
        page.LightTheme.SelectedItem = "Quiet Light";
        page.DarkTheme.SelectedItem = "Dracula";
        page.FixedTheme.SelectedItem = "Solarized Dark";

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
        page.DarkTheme.SelectedItem.Should().Be("Dark+", "the editor shows the default in its place");

        dialog.Apply().Should().BeTrue();
        recorded.Settings.Current.Appearance.DarkTheme.Should().Be("Gone Owl");

        page.DarkTheme.SelectedItem = "Monokai";
        dialog.Apply().Should().BeTrue();
        recorded.Settings.Current.Appearance.DarkTheme.Should().Be("Monokai");
    }, settings => settings with { Appearance = settings.Appearance with { DarkTheme = "Gone Owl" } });

    [Fact]
    public Task ImportThemeListsTheThemeInEveryFieldAndSaysSo() => WithDialog((dialog, recorded) => {
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": { "editor.background": "#011627" } }""");
        var page = dialog.Appearance;
        page.ChooseThemeFile = () => path;
        page.LightTheme.SelectedItem = "Quiet Light";

        page.Import();

        page.HasImported.Should().BeTrue();
        recorded.Announcer.Messages.Should().Equal("Imported Night Owl.");
        page.LightTheme.Items.Should().Contain("Night Owl");
        page.DarkTheme.Items.Should().Contain("Night Owl");
        page.FixedTheme.Items.Should().Contain("Night Owl");
        page.LightTheme.SelectedItem.Should().Be("Quiet Light", "each field keeps its choice");
        page.DarkTheme.SelectedItem = "Night Owl";
        dialog.Apply().Should().BeTrue();
        recorded.Settings.Current.Appearance.DarkTheme.Should().Be("Night Owl");
    });

    [Fact]
    public Task ImportingAThemeAnotherProgramHoldsSaysWhyItCant() => WithDialog((dialog, recorded) => {
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": {} }""");
        using FileStream held = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        List<string> errors = [];
        var page = dialog.Appearance;
        page.ChooseThemeFile = () => path;
        page.ShowError = errors.Add;

        page.Import();

        errors.Should().Equal("Stilion couldn't import the theme. Another program has the file open. Close it there and try again.");
        page.HasImported.Should().BeFalse();
        recorded.Announcer.Messages.Should().BeEmpty();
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
            dialog.Appearance.FixedTheme.SelectedItem = "Monokai";
            dialog.Files.Excludes.ChangeValue("*.tmp");
            ButtonClicker.Click(dialog, dialog.OkButton);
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
            dialog.Appearance.FixedTheme.SelectedItem = "Night Owl";
            ButtonClicker.Click(dialog, dialog.OkButton);
            return StandardId.Ok;
        };

        windows[0].Commands.Run(CommandId.Settings).Should().BeTrue();

        foreach (var each in windows) {
            each.ThemeMenu.ListedThemes.Should().Contain(theme => theme.Name == "Night Owl", "View, Theme lists it");
            each.Page.Theme.DefaultBackground.Should().Be(0x271601);
        }

        return Task.CompletedTask;
    });

    // As the installer's last page asks for it, through --file-associations.
    [Fact]
    public Task OpensOnFileAssociationsWithTheFocusInTheListOfPages() => WithWindows(1, async (windows, _, announcer) => {
        var window = windows[0];
        SettingsDialog? shown = null;
        window.ShowSettingsDialog = dialog => {
            shown = dialog;
            return dialog.ShowModal();
        };
        window.Foremost.Should().Be(window.NativeHandle);

        // Posted, since the dialog stays until it's closed below.
        Application.Post(window.ShowFileAssociations);
        await Gui.WaitUntil(() => shown is { Associations.Tree.Kinds.Count: > 0 });
        try {
            shown!.IsShown.Should().BeTrue("the page hears of it once the dialog is there");
            shown.PageList.HasFocus.Should().BeTrue();
            shown.PageList.GetItemText(shown.Pages.SelectedIndex).Should().Be("File Associations");
            window.CanShowDialog.Should().BeFalse();
            window.Foremost.Should().Be(shown.NativeHandle, "the window coming forward must not take the focus from the dialog");
            announcer.Messages.Should().BeEmpty("the screen reader says the dialog, and the page chosen in the list");
        } finally {
            shown!.EndModal(StandardId.Cancel);
            await Gui.WaitUntil(() => window.CanShowDialog);
        }
    });

    // wxWidgets runs what was posted before a modal dialog returns, when the focus isn't back yet.
    [Fact]
    public Task WhatOkLeavesToSayIsSaidOnceTheDialogIsGoneAndTheFocusBack() => Gui.Run(async () => {
        FakeAssociationRegistry registry = new();
        registry.Registered[".zzz"] = ["Other.File"];
        registry.Names["Other.File"] = "Other";
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(
            announcer,
            folders,
            new SettingsService(folders),
            associations: new AssociationService(registry, InstallationScope.User)
        );
        try {
            MainWindowBuilder.ShowInBackground(window);
            int? saidByTheDialog = null;
            window.ShowSettingsDialog = dialog => {
                Application.Post(() => {
                    dialog.ShowPage(dialog.Associations);
                    dialog.Associations.Others.ChangeValue("zzz");
                    ButtonClicker.Click(dialog, dialog.OkButton);
                });
                var answer = dialog.ShowModal();
                saidByTheDialog = announcer.Messages.Count;
                return answer;
            };

            Application.Post(window.ShowFileAssociations);
            await Gui.WaitUntil(() => announcer.Messages.Count > 0);

            saidByTheDialog.Should().Be(0);
            window.CanShowDialog.Should().BeTrue();
            window.Page.Editor.HasFocus.Should().BeTrue();
            announcer.Messages.Should().ContainSingle().Which.Should().StartWith("When other programs can open a type too");
        } finally {
            window.Destroy();
        }
    });

    // The user asked for the page in the installer, and may be typing here by the time it comes.
    [Fact]
    public Task FileAssociationsDontSaveTheDocumentTheFocusLeavesForThem() => WithWindows(1, async (windows, settings, _) => {
        var window = windows[0];
        settings.Update(settings.Current with { Files = settings.Current.Files with { AutoSave = AutoSaveMode.OnFocusChange } });
        var path = Path.Combine(root, "mine.txt");
        await File.WriteAllTextAsync(path, "on disk\n");
        await window.OpenAsync(path);
        var page = window.Page;
        page.Editor.WriteText("changed ");
        var losses = 0;
        page.Editor.LostFocus += (_, e) => {
            e.Skip();
            losses++;
        };
        var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, DialogTimeout, "Settings", null);

        window.ShowFileAssociations();

        (await escape).Should().BeTrue();
        losses.Should().BePositive("or this test shows nothing");
        page.Editor.HasFocus.Should().BeTrue();
        window.AutoSaver.SavesTried.Should().Be(0);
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
