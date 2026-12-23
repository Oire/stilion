using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The main window's theme: View, Theme lists Follow Windows, every theme and Import Theme; the
/// editors follow Windows' light, dark and high contrast, given by the test, never the machine's; a
/// theme chosen or imported, and the font, reach every editor and leave its editing alone.
/// </summary>
public sealed class ThemeMenuTests: IDisposable {
    /// <summary><c>WM_SYSCOLORCHANGE</c> (<c>WinUser.h</c>): the system's colors changed.</summary>
    private const int WmSysColorChange = 0x0015;

    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    private static readonly SystemTheme Light = new(SystemThemeKind.Light, 0x000000, 0xFFFFFF);
    private static readonly SystemTheme Dark = new(SystemThemeKind.Dark, 0xFFFFFF, 0x000000);

    /// <summary>A high contrast theme as Windows' Night Sky has it: yellow-ish text on black.</summary>
    private static readonly SystemTheme HighContrast = new(SystemThemeKind.HighContrast, 0x00FFFF, 0x000000);

    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n}";

    /// <summary>The test's own folders, so its settings and imports never touch the user's.</summary>
    private readonly string root = Path.Combine(Path.GetTempPath(), "ThemeMenuTests", Guid.NewGuid().ToString("N"));

    public ThemeMenuTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>
    /// Shows a main window over the test's folders, reading <paramref name="system"/> for what Windows
    /// shows, and its theme applied, runs <paramref name="body"/>, and destroys the window.
    /// </summary>
    private Task WithWindow(SystemTheme system, Action<MainWindow, SettingsService, CapturingAnnouncer> body) =>
        Gui.Run(() => {
            AppFolders folders = new(root, root);
            SettingsService settings = new(folders);
            CapturingAnnouncer announcer = new();
            var window = MainWindowBuilder.Build(announcer, folders, settings);
            try {
                window.ReadSystemTheme = () => system;
                window.ApplyTheme();
                window.Size = window.FromDip(WindowSize);
                MainWindowBuilder.ShowInBackground(window);
                body(window, settings, announcer);
            } finally {
                window.Destroy();
            }
        });

    /// <summary>The colors of the theme named <paramref name="name"/>, as the window's catalog loads them.</summary>
    private static ThemeColors Colors(MainWindow window, string name) => window.Themes.Load(window.Themes.Find(name)!);

    /// <summary>Chooses the theme named <paramref name="name"/> on View, Theme, as a click on its item does.</summary>
    private static void ChooseFromMenu(MainWindow window, string name) {
        var index = window.ThemeMenu.ListedThemes.ToList().FindIndex(theme => theme.Name == name);
        index.Should().BeGreaterThanOrEqualTo(0, $"{name} is on the menu");
        window.ProcessCommand(ThemeMenu.FirstThemeId + index).Should().BeTrue();
    }

    /// <summary>Opens a second document with <see cref="Sample"/>, typed into, part of it selected.</summary>
    private static EditorPage AddEditedPage(MainWindow window) {
        var page = window.Tabs.AddUntitled();
        page.ShowText(Sample, ".cs");
        page.Editor.Select(6..6);
        page.Editor.WriteText("Big");
        page.Editor.Select(2..9);
        return page;
    }

    /// <summary>Checks that <paramref name="page"/>'s editing is as <see cref="AddEditedPage"/> left it.</summary>
    private static void ShouldBeAsEdited(EditorPage page) {
        var editor = page.Editor;
        editor.Value.Should().Be(Sample.Insert(6, "Big"));
        editor.SelectionStart.Should().Be(2);
        editor.SelectionLength.Should().Be(7);
        editor.IsModified.Should().BeTrue();
        editor.CanUndo.Should().BeTrue();
        editor.Undo();
        editor.Value.Should().Be(Sample, "only the typing is undone, never a color or a font");
        editor.CanUndo.Should().BeFalse();
    }

    [Fact]
    public Task ViewThemeListsFollowWindowsEveryThemeAndImport() => WithWindow(Light, (window, _, _) => {
        var items = window.ThemeMenu.Submenu!.Items.Where(item => !item.IsSeparator).ToList();

        items[0].Id.Should().Be((int)CommandId.FollowWindowsTheme);
        items[0].IsChecked.Should().BeTrue("the theme follows Windows by default");
        items[^1].Id.Should().Be((int)CommandId.ImportTheme);
        items[1..^1].Select(item => item.Label).Should().Equal(window.Themes.Themes.Select(theme => theme.DisplayName));
        items[1..^1].Should().OnlyContain(item => !item.IsChecked, "Follow Windows is checked in their group");
        window.MenuBar!.FindItem((int)CommandId.ImportTheme).Should().NotBeNull();
    });

    [Fact]
    public Task FollowsWindowsLightDarkAndHighContrast() => WithWindow(Light, (window, _, _) => {
        window.Page.Theme.Should().BeSameAs(Colors(window, "Light+"));

        window.ReadSystemTheme = () => Dark;
        window.ApplyTheme();
        window.Page.Theme.Should().BeSameAs(Colors(window, "Dark+"));
        window.Page.Editor.BackgroundColor.Should().Be(TextColorizer.ToColor(0x1E1E1E));

        window.ReadSystemTheme = () => HighContrast;
        window.ApplyTheme();
        window.Page.Theme.DefaultForeground.Should().Be(0x00FFFF, "high contrast takes the system's window text");
        window.Page.Theme.DefaultBackground.Should().Be(0x000000, "and its window color");
        window.Page.Editor.BackgroundColor.Should().Be(TextColorizer.ToColor(0x000000));
    });

    // wxWidgets raises SystemColorsChanged for WM_SYSCOLORCHANGE, and posts one for WM_SETTINGCHANGE
    // with ImmersiveColorSet, which Windows sends when applications go light or dark.
    [Fact]
    public Task FollowsWindowsWhenItsColorsChange() => WithWindow(Light, (window, _, _) => {
        var page = AddEditedPage(window);
        window.ReadSystemTheme = () => Dark;

        InteropMethods.SendMessage(window.NativeHandle, WmSysColorChange, 0, 0);

        window.Tabs.Pages.Should().OnlyContain(each => ReferenceEquals(each.Theme, Colors(window, "Dark+")));
        ShouldBeAsEdited(page);
    });

    [Fact]
    public Task ChoosingAThemeFixesItForEveryEditorAndLeavesTheirEditingAlone() =>
        WithWindow(Light, (window, settings, _) => {
            var page = AddEditedPage(window);

            ChooseFromMenu(window, "Monokai");

            settings.Current.Appearance.ThemeMode.Should().Be(ThemeMode.Fixed);
            settings.Current.Appearance.FixedTheme.Should().Be("Monokai");
            window.Tabs.Pages.Should().HaveCount(2);
            window.Tabs.Pages.Should().OnlyContain(each => ReferenceEquals(each.Theme, Colors(window, "Monokai")));
            var index = window.ThemeMenu.ListedThemes.ToList().FindIndex(theme => theme.Name == "Monokai");
            window.ThemeMenu.ThemeItems[index].IsChecked.Should().BeTrue();
            window.ThemeMenu.FollowWindowsItem!.IsChecked.Should().BeFalse();
            ShouldBeAsEdited(page);

            window.ReadSystemTheme = () => HighContrast;
            window.ApplyTheme();
            page.Theme.Should().BeSameAs(Colors(window, "Monokai"), "a fixed theme stays whatever Windows shows");
        });

    [Fact]
    public Task FollowWindowsFollowsAgainAfterAFixedTheme() => WithWindow(Dark, (window, settings, _) => {
        ChooseFromMenu(window, "Solarized Light");
        window.Page.Theme.Should().BeSameAs(Colors(window, "Solarized Light"));

        window.Commands.Run(CommandId.FollowWindowsTheme).Should().BeTrue();

        settings.Current.Appearance.ThemeMode.Should().Be(ThemeMode.FollowWindows);
        window.Page.Theme.Should().BeSameAs(Colors(window, "Dark+"));
        window.ThemeMenu.FollowWindowsItem!.IsChecked.Should().BeTrue();
    });

    [Fact]
    public Task TheSettingsFontReachesEveryEditor() => WithWindow(Light, (window, settings, _) => {
        var page = AddEditedPage(window);

        settings.Update(settings.Current with {
            Editor = settings.Current.Editor with { FontFace = "Courier New", FontSize = 15 },
        });

        window.Tabs.Pages.Should().OnlyContain(each => each.TextFont == new EditorFont("Courier New", 15));
        page.Editor.GetStyle(0)!.FaceName.Should().Be("Courier New");
        window.Tabs.AddUntitled().TextFont.Should().Be(new EditorFont("Courier New", 15), "a new tab takes it too");
        ShouldBeAsEdited(page);
    });

    [Fact]
    public Task ImportingAThemeListsItOnTheMenuAndSaysSo() => WithWindow(Light, (window, _, announcer) => {
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """
            {
              // Comments, as VS Code allows.
              "name": "Night Owl",
              "colors": { "editor.background": "#011627", },
            }
            """);
        window.ChooseThemeFile = () => path;

        window.Commands.Run(CommandId.ImportTheme).Should().BeTrue();

        announcer.Messages.Should().Equal("Imported Night Owl.");
        window.ThemeMenu.ListedThemes.Should().Contain(theme => theme.Name == "Night Owl");
        window.ThemeMenu.ThemeItems.Should().HaveCount(window.Themes.Themes.Count);
        ChooseFromMenu(window, "Night Owl");
        window.Page.Theme.DefaultBackground.Should().Be(0x271601);
    });

    [Fact]
    public Task ImportingAThemeKeepsTheMenusOrderAndItsRadioGroup() => WithWindow(Light, (window, _, _) => {
        ChooseFromMenu(window, "Monokai");
        var view = window.MenuBar!.Menus[2];
        var viewItems = view.Items.Select(item => item.Id).ToList();
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": { "editor.background": "#011627" } }""");
        window.ChooseThemeFile = () => path;

        window.Commands.Run(CommandId.ImportTheme).Should().BeTrue();

        view.Items.Select(item => item.Id).Should().Equal(viewItems, "only the Theme submenu's items change");
        List<string> Checked() => [.. window.ThemeMenu.Submenu!.Items.Where(item => item.IsChecked).Select(item => item.Label)];
        var items = window.ThemeMenu.Submenu!.Items;
        items[0].Id.Should().Be((int)CommandId.FollowWindowsTheme);
        items.Skip(1).Take(items.Count - 3).Select(item => item.Label)
            .Should().Equal(window.Themes.Themes.Select(theme => theme.DisplayName));
        items[^2].IsSeparator.Should().BeTrue();
        items[^1].Id.Should().Be((int)CommandId.ImportTheme);
        Checked().Should().Equal("Monokai");

        ChooseFromMenu(window, "Night Owl");
        Checked().Should().Equal("Night Owl");
        window.Commands.Run(CommandId.FollowWindowsTheme).Should().BeTrue();
        Checked().Should().Equal(items[0].Label);
    });

    // In the interface language, never .NET's own English.
    [Fact]
    public Task ImportingAThemeAnotherProgramHoldsSaysWhyItCant() => WithWindow(Light, (window, _, announcer) => {
        var path = Path.Combine(root, "owl.json");
        File.WriteAllText(path, """{ "name": "Night Owl", "colors": {} }""");
        using FileStream held = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        List<string> errors = [];
        window.ShowError = errors.Add;
        window.ChooseThemeFile = () => path;

        window.Commands.Run(CommandId.ImportTheme).Should().BeTrue();

        errors.Should().Equal("Stilion couldn't import the theme. Another program has the file open. Close it there and try again.");
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task ImportingAFileThatIsNotAThemeSaysSo() => WithWindow(Light, (window, _, announcer) => {
        var path = Path.Combine(root, "notes.json");
        File.WriteAllText(path, """{ "todo": "buy milk" }""");
        List<string> errors = [];
        window.ShowError = errors.Add;
        window.ChooseThemeFile = () => path;
        var count = window.Themes.Themes.Count;

        window.Commands.Run(CommandId.ImportTheme);

        errors.Should().Equal("notes.json isn't a VS Code color theme.");
        announcer.Messages.Should().BeEmpty();
        window.Themes.Themes.Should().HaveCount(count);
    });

    [Fact]
    public Task CancelingTheImportImportsNothing() => WithWindow(Light, (window, _, announcer) => {
        List<string> errors = [];
        window.ShowError = errors.Add;
        window.ChooseThemeFile = () => null;

        window.Commands.Run(CommandId.ImportTheme);

        errors.Should().BeEmpty();
        announcer.Messages.Should().BeEmpty();
    });
}
