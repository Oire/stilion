using System.Reflection;
using Oire.Stilion.Coloring;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Tests.Services;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Ui.SettingsPages;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// Every window and menu Stilion shows, made in the language in force, for the checks that go over them all
/// (mnemonics, direction). A new dialog joins <see cref="Dialogs"/>: <see cref="MnemonicTests"/> fails until it does.
/// Questions join by themselves (<see cref="QuestionButtons"/>).
/// </summary>
/// <remarks>None is shown. Every member must be called on the GUI thread.</remarks>
internal static class WindowCatalog {
    private static readonly GrammarCatalog Grammars = new();

    /// <summary>The buttons of each question, read from the app: a message box is Windows' own, so it isn't made here.</summary>
    private static IEnumerable<(string Name, QuestionButtons Buttons)> Questions => typeof(QuestionButtons)
        .GetProperties(BindingFlags.Public | BindingFlags.Static)
        .Where(static property => property.PropertyType == typeof(QuestionButtons))
        .Select(static property => (property.Name, (QuestionButtons)property.GetValue(null)!));

    /// <summary>Every dialog, each page or mode of one on its own.</summary>
    public static IReadOnlyList<(string Name, Func<Window, Dialog> Make)> Dialogs { get; } = [
        ("Find", static parent => new FindDialog(parent)),
        ("Replace", static parent => {
            FindDialog dialog = new(parent);
            dialog.SetMode(isReplace: true);
            return dialog;
        }),
        ("Go to Line", static parent => new GoToLineDialog(parent, new LineMap("a\nb"), 1, new CapturingAnnouncer(), static _ => { })),
        ("New File", static parent => new NameDialog(parent, _("New File"), "a.txt", new CapturingAnnouncer(), static _ => null)),
        ("Change Language", static parent => new LanguageDialog(parent, Grammars.Languages, null, new CapturingAnnouncer())),
        ("Go to File", static parent => new QuickOpenDialog(
            parent,
            null,
            [new FilterListItem("a.txt", @"C:\src")],
            isListing: false,
            "a.txt",
            new CapturingAnnouncer()
        )),
        ("Command Palette", static parent => new CommandPaletteDialog(
            parent,
            [new AppCommand { Id = CommandId.Save, Menu = CommandMenu.File, Group = 0, Label = _("&Save"), Run = static () => { } }],
            new CapturingAnnouncer()
        )),
        ("Encoding", static parent => new EncodingDialog(parent, _("Save with Encoding"), EncodingDialog.ChoicesFor(true), null)),
        ("Update", static parent => new UpdateDialog(
            parent,
            new FakeUpdateService { NeedsAdministrator = true },
            FakeUpdateService.UpdateTo(),
            "1.0.0.33",
            static _ => Task.FromResult(InstallOutcome.NotStarted),
            new CapturingAnnouncer()
        )),
        ("Update, downloading", static parent => {
            UpdateDialog dialog = new(
                parent,
                new FakeUpdateService { Download = static (_, _) => new TaskCompletionSource<DownloadedUpdate?>().Task },
                FakeUpdateService.UpdateTo(),
                "1.0.0.33",
                static _ => Task.FromResult(InstallOutcome.NotStarted),
                new CapturingAnnouncer()
            );
            var installing = dialog.InstallAsync();
            return installing.IsCompleted ? throw new InvalidOperationException("The download has ended.") : dialog;
        }),
        ("Opening", static parent => new OpeningDialog(parent, "dump.sql", 40)),
        ("Settings, General", static parent => Settings(parent, static dialog => dialog.General)),
        ("Settings, Editor", static parent => Settings(parent, static dialog => dialog.Editor)),
        ("Settings, Appearance", static parent => Settings(parent, static dialog => dialog.Appearance)),
        ("Settings, Files", static parent => Settings(parent, static dialog => dialog.Files)),
        ("Settings, File Associations", static parent => Settings(parent, static dialog => dialog.Associations)),
        ("Settings, File Associations, not installed", static parent =>
            Settings(parent, static dialog => dialog.Associations, InstallationScope.None)),
    ];

    /// <summary>
    /// What posts each notification with actions, but the update's, which <see cref="WithMainWindow"/> posts.
    /// </summary>
    private static IReadOnlyList<(string Name, Action<MainWindow> Post)> OtherNotifications { get; } = [
        ("Ripgrep missing", static window => window.RipgrepController.TellMissing(window)),
        ("File not reloaded", static window => window.DiskWatcher.TellOutdated(window.Page, isTooLarge: true)),
        ("Ripgrep not downloaded", static window => window.RipgrepController.TellFailed(ToolDownloadError.Connection)),
    ];

    /// <summary>
    /// Runs <paramref name="body"/> with a main window, its side bar and its panel shown in it, and an update in the
    /// panel, so the controls of the Notifications page are there with the rest.
    /// </summary>
    public static void WithMainWindow(Action<MainWindow> body) {
        var window = MainWindowBuilder.Build();
        try {
            window.Splitter.ShowPane();
            window.PanelSplitter.ShowPane();
            // A notification with actions, whose buttons are there with the rest.
            new UpdateController(new FakeUpdateService(), window.Settings, window.Notifications).Offer(FakeUpdateService.UpdateTo());
            body(window);
        } finally {
            window.Destroy();
        }
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a main window that has the search page in its panel, each of its texts shown.
    /// </summary>
    public static void WithSearchPage(Action<MainWindow> body) => WithMainWindow(window => {
        window.BottomPane.Select(SearchPane.PageName);
        window.SearchPane.ShowProblem(_("Type what to search for."));
        window.SearchPane.ShowStatus(_("Searching..."));
        window.SearchPane.ShowNote(_("Unsaved changes may have moved results."));
        body(window);
    });

    /// <summary>Runs <paramref name="body"/> with each of <see cref="Dialogs"/>.</summary>
    public static void WithDialogs(Action<string, Dialog> body) {
        Frame parent = new(null, nameof(WindowCatalog));
        try {
            foreach (var (name, make) in Dialogs) {
                using var dialog = make(parent);
                body(name, dialog);
            }
        } finally {
            parent.Destroy();
        }
    }

    /// <summary>The labels of every menu, window and question, a level each.</summary>
    public static IReadOnlyList<LabelLevel> ReadLevels() {
        List<LabelLevel> levels = [];
        WithMainWindow(window => {
            var bar = window.MenuBar!;
            string[] titles = [.. Enumerable.Range(0, bar.Menus.Count).Select(bar.GetMenuLabel)];
            // A control with a menu's letter would take Alt and that letter from the menu bar.
            var controls = ReadControls("Main window", window);
            levels.Add(new LabelLevel("Main window", [.. titles, .. controls.Labels], [.. titles, .. controls.Required]));
            foreach (var (title, menu) in titles.Zip(bar.Menus)) {
                AddMenu(levels, title, menu);
            }

            using var explorer = window.ExplorerMenu.Build();
            AddMenu(levels, "Explorer's context menu", explorer);
            using var editor = window.Tabs.Current!.EditorContextMenu!.Build();
            AddMenu(levels, "Editor's context menu", editor);
            using var notifications = window.NotificationsPane.BuildMenu();
            AddMenu(levels, "Notifications' context menu", notifications);
            // The buttons of the other notifications, which take the place of the first one's.
            foreach (var (name, post) in OtherNotifications) {
                window.Notifications.Clear(window);
                post(window);
                var page = ReadControls(name, window);
                levels.Add(new LabelLevel(name, [.. titles, .. page.Labels], [.. titles, .. page.Required]));
                using var menu = window.NotificationsPane.BuildMenu();
                AddMenu(levels, $"{name}, context menu", menu);
            }
        });
        WithSearchPage(window => {
            var bar = window.MenuBar!;
            string[] titles = [.. Enumerable.Range(0, bar.Menus.Count).Select(bar.GetMenuLabel)];
            var controls = ReadControls("Search page", window);
            levels.Add(new LabelLevel("Search page", [.. titles, .. controls.Labels], [.. titles, .. controls.Required]));
        });
        WithSearchPage(window => {
            window.SearchPane.ShowSearching(true);
            var bar = window.MenuBar!;
            string[] titles = [.. Enumerable.Range(0, bar.Menus.Count).Select(bar.GetMenuLabel)];
            var controls = ReadControls("Search page, searching", window);
            levels.Add(new LabelLevel("Search page, searching", [.. titles, .. controls.Labels], [.. titles, .. controls.Required]));
        });
        WithDialogs((name, dialog) => levels.Add(ReadControls(name, dialog)));
        levels.AddRange(Questions.Select(static question => new LabelLevel(
            $"Question {question.Name}",
            question.Buttons.Labels,
            // Cancel has none, as Windows' own: Escape presses it.
            [.. question.Buttons.Labels.Where(static label => label != _("Cancel"))]
        )));
        return levels;
    }

    /// <summary>Every control in <paramref name="parent"/> as it would show, a hidden one left out with all it holds.</summary>
    public static IEnumerable<Window> Visible(Window parent) => parent.Children
        .Where(static child => child is not (LiveRegion or TopLevelWindow) && child.IsShown)
        .SelectMany(static child => Visible(child).Prepend(child));

    private static SettingsDialog Settings(
        Window parent,
        Func<SettingsDialog, SettingsPanel> page,
        InstallationScope installation = InstallationScope.User
    ) {
        var folders = TestFolders.ForRun();
        ThemeCatalog themes = new(Grammars, folders.Themes);
        AssociationService associations = new(new FakeAssociationRegistry(), installation);
        SettingsDialog dialog = new(parent, new SettingsService(folders), themes, associations, new CapturingAnnouncer());
        dialog.ShowPage(page(dialog));
        return dialog;
    }

    private static LabelLevel ReadControls(string name, Window window) {
        var controls = Visible(window)
            .Where(static control => control is StaticText or StaticBox or Button or CheckBox or RadioButton)
            .ToList();
        return new LabelLevel(
            name,
            [.. controls.Select(static control => control.Label)],
            [
                .. controls.Where(static control => control is Button or CheckBox or RadioButton && !IsStockWithoutMnemonic(control))
                    .Select(static control => control.Label),
            ]
        );
    }

    /// <summary>Whether it's OK or Cancel, whose labels wxWidgets writes, on Windows with no mnemonic.</summary>
    private static bool IsStockWithoutMnemonic(Window control) =>
        control.Id is StandardId.Ok or StandardId.Cancel && !control.Label.Contains('&', StringComparison.Ordinal);

    /// <summary>Adds <paramref name="menu"/>'s level, then its submenus'.</summary>
    private static void AddMenu(List<LabelLevel> levels, string name, Menu menu) {
        var items = menu.Items.Where(static item => !item.IsSeparator).ToList();
        levels.Add(new LabelLevel(
            name,
            [.. items.Select(static item => item.Label)],
            // The themes are too many for a letter each.
            [.. items.Where(static item => item.Id < ThemeMenu.FirstThemeId).Select(static item => item.Label)]
        ));
        foreach (var item in items) {
            if (item.SubMenu is { } submenu) {
                AddMenu(levels, item.Label, submenu);
            }
        }
    }
}
