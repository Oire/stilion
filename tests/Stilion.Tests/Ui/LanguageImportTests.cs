using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Coloring;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The main window's View, Import Language: a VS Code extension's languages color the open files
/// they take, and removing them colors those files as before; a file that can't be imported says
/// why.
/// </summary>
public sealed class LanguageImportTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);

    /// <summary>Light+'s control keyword purple, <c>#AF00DB</c>, as a <c>COLORREF</c>.</summary>
    private const int ControlPurple = 0xDB00AF;

    /// <summary>The test's own folders, so its imports never touch the user's, nor another test's.</summary>
    private readonly string root = Path.Combine(Path.GetTempPath(), "LanguageImportTests", Guid.NewGuid().ToString("N"));

    public LanguageImportTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>Shows a main window over the test's folders, runs <paramref name="body"/>, and destroys the window.</summary>
    private Task WithWindow(Func<MainWindow, CapturingAnnouncer, List<string>, Task> body) => Gui.Run(async () => {
        AppFolders folders = new(root, root);
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer, folders, new SettingsService(folders));
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            List<string> errors = [];
            window.ShowError = errors.Add;
            await body(window, announcer, errors);
        } finally {
            window.Destroy();
        }
    });

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> in the test's folder; returns its path.</summary>
    private string WriteFile(string name, string text) {
        var path = Path.Combine(root, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Punk's package, which takes <c>.toml</c> files too when <paramref name="withToml"/>.</summary>
    private string WritePunkPackage(bool withToml = false) => TestPackage.Write(
        Path.Combine(root, "punk.vsix"),
        ("extension/package.json", withToml
            ? TestPackage.PunkManifest.Replace("[\".punk\"]", "[\".punk\", \".toml\"]", StringComparison.Ordinal)
            : TestPackage.PunkManifest),
        ("extension/syntaxes/punk.tmLanguage.json", TestPackage.PunkGrammar)
    );

    /// <summary>The color the editor of <paramref name="page"/> shows at the start of its text, once it's colored.</summary>
    private static async Task<int> FirstColorOf(EditorPage page, int expected) {
        TextColorizer colorizer = new(page.Editor);
        await Gui.WaitUntil(() => colorizer.GetColor(0) == expected);
        return colorizer.GetColor(0);
    }

    [Fact]
    public Task ImportLanguageColorsTheOpenFilesOfItsExtensionsAndSaysSo() => WithWindow(async (window, announcer, errors) => {
        await window.OpenAsync(WriteFile("song.punk", "riff loud"));
        window.Page.Language.Should().BeNull("no language takes .punk yet");
        window.ChooseLanguageFile = () => WritePunkPackage();

        window.Commands.Run(CommandId.ImportLanguage).Should().BeTrue();

        errors.Should().BeEmpty();
        announcer.Messages.Should().Equal("Imported Punk.");
        window.Page.Language!.Id.Should().Be("punk");
        window.GetStatusText(StatusBarField.Language).Should().Be("Punk");
        (await FirstColorOf(window.Page, ControlPurple)).Should().Be(ControlPurple);
        window.Grammars.FindLanguage("song.punk")!.IsImported.Should().BeTrue();
        Directory.Exists(Path.Combine(root, App.ManufacturerNameShort, App.Name, "grammars", "oire.punk")).Should().BeTrue("imports go to the grammars folder");
    });

    [Fact]
    public Task ImportingFromTheExplorerGivesTheFocusBackToTheTree() => WithWindow(async (window, _, _) => {
        var project = Path.Combine(root, "project");
        Directory.CreateDirectory(project);
        (await window.OpenFolderAsync(project)).Should().BeTrue();
        window.Explorer.Tree.SetFocus();

        window.ChooseLanguageFile = () => null;
        window.Commands.Run(CommandId.ImportLanguage).Should().BeTrue();
        Window.FindFocus().Should().BeSameAs(window.Explorer.Tree, "canceled, the focus goes back where it was");

        window.ChooseThemeFile = () => null;
        window.Commands.Run(CommandId.ImportTheme).Should().BeTrue();
        Window.FindFocus().Should().BeSameAs(window.Explorer.Tree);

        window.ChooseLanguageFile = () => WritePunkPackage();
        window.Commands.Run(CommandId.ImportLanguage).Should().BeTrue();
        Window.FindFocus().Should().BeSameAs(window.Explorer.Tree, "imported, too");
    });

    [Fact]
    public Task ADocumentWhoseLanguageWasChosenKeepsIt() => WithWindow(async (window, _, _) => {
        await window.OpenAsync(WriteFile("song.punk", "riff loud"));
        var kotlin = window.Grammars.FindLanguageById("kotlin")!;
        window.Page.ChangeLanguage(kotlin);
        window.ChooseLanguageFile = () => WritePunkPackage();

        window.Commands.Run(CommandId.ImportLanguage);

        window.Page.Language.Should().Be(kotlin, "the user chose Kotlin for it");
    });

    [Fact]
    public Task RemovingALanguageColorsItsDocumentsAsWhatNowTakesThem() => WithWindow(async (window, announcer, _) => {
        await window.OpenAsync(WriteFile("Cargo.toml", "riff = true"));
        window.Page.Language!.Id.Should().Be("toml");
        window.ChooseLanguageFile = () => WritePunkPackage(withToml: true);
        window.Commands.Run(CommandId.ImportLanguage);
        window.Page.Language!.Id.Should().Be("punk", "the imported language takes .toml over");

        var left = window.RemoveLanguage(window.Page.Language);

        left.Should().NotContain(language => language.Id == "punk");
        window.Page.Language!.Id.Should().Be("toml");
        window.Page.Language.IsImported.Should().BeFalse();
        window.GetStatusText(StatusBarField.Language).Should().Be("TOML");
    });

    [Fact]
    public Task ALanguageImportedOrRemovedInOneWindowReachesTheOthers() => WithWindow(async (window, announcer, errors) => {
        MainWindow? another = null;
        window.ShowNewWindow = opened => {
            another = opened;
            opened.Size = opened.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(opened);
        };
        try {
            window.Commands.Run(CommandId.NewWindow).Should().BeTrue();
            another.Should().NotBeNull();
            another!.Grammars.Should().BeSameAs(window.Grammars, "the windows share one catalog");
            await another.OpenAsync(WriteFile("song.punk", "riff loud"));
            another.Page.Language.Should().BeNull("no language takes .punk yet");
            window.ChooseLanguageFile = () => WritePunkPackage();

            window.Commands.Run(CommandId.ImportLanguage).Should().BeTrue();

            errors.Should().BeEmpty();
            another.Page.Language!.Id.Should().Be("punk", "the other window's file is colored as the new language");
            another.GetStatusText(StatusBarField.Language).Should().Be("Punk");
            (await FirstColorOf(another.Page, ControlPurple)).Should().Be(ControlPurple);
            another.Grammars.Languages.Should().Contain(language => language.Id == "punk", "Change Language lists it");

            window.RemoveLanguage(another.Page.Language);

            another.Page.Language.Should().BeNull("the language went in every window");
            another.Grammars.Languages.Should().NotContain(language => language.Id == "punk");
        } finally {
            if (another is { IsDisposed: false }) {
                another.Destroy();
            }
        }
    });

    [Fact]
    public Task WindowsBuiltWithOneCatalogEachHearItsChanges() => Gui.Run(async () => {
        AppFolders folders = new(root, root);
        SettingsService settings = new(folders);
        var grammars = MainWindow.CreateGrammars(folders);
        var first = MainWindowBuilder.Build(folders: folders, settings: settings, grammars: grammars);
        var second = MainWindowBuilder.Build(folders: folders, settings: settings, grammars: grammars);
        try {
            MainWindowBuilder.ShowInBackground(first);
            MainWindowBuilder.ShowInBackground(second);
            await second.OpenAsync(WriteFile("song.punk", "riff loud"));
            first.ChooseLanguageFile = () => WritePunkPackage();

            first.Commands.Run(CommandId.ImportLanguage).Should().BeTrue();

            second.Page.Language!.Id.Should().Be("punk");
        } finally {
            second.Destroy();
            first.Destroy();
        }
    });

    [Fact]
    public Task ImportingAFileThatIsNoExtensionSaysSo() => WithWindow((window, announcer, errors) => {
        var path = WriteFile("notes.vsix", "Not a zip archive.");
        window.ChooseLanguageFile = () => path;
        var count = window.Grammars.Languages.Count;

        window.Commands.Run(CommandId.ImportLanguage);

        errors.Should().Equal("notes.vsix isn't a VS Code extension.");
        announcer.Messages.Should().BeEmpty();
        window.Grammars.Languages.Should().HaveCount(count);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ImportingAnExtensionAnotherProgramHoldsSaysWhyItCant() => WithWindow((window, announcer, errors) => {
        var path = WritePunkPackage();
        using FileStream held = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        window.ChooseLanguageFile = () => path;

        window.Commands.Run(CommandId.ImportLanguage);

        errors.Should().Equal("Stilion couldn't import the language. Another program has the file open. Close it there and try again.");
        announcer.Messages.Should().BeEmpty();
        return Task.CompletedTask;
    });

    [Fact]
    public Task CancelingTheImportImportsNothing() => WithWindow((window, announcer, errors) => {
        window.ChooseLanguageFile = () => null;

        window.Commands.Run(CommandId.ImportLanguage);

        errors.Should().BeEmpty();
        announcer.Messages.Should().BeEmpty();
        return Task.CompletedTask;
    });
}
