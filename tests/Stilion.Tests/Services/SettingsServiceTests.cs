using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Utils;
using Serilog;
using Serilog.Events;

namespace Oire.Stilion.Tests.Services;

public sealed class SettingsServiceTests: IDisposable {
    /// <summary>A folder of this test's own, holding both roots, so the user's settings are never touched.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "SettingsServiceTests",
        Guid.NewGuid().ToString("N")
    );

    private readonly AppFolders folders;
    private readonly ILogger logger;
    private readonly CollectingSink sink;

    public SettingsServiceTests() {
        folders = new AppFolders(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));
        (logger, sink) = CollectingSink.CreateLogger();
    }

    private string SettingsFile => Path.Combine(folders.Settings, "settings.json");

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    private SettingsService CreateService() => new(folders, logger);

    /// <summary>A service that has loaded the file the test wrote, if any.</summary>
    private SettingsService Loaded() {
        var service = CreateService();
        service.Load();

        return service;
    }

    private JsonNode ReadFileAsJson() => JsonNode.Parse(File.ReadAllText(SettingsFile))!;

    private static AppSettings Changed() => new() {
        General = new GeneralSettings { InterfaceLanguage = "pl", CtrlTabOrder = CtrlTabOrder.TabOrder },
        Editor = new EditorSettings {
            FontFace = "Consolas",
            FontSize = 14,
            WordWrap = true,
            LargeFileLimitMegabytes = 20,
        },
        Appearance = new AppearanceSettings {
            ThemeMode = ThemeMode.Fixed,
            LightTheme = "Solarized Light",
            DarkTheme = "Monokai",
            FixedTheme = "Kimbie Dark",
        },
        Files = new FilesSettings {
            Excludes = ["**/bin", "**/obj"],
            SearchAsYouType = false,
            ConfirmDelete = false,
            AutoSave = AutoSaveMode.AfterDelay,
            AutoSaveDelayMilliseconds = 2500,
        },
        Notifications = new NotificationSettings { Toasts = false },
        Updates = new UpdateSettings { CheckAutomatically = false, SkippedVersion = "1.0.0.250" },
    };

    [Fact]
    public void GivesTheDefaultsWithNoFileAndWritesNothing() {
        var settings = Loaded().Current;

        settings.Should().BeEquivalentTo(new AppSettings());
        settings.General.InterfaceLanguage.Should().BeEmpty("an empty language follows Windows");
        settings.General.CtrlTabOrder.Should().Be(CtrlTabOrder.MostRecentlyUsed);
        settings.Editor.FontFace.Should().Be("Cascadia Mono");
        settings.Editor.FontSize.Should().Be(11);
        settings.Editor.WordWrap.Should().BeFalse();
        settings.Editor.LargeFileLimitMegabytes.Should().Be(5);
        settings.Appearance.ThemeMode.Should().Be(ThemeMode.FollowWindows);
        settings.Appearance.LightTheme.Should().Be("Light+");
        settings.Appearance.DarkTheme.Should().Be("Dark+");
        settings.Appearance.FixedTheme.Should().Be("Dark+");
        settings.Files.Excludes.Should().Equal(
            "**/.git", "**/.svn", "**/.hg", "**/CVS", "**/.DS_Store", "**/Thumbs.db");
        settings.Files.SearchAsYouType.Should().BeTrue();
        settings.Files.ConfirmDelete.Should().BeTrue();
        settings.Files.AutoSave.Should().Be(AutoSaveMode.Off);
        settings.Files.AutoSaveDelayMilliseconds.Should().Be(1000);
        settings.Notifications.Toasts.Should().BeTrue();
        settings.Updates.CheckAutomatically.Should().BeTrue();
        settings.Updates.SkippedVersion.Should().BeEmpty();
        File.Exists(SettingsFile).Should().BeFalse();
    }

    [Fact]
    public void WritesCamelCaseNamesEnumNamesAndPlusSignsAsTheyAre() {
        var settings = Loaded();
        settings.Update(settings.Current).Should().BeTrue();

        var text = File.ReadAllText(SettingsFile);
        text.Should().Contain("\"Light+\"", "the readable encoder doesn't escape the plus sign")
            .And.Contain(Environment.NewLine + "  ", "the file is indented");
        var json = ReadFileAsJson();
        json["general"]!["interfaceLanguage"]!.GetValue<string>().Should().BeEmpty();
        json["general"]!["ctrlTabOrder"]!.GetValue<string>().Should().Be("MostRecentlyUsed");
        json["editor"]!["fontFace"]!.GetValue<string>().Should().Be("Cascadia Mono");
        json["editor"]!["fontSize"]!.GetValue<int>().Should().Be(11);
        json["editor"]!["wordWrap"]!.GetValue<bool>().Should().BeFalse();
        json["editor"]!["largeFileLimitMegabytes"]!.GetValue<int>().Should().Be(5);
        json["appearance"]!["themeMode"]!.GetValue<string>().Should().Be("FollowWindows");
        json["appearance"]!["fixedTheme"]!.GetValue<string>().Should().Be("Dark+");
        json["files"]!["excludes"]!.AsArray().Should().HaveCount(6);
        json["files"]!["confirmDelete"]!.GetValue<bool>().Should().BeTrue();
        json["files"]!["autoSave"]!.GetValue<string>().Should().Be("Off");
        json["files"]!["autoSaveDelayMilliseconds"]!.GetValue<int>().Should().Be(1000);
        json["notifications"]!["toasts"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public void ReadsBackWhatItSaved() {
        Loaded().Update(Changed()).Should().BeTrue();

        Loaded().Current.Should().BeEquivalentTo(Changed());
    }

    [Fact]
    public void GivesMissingPropertiesAndSectionsTheirDefaults() {
        File.WriteAllText(SettingsFile, """{ "editor": { "wordWrap": true } }""");

        var settings = Loaded().Current;

        settings.Editor.WordWrap.Should().BeTrue();
        settings.Should().BeEquivalentTo(new AppSettings { Editor = new EditorSettings { WordWrap = true } });
    }

    [Fact]
    public void AcceptsCommentsAndTrailingCommas() {
        File.WriteAllText(SettingsFile, """
            {
                // Edited by hand.
                "editor": { "fontSize": 16, },
            }
            """);

        Loaded().Current.Editor.FontSize.Should().Be(16);
        sink.Events.Should().NotContain(static logged => logged.Level >= LogEventLevel.Warning);
    }

    [Fact]
    public void SetsABrokenFileAsideLogsItAndGivesTheDefaults() {
        const string Broken = """{ "editor": { "fontSize": 16 """;
        File.WriteAllText(SettingsFile, Broken);

        var service = Loaded();

        service.Current.Should().BeEquivalentTo(new AppSettings());
        File.Exists(SettingsFile).Should().BeFalse();
        File.ReadAllText(SettingsFile + ".bad").Should().Be(Broken);
        sink.Events.Should().Contain(static logged => logged.Level == LogEventLevel.Error
            && logged.Exception is JsonException);
        sink.Events.Should().Contain(static logged => logged.Level == LogEventLevel.Warning
            && logged.MessageTemplate.Text.Contains("kept as", StringComparison.Ordinal));
    }

    [Fact]
    public void SavesANewFileOnceTheBrokenOneIsSetAside() {
        File.WriteAllText(SettingsFile, "not JSON at all");
        var service = Loaded();

        service.Update(Changed()).Should().BeTrue();

        Loaded().Current.Should().BeEquivalentTo(Changed());
        File.ReadAllText(SettingsFile + ".bad").Should().Be("not JSON at all");
    }

    [Fact]
    public void ReplacesAnOlderBrokenFile() {
        File.WriteAllText(SettingsFile + ".bad", "the older one");
        File.WriteAllText(SettingsFile, "null");

        Loaded().Current.Should().BeEquivalentTo(new AppSettings());

        File.ReadAllText(SettingsFile + ".bad").Should().Be("null");
    }

    [Fact]
    public void TakesAnUnknownEnumNameForABrokenFile() {
        File.WriteAllText(SettingsFile, """{ "files": { "autoSave": "Sometimes" } }""");

        Loaded().Current.Files.AutoSave.Should().Be(AutoSaveMode.Off);

        File.Exists(SettingsFile + ".bad").Should().BeTrue();
    }

    [Fact]
    public void LeavesAFileItCantReadAlone() {
        File.WriteAllText(SettingsFile, """{ "editor": { "fontSize": 16 } }""");
        SettingsService service;

        using (new FileStream(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
            service = Loaded();
        }

        service.Current.Should().BeEquivalentTo(new AppSettings());
        sink.Events.Should().Contain(static logged => logged.Level == LogEventLevel.Error
            && logged.Exception is IOException);

        service.Update(Changed()).Should().BeFalse("a file that couldn't be read is never overwritten");

        service.Current.Should().BeEquivalentTo(Changed(), "the new values are in force all the same");
        File.ReadAllText(SettingsFile).Should().Be("""{ "editor": { "fontSize": 16 } }""");
    }

    [Fact]
    public void KeepsUnknownSectionsAndPropertiesOnSave() {
        File.WriteAllText(SettingsFile, """
            {
                "editor": { "fontSize": 14, "minimap": { "enabled": true } },
                "recent": { "folders": ["C:\\Code"], "files": [] }
            }
            """);
        var service = Loaded();

        service.Update(service.Current with {
            Editor = service.Current.Editor with { WordWrap = true },
        }).Should().BeTrue();

        var json = ReadFileAsJson();
        json["editor"]!["wordWrap"]!.GetValue<bool>().Should().BeTrue();
        json["editor"]!["fontSize"]!.GetValue<int>().Should().Be(14);
        json["editor"]!["minimap"]!["enabled"]!.GetValue<bool>().Should().BeTrue();
        json["recent"]!["folders"]![0]!.GetValue<string>().Should().Be(@"C:\Code");
    }

    [Fact]
    public void SavesThroughATemporaryFileAndLeavesNoneBehind() {
        var service = Loaded();

        service.Update(Changed()).Should().BeTrue();
        service.Update(new AppSettings()).Should().BeTrue();

        Directory.GetFiles(folders.Settings).Select(Path.GetFileName).Should().Equal("settings.json");
    }

    [Fact]
    public void LogsAFailedSaveKeepsTheNewValuesAndLeavesNoTemporaryFile() {
        var service = Loaded();
        // A folder where the file goes: the rename over it fails.
        Directory.CreateDirectory(SettingsFile);

        service.Update(Changed()).Should().BeFalse();

        service.Current.Should().BeEquivalentTo(Changed());
        sink.Events.Should().Contain(static logged => logged.Level == LogEventLevel.Error
            && logged.MessageTemplate.Text.StartsWith("Couldn't save", StringComparison.Ordinal));
        Directory.GetFiles(folders.Settings).Should().BeEmpty();
    }

    [Fact]
    public void RaisesChangedForEachSectionThatChanged() {
        var service = Loaded();
        List<SettingsSection> changed = [];
        service.Changed += (_, e) => changed.Add(e.Section);

        service.Update(service.Current with { Editor = service.Current.Editor with { FontSize = 20 } });

        changed.Should().Equal(SettingsSection.Editor);

        changed.Clear();
        service.Update(service.Current with {
            Appearance = service.Current.Appearance with { ThemeMode = ThemeMode.Fixed },
            Files = service.Current.Files with { ConfirmDelete = false },
        });

        changed.Should().Equal(SettingsSection.Appearance, SettingsSection.Files);

        changed.Clear();
        service.Update(service.Current with {
            General = service.Current.General with { CtrlTabOrder = CtrlTabOrder.TabOrder },
        });

        changed.Should().Equal(SettingsSection.General);

        changed.Clear();
        service.Update(service.Current with { Notifications = new NotificationSettings { Toasts = false } });

        changed.Should().Equal(SettingsSection.Notifications);

        changed.Clear();
        service.Update(service.Current with { Updates = new UpdateSettings { SkippedVersion = "1.0.0.250" } });

        changed.Should().Equal(SettingsSection.Updates);
    }

    [Fact]
    public void KeepsTheRecentFoldersAndFiles() {
        var service = Loaded();
        List<SettingsSection> changed = [];
        service.Changed += (_, e) => changed.Add(e.Section);

        service.Update(service.Current with {
            Recent = new RecentSettings { Folders = [@"C:\projects\stilion"], Files = [@"C:\notes.txt", @"C:\todo.md"] },
        });

        changed.Should().Equal(SettingsSection.Recent);
        var reloaded = Loaded().Current.Recent;
        reloaded.Folders.Should().Equal(@"C:\projects\stilion");
        reloaded.Files.Should().Equal(@"C:\notes.txt", @"C:\todo.md");
        ReadFileAsJson()["recent"]!["files"]!.AsArray().Count.Should().Be(2);
    }

    [Fact]
    public void StartsWithNothingRecentAndDropsEmptyPaths() {
        CreateService().Current.Recent.Folders.Should().BeEmpty();
        File.WriteAllText(SettingsFile, """{ "recent": { "folders": null, "files": ["", "C:\\a.txt", "  "] } }""");

        var recent = Loaded().Current.Recent;

        recent.Folders.Should().BeEmpty();
        recent.Files.Should().Equal(@"C:\a.txt");
    }

    [Fact]
    public void RaisesNothingWhenNothingChanged() {
        var service = Loaded();
        List<SettingsSection> changed = [];
        service.Changed += (_, e) => changed.Add(e.Section);

        service.Update(service.Current with {
            Files = service.Current.Files with { Excludes = [.. FilesSettings.DefaultExcludes] },
        });

        changed.Should().BeEmpty("a list made again with the same patterns is no change");
    }

    [Fact]
    public void LoadingRaisesNoChanged() {
        File.WriteAllText(SettingsFile, """{ "editor": { "fontSize": 16 } }""");
        var service = CreateService();
        var raised = false;
        service.Changed += (_, _) => raised = true;

        service.Load();

        raised.Should().BeFalse();
    }

    [Fact]
    public void PutsValuesOutOfRangeBackToTheirDefaultsAndLogsThem() {
        File.WriteAllText(SettingsFile, """
            {
                "general": { "interfaceLanguage": null, "ctrlTabOrder": 7 },
                "editor": { "fontFace": " ", "fontSize": 0, "largeFileLimitMegabytes": -1 },
                "appearance": null,
                "files": { "excludes": ["**/bin", "", null], "autoSaveDelayMilliseconds": 0 }
            }
            """);

        var settings = Loaded().Current;

        settings.General.Should().BeEquivalentTo(new GeneralSettings());
        settings.Editor.Should().BeEquivalentTo(new EditorSettings());
        settings.Appearance.Should().BeEquivalentTo(new AppearanceSettings());
        settings.Files.Excludes.Should().Equal("**/bin");
        settings.Files.AutoSaveDelayMilliseconds.Should().Be(1000);
        var warning = sink.Events.Should().ContainSingle(static logged => logged.Level == LogEventLevel.Warning)
            .Subject;
        warning.Properties["Settings"].ToString().Should()
            .Contain("general.interfaceLanguage").And.Contain("general.ctrlTabOrder")
            .And.Contain("editor.fontFace").And.Contain("editor.fontSize")
            .And.Contain("editor.largeFileLimitMegabytes").And.Contain("appearance")
            .And.Contain("files.excludes").And.Contain("files.autoSaveDelayMilliseconds");
    }

    [Fact]
    public void PutsANullExcludeListBackToTheDefaults() {
        File.WriteAllText(SettingsFile, """{ "files": { "excludes": null } }""");

        Loaded().Current.Files.Excludes.Should().Equal(FilesSettings.DefaultExcludes);
    }

    [Fact]
    public void KeepsTheFileInTheSettingsFolder() =>
        CreateService().FilePath.Should().Be(Path.Combine(folders.Settings, "settings.json"));

    [Theory]
    [InlineData("""{ "notifications": null, "updates": { "checkAutomatically": false, "skippedVersion": null } }""", false, "notifications", "updates.skippedVersion")]
    [InlineData("""{ "updates": null }""", true, "updates")]
    public void PutsNullNotificationsAndUpdatesBackToTheirDefaultsAndLogsThem(string text, bool isChecking, params string[] fixedNames) {
        File.WriteAllText(SettingsFile, text);

        var settings = Loaded().Current;

        settings.Notifications.Should().BeEquivalentTo(new NotificationSettings());
        settings.Updates.Should().BeEquivalentTo(new UpdateSettings { CheckAutomatically = isChecking });
        var warning = sink.Events.Should().ContainSingle(static logged => logged.Level == LogEventLevel.Warning).Subject;
        foreach (var name in fixedNames) {
            warning.Properties["Settings"].ToString().Should().Contain(name);
        }
    }
}
