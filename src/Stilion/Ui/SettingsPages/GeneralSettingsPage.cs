using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Utils;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// The General page of Settings: the interface language, "System" first, which follows Windows'
/// display language, then English and every language whose catalog is embedded
/// (<see cref="InterfaceLanguages"/>), with a note that a new one applies at the next start; the
/// order Ctrl+Tab goes through the tabs in; whether Windows notifications show while another
/// application is in use; and whether Stilion looks for updates by itself.
/// </summary>
internal sealed class GeneralSettingsPage: SettingsPanel {
    /// <summary>The orders, as the Ctrl+Tab field lists them.</summary>
    private static readonly CtrlTabOrder[] Orders = [CtrlTabOrder.MostRecentlyUsed, CtrlTabOrder.TabOrder];

    /// <summary>The settings' values, as the language field lists them: Windows' display language first.</summary>
    private readonly List<string> languages = [GeneralSettings.SystemLanguage, .. InterfaceLanguages.Codes];

    private readonly string shownLanguage;
    private readonly int shownLanguageIndex;

    /// <summary>
    /// Creates the page in <paramref name="parent"/>, showing <paramref name="settings"/>,
    /// <paramref name="notifications"/> and <paramref name="updates"/>.
    /// </summary>
    public GeneralSettingsPage(
        Window parent,
        GeneralSettings settings,
        NotificationSettings notifications,
        UpdateSettings updates
    ) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(updates);

        // TRANSLATORS: The language of Stilion's own text, such as English.
        LanguageLabel = AddLabel(_("Interface &language:"));
        // TRANSLATORS: The first interface language in Settings: whichever language Windows is in.
        Language = new Choice(this, [_("System"), .. InterfaceLanguages.Codes.Select(InterfaceLanguages.NativeName)]);
        AddField(Language);
        // A language Stilion has no catalog for shows as System, which it falls back to, and is kept
        // unless another is chosen.
        shownLanguage = settings.InterfaceLanguage;
        shownLanguageIndex = InterfaceLanguages.Resolve(settings.InterfaceLanguage) is { } code
            ? languages.IndexOf(code)
            : 0;
        Language.SelectedIndex = shownLanguageIndex;
        LanguageNote = AddNote(RestartNote);

        // TRANSLATORS: In what order Ctrl+Tab goes through the open tabs; {0} is Ctrl+Tab.
        OrderLabel = AddLabel(_("{0} &order:", KeyNames.Show("Ctrl+Tab")));
        // TRANSLATORS: The two choices for the Ctrl+Tab order.
        Order = new Choice(this, [_("The most recently used tab first"), _("The order the tabs are shown in")]);
        AddField(Order);
        Order.SelectedIndex = Math.Max(0, Array.IndexOf(Orders, settings.CtrlTabOrder));

        // TRANSLATORS: The notifications Windows shows in a corner of the screen; active is the window in use.
        Toasts = new CheckBox(this, _("Show &Windows notifications when Stilion isn't active")) {
            IsChecked = notifications.Toasts,
        };
        AddLabeled(Toasts);
        // TRANSLATORS: A check box: Stilion looks for a new version of itself once a day.
        Updates = new CheckBox(this, _("Check for &updates every day")) { IsChecked = updates.CheckAutomatically };
        AddLabeled(Updates);
        Finish();
    }

    /// <summary>What the General page and its note say: a new language applies at the next start.</summary>
    internal static string RestartNote => _("A new language applies the next time Stilion starts.");

    /// <inheritdoc/>
    public override string Title =>
        // TRANSLATORS: A page of Settings.
        _("General");

    /// <summary>The label of <see cref="Language"/>.</summary>
    internal StaticText LanguageLabel { get; }

    /// <summary>The interface language: System, English, and the languages with a catalog.</summary>
    internal Choice Language { get; }

    /// <summary>The note after <see cref="Language"/>: a new language applies at the next start.</summary>
    internal StaticText LanguageNote { get; }

    /// <summary>The label of <see cref="Order"/>.</summary>
    internal StaticText OrderLabel { get; }

    /// <summary>The order Ctrl+Tab goes through the tabs in.</summary>
    internal Choice Order { get; }

    /// <summary>Whether Windows notifications show while another application is in use.</summary>
    internal CheckBox Toasts { get; }

    /// <summary>Whether Stilion looks for a new version by itself, once a day.</summary>
    internal CheckBox Updates { get; }

    /// <summary>The language chosen, as the settings keep it: empty for System, or a code such as <c>en</c>.</summary>
    internal string LanguageSetting => Language.SelectedIndex == shownLanguageIndex
        ? shownLanguage
        : languages[Math.Clamp(Language.SelectedIndex, 0, languages.Count - 1)];

    /// <inheritdoc/>
    public override AppSettings WriteTo(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);

        return settings with {
            General = settings.General with {
                InterfaceLanguage = LanguageSetting,
                CtrlTabOrder = Orders[Math.Clamp(Order.SelectedIndex, 0, Orders.Length - 1)],
            },
            Notifications = settings.Notifications with { Toasts = Toasts.IsChecked },
            Updates = settings.Updates with { CheckAutomatically = Updates.IsChecked },
        };
    }
}
