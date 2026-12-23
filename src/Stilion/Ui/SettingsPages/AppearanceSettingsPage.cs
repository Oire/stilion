using Oire.Stilion.Coloring;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// The Appearance page of Settings: whether the theme follows Windows, with the light and the dark
/// theme it takes, or stays one theme, and Import Theme, which imports a VS Code theme into the
/// themes folder and lists it in the three fields at once.
/// </summary>
/// <remarks>
/// The two choices come first, together, so the arrow keys go from one to the other, then the theme
/// fields, those the choice doesn't use disabled. A theme the settings name that no theme has, an
/// imported one whose file went, shows as the default the editor shows in its place, and is kept
/// unless another is chosen.
/// </remarks>
internal sealed class AppearanceSettingsPage: SettingsPanel {
    private readonly ThemeCatalog themes;
    private readonly IAnnouncer announcer;
    private readonly ILogger logger = Log.ForContext<AppearanceSettingsPage>();
    private readonly ThemeField light;
    private readonly ThemeField dark;
    private readonly ThemeField fixedTheme;

    /// <summary>Creates the page in <paramref name="parent"/>, showing <paramref name="settings"/>.</summary>
    /// <param name="parent">The dialog's list of pages.</param>
    /// <param name="settings">The appearance settings shown.</param>
    /// <param name="themes">The themes listed, which Import Theme imports into.</param>
    /// <param name="announcer">Says which themes Import Theme imported.</param>
    public AppearanceSettingsPage(Window parent, AppearanceSettings settings, ThemeCatalog themes, IAnnouncer announcer)
        : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(announcer);

        this.themes = themes;
        this.announcer = announcer;
        FollowWindows = new RadioButton(
            this,
            _("&Follow Windows: the light or the dark theme, whichever Windows uses"),
            style: RadioButtonStyle.Group
        );
        AddLabeled(FollowWindows);
        // TRANSLATORS: The other choice is Follow Windows.
        OneTheme = new RadioButton(this, _("Always &use one theme"));
        AddLabeled(OneTheme);
        FollowWindows.IsChecked = settings.ThemeMode == ThemeMode.FollowWindows;
        OneTheme.IsChecked = settings.ThemeMode == ThemeMode.Fixed;
        FollowWindows.Selected += (_, _) => ShowEnabled();
        OneTheme.Selected += (_, _) => ShowEnabled();

        LightLabel = AddLabel(_("&Light theme:"));
        light = new ThemeField(new Choice(this, []), settings.LightTheme, AppearanceSettings.DefaultLightTheme);
        AddField(light.Choice);
        DarkLabel = AddLabel(_("&Dark theme:"));
        dark = new ThemeField(new Choice(this, []), settings.DarkTheme, AppearanceSettings.DefaultDarkTheme);
        AddField(dark.Choice);
        FixedLabel = AddLabel(_("&Theme:"));
        fixedTheme = new ThemeField(new Choice(this, []), settings.FixedTheme, AppearanceSettings.DefaultDarkTheme);
        AddField(fixedTheme.Choice);
        foreach (var field in Fields) {
            TextDirection.ReadLeftToRight(field.Choice);
            field.List(themes.Themes);
        }

        ImportButton = new Button(this, _("&Import Theme...")) { IsEnabled = themes.CanImport };
        ImportButton.Click += (_, _) => Import();
        AddLabeled(ImportButton);
        ShowError = message => MessageBox.Show(
            message,
            _("Settings"),
            MessageDialogStyle.Ok | MessageDialogStyle.IconError,
            this
        );
        ShowEnabled();
        Finish();
    }

    /// <inheritdoc/>
    public override string Title =>
        // TRANSLATORS: A page of Settings.
        _("Appearance");

    /// <summary>The theme follows Windows: light, dark, or the system's colors in high contrast.</summary>
    internal RadioButton FollowWindows { get; }

    /// <summary>The theme is always <see cref="FixedTheme"/>.</summary>
    internal RadioButton OneTheme { get; }

    /// <summary>The label of <see cref="LightTheme"/>.</summary>
    internal StaticText LightLabel { get; }

    /// <summary>The theme while Windows is light, enabled while the theme follows Windows.</summary>
    internal Choice LightTheme => light.Choice;

    /// <summary>The label of <see cref="DarkTheme"/>.</summary>
    internal StaticText DarkLabel { get; }

    /// <summary>The theme while Windows is dark, enabled while the theme follows Windows.</summary>
    internal Choice DarkTheme => dark.Choice;

    /// <summary>The label of <see cref="FixedTheme"/>.</summary>
    internal StaticText FixedLabel { get; }

    /// <summary>The one theme, enabled while the theme doesn't follow Windows.</summary>
    internal Choice FixedTheme => fixedTheme.Choice;

    /// <summary>Import Theme: a VS Code theme file or extension package into the themes folder.</summary>
    internal Button ImportButton { get; }

    /// <summary>Whether Import Theme imported a theme, so View, Theme lists it.</summary>
    internal bool HasImported { get; private set; }

    /// <summary>
    /// Asks for a VS Code theme file or extension package to import, and gives its path, or null when
    /// the user canceled; the window sets it, and tests replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<string?> ChooseThemeFile { get; set; } = static () => null;

    /// <summary>Tells the user a theme couldn't be imported; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    private ThemeField[] Fields => [light, dark, fixedTheme];

    /// <inheritdoc/>
    public override AppSettings WriteTo(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);

        return settings with {
            Appearance = settings.Appearance with {
                ThemeMode = OneTheme.IsChecked ? ThemeMode.Fixed : ThemeMode.FollowWindows,
                LightTheme = light.Setting,
                DarkTheme = dark.Setting,
                FixedTheme = fixedTheme.Setting,
            },
        };
    }

    /// <summary>
    /// Import Theme: asks for a VS Code theme file or extension package, imports its themes, lists
    /// them in the theme fields, each keeping its choice, and says which were imported, or why none
    /// was. The focus stays on the button.
    /// </summary>
    internal void Import() {
        if (ChooseThemeFile() is not { } path) {
            return;
        }

        try {
            var names = themes.Import(path);
            HasImported = true;
            foreach (var field in Fields) {
                field.List(themes.Themes);
            }

            // TRANSLATORS: {0} is a theme's name or a programming language's, or several with commas between them.
            announcer.Announce(_("Imported {0}.", RightToLeftText.Join(names)), AnnouncementPriority.Medium);
        } catch (InvalidDataException error) {
            logger.Warning(error, "Unable to import the theme {Path}", path);
            ShowError(error.Message);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Unable to import the theme {Path}", path);
            // TRANSLATORS: {0} is a sentence that says why.
            ShowError(_("Stilion couldn't import the theme. {0}", FailureMessages.Reason(error)));
        }
    }

    /// <summary>Enables the light and dark fields while the theme follows Windows, and the one theme's otherwise.</summary>
    private void ShowEnabled() {
        var isFollowing = !OneTheme.IsChecked;
        LightTheme.IsEnabled = isFollowing;
        DarkTheme.IsEnabled = isFollowing;
        FixedTheme.IsEnabled = !isFollowing;
    }
}
