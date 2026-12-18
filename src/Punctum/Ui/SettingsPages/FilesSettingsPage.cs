using Oire.Punctum.Services.Configuration;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Punctum.Ui.SettingsPages;

/// <summary>
/// The Files page of Settings: what the explorer hides besides <c>.gitignore</c>, as git patterns,
/// one per line in a multi-line field, and whether moving a file or folder to the Recycle Bin asks
/// first.
/// </summary>
internal sealed class FilesSettingsPage: SettingsPanel {
    /// <summary>How many lines the exclude field shows without scrolling.</summary>
    private const int ExcludeLines = 8;

    /// <summary>Creates the page in <paramref name="parent"/>, showing <paramref name="settings"/>.</summary>
    public FilesSettingsPage(Window parent, FilesSettings settings) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);

        ExcludesLabel = AddLabel(_("&Hide in the explorer, one pattern per line, such as **/bin:"));
        Excludes = new TextCtrl(
            this,
            String.Join("\n", settings.Excludes),
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.DontWrap
        );
        Excludes.MinSize = new Size(-1, GetTextExtent("X").Height * ExcludeLines + FromDip(8));
        AddField(Excludes, 1);
        ConfirmDelete = new CheckBox(this, _("As&k before moving files and folders to the Recycle Bin")) {
            IsChecked = settings.ConfirmDelete,
        };
        AddLabeled(ConfirmDelete);
        Finish();
    }

    /// <inheritdoc/>
    public override string Title => _("Files");

    /// <summary>The label of <see cref="Excludes"/>.</summary>
    internal StaticText ExcludesLabel { get; }

    /// <summary>The exclude patterns, one per line.</summary>
    internal TextCtrl Excludes { get; }

    /// <summary>Whether moving to the Recycle Bin asks first.</summary>
    internal CheckBox ConfirmDelete { get; }

    /// <summary>The patterns in <paramref name="text"/>: each line's, trimmed, without empty lines.</summary>
    internal static List<string> SplitPatterns(string text) {
        ArgumentNullException.ThrowIfNull(text);

        return [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    /// <inheritdoc/>
    public override AppSettings WriteTo(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);

        return settings with {
            Files = settings.Files with {
                Excludes = SplitPatterns(Excludes.Value),
                ConfirmDelete = ConfirmDelete.IsChecked,
            },
        };
    }
}
