using System.Globalization;
using Oire.Stilion.Services.Configuration;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// The Files page of Settings: what the explorer, searches and Quick Open hide besides <c>.gitignore</c>, as git
/// patterns, one per line in a multi-line field; whether searches start as the user types; whether moving a file
/// or folder to the Recycle Bin asks first; and whether files save themselves, as VS Code's <c>files.autoSave</c>,
/// with the delay in milliseconds, a field enabled only while they save after a delay.
/// </summary>
internal sealed class FilesSettingsPage: SettingsPanel {
    /// <summary>How many lines the exclude field shows without scrolling.</summary>
    private const int ExcludeLines = 8;

    /// <summary>The modes, as the auto save field lists them.</summary>
    private static readonly AutoSaveMode[] Modes = [AutoSaveMode.Off, AutoSaveMode.AfterDelay, AutoSaveMode.OnFocusChange];

    /// <summary>Creates the page in <paramref name="parent"/>, showing <paramref name="settings"/>.</summary>
    public FilesSettingsPage(Window parent, FilesSettings settings) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);

        // TRANSLATORS: The files and folders to hide, in searches in a folder's files and Quick Open too. **/bin is an example, typed so in every language.
        ExcludesLabel = AddLabel(_("&Hide from the explorer and searches, one pattern per line, such as **/bin:"));
        Excludes = TextDirection.MakeLeftToRight(this, () => new TextCtrl(
            this,
            String.Join("\n", settings.Excludes),
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.DontWrap
        ));
        Excludes.MinSize = new Size(-1, GetTextExtent("X").Height * ExcludeLines + FromDip(8));
        ClipboardHandler.AttachToField(Excludes);
        AddField(Excludes, 1);
        // TRANSLATORS: A check box: a search in all the files of a folder starts while the user types what to search for.
        SearchAsYouType = new CheckBox(this, _("Search as &you type")) { IsChecked = settings.SearchAsYouType };
        AddLabeled(SearchAsYouType);
        ConfirmDelete = new CheckBox(this, _("As&k before moving files and folders to the Recycle Bin")) {
            IsChecked = settings.ConfirmDelete,
        };
        AddLabeled(ConfirmDelete);

        AutoSaveLabel = AddLabel(_("&Save files automatically:"));
        AutoSave = new Choice(this, [
            // TRANSLATORS: Files are never saved automatically.
            _("Off"),
            // TRANSLATORS: Files are saved automatically some time after the last change.
            _("After a delay"),
            // TRANSLATORS: Files are saved automatically when the user moves to another part of the window or
            // to another window.
            _("When the focus leaves the editor"),
        ]);
        AddField(AutoSave);
        AutoSave.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, settings.AutoSave));
        AutoSave.SelectionChanged += (_, _) => ShowEnabled();

        // TRANSLATORS: {0} and {1} are the shortest and the longest delay, in milliseconds.
        DelayLabel = AddLabel(_(
            "&Delay after the last change, in milliseconds, {0} to {1}:",
            FilesSettings.MinimumAutoSaveDelayMilliseconds,
            FilesSettings.MaximumAutoSaveDelayMilliseconds
        ));
        Delay = new TextCtrl(this, settings.AutoSaveDelayMilliseconds.ToString(CultureInfo.CurrentCulture));
        ClipboardHandler.AttachToField(Delay);
        AddField(Delay);
        ShowEnabled();
        Finish();
    }

    /// <inheritdoc/>
    public override string Title =>
        // TRANSLATORS: A page of Settings.
        _("Files");

    /// <summary>The label of <see cref="Excludes"/>.</summary>
    internal StaticText ExcludesLabel { get; }

    /// <summary>The exclude patterns, one per line.</summary>
    internal TextCtrl Excludes { get; }

    /// <summary>Whether a search in the folder's files starts as the user types.</summary>
    internal CheckBox SearchAsYouType { get; }

    /// <summary>Whether moving to the Recycle Bin asks first.</summary>
    internal CheckBox ConfirmDelete { get; }

    /// <summary>The label of <see cref="AutoSave"/>.</summary>
    internal StaticText AutoSaveLabel { get; }

    /// <summary>When files save themselves: Off, After a delay, or When the focus leaves the editor.</summary>
    internal Choice AutoSave { get; }

    /// <summary>The label of <see cref="Delay"/>.</summary>
    internal StaticText DelayLabel { get; }

    /// <summary>How long after the last change a file saves itself, in milliseconds.</summary>
    internal TextCtrl Delay { get; }

    /// <summary>The mode chosen.</summary>
    internal AutoSaveMode ChosenMode => Modes[Math.Clamp(AutoSave.SelectedIndex, 0, Modes.Length - 1)];

    /// <summary>The patterns in <paramref name="text"/>: each line's, trimmed, without empty lines.</summary>
    internal static List<string> SplitPatterns(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    /// <summary>Enables the delay field while files save after a delay, and only then.</summary>
    internal void ShowEnabled() => Delay.IsEnabled = ChosenMode == AutoSaveMode.AfterDelay;

    /// <inheritdoc/>
    public override FieldError? Check() {
        // Not used, so not in the way: the field is disabled then.
        if (ChosenMode != AutoSaveMode.AfterDelay) {
            return null;
        }

        var minimum = FilesSettings.MinimumAutoSaveDelayMilliseconds;
        var maximum = FilesSettings.MaximumAutoSaveDelayMilliseconds;
        if (ParseDelay() is not { } delay) {
            return new FieldError(
                Delay,
                // TRANSLATORS: {0} and {1} are the shortest and the longest delay, in milliseconds.
                _("Type the delay as a whole number of milliseconds, from {0} to {1}.", minimum, maximum)
            );
        }

        if (delay < minimum || delay > maximum) {
            return new FieldError(
                Delay,
                // TRANSLATORS: {0} is the delay typed, {1} and {2} the shortest and the longest, in milliseconds.
                _("A delay of {0} milliseconds can't be used. Type a delay from {1} to {2}.", delay, minimum, maximum)
            );
        }

        return null;
    }

    /// <inheritdoc/>
    public override AppSettings WriteTo(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);

        var mode = ChosenMode;
        // The delay typed when it's used, and checked; otherwise the one the settings hold, as it is.
        var delay = mode == AutoSaveMode.AfterDelay && ParseDelay() is { } typed
            ? typed
            : settings.Files.AutoSaveDelayMilliseconds;
        return settings with {
            Files = settings.Files with {
                Excludes = SplitPatterns(Excludes.Value),
                SearchAsYouType = SearchAsYouType.IsChecked,
                ConfirmDelete = ConfirmDelete.IsChecked,
                AutoSave = mode,
                AutoSaveDelayMilliseconds = delay,
            },
        };
    }

    /// <summary>The delay typed, a whole number, or null when it isn't one.</summary>
    private int? ParseDelay() =>
        Int32.TryParse(Delay.Value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var delay) ? delay : null;
}
