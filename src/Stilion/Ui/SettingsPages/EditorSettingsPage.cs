using System.Globalization;
using Oire.Stilion.Engine.Utils.Constants;
using Oire.Stilion.Services.Configuration;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>
/// The Editor page of Settings: the font, read in a field before the button that changes it through
/// Windows' font dialog, which lists fixed-width faces alone; whether new tabs wrap long lines; and
/// the size of the largest file that's colored, in megabytes.
/// </summary>
internal sealed class EditorSettingsPage: SettingsPanel {
    /// <summary>The smallest font size the font dialog offers, in points.</summary>
    internal const int MinimumFontSize = 6;

    /// <summary>The largest font size the font dialog offers, in points.</summary>
    internal const int MaximumFontSize = 72;

    /// <summary>The largest file that can be colored, in megabytes: the largest that opens without asking first.</summary>
    internal const int MaximumLargeFileLimit = FileLimit.UnaskedMegabytes;

    /// <summary>The font field's smallest width, in device-independent pixels.</summary>
    private const int FontFieldWidth = 240;

    private EditorFont? chosenFont;

    /// <summary>Creates the page in <paramref name="parent"/>, showing <paramref name="settings"/>.</summary>
    public EditorSettingsPage(Window parent, EditorSettings settings) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);

        // The font the editor shows, the fallback face when the settings' isn't installed.
        ShownFont = EditorFont.From(settings);
        FontLabel = AddLabel(_("&Font:"));
        FontField = new TextCtrl(this, Describe(ShownFont), style: TextCtrlStyle.ReadOnly);
        // wxWidgets leaves a read-only single-line field out of Tab's order unless it's asked in
        // (wxTextCtrl::AcceptsFocusFromKeyboard), and a screen reader user must reach the value.
        FontField.EnableFocusFromKeyboard();
        ClipboardHandler.AttachToField(FontField);
        // After the field, so the field is read before the button that changes it.
        FontButton = new Button(this, _("C&hange Font..."));
        FontButton.Click += (_, _) => ChangeFont();
        BoxSizer fontRow = new(Orientation.Horizontal);
        fontRow.Add(FontField, new SizerFlags(1).CenterVertical().Border(Direction.Right, Gap));
        fontRow.Add(FontButton, new SizerFlags().CenterVertical());
        AddRow(fontRow);

        WordWrap = new CheckBox(this, _("&Wrap long lines in new tabs")) { IsChecked = settings.WordWrap };
        AddLabeled(WordWrap);

        // TRANSLATORS: {0} is the largest size a file can have and open, in megabytes.
        LimitLabel = AddLabel(_("&Color files up to this size, in megabytes, 1 to {0}:", MaximumLargeFileLimit));
        Limit = new TextCtrl(this, settings.LargeFileLimitMegabytes.ToString(CultureInfo.CurrentCulture));
        ClipboardHandler.AttachToField(Limit);
        AddField(Limit);
        FontField.MinSize = new Size(FromDip(FontFieldWidth), -1);
        ChooseFont = AskForFont;
        Finish();
    }

    /// <inheritdoc/>
    public override string Title =>
        // TRANSLATORS: A page of Settings.
        _("Editor");

    /// <summary>The font the page shows: the editor's when it opened, then the one chosen.</summary>
    internal EditorFont ShownFont { get; private set; }

    /// <summary>The label of <see cref="FontField"/>.</summary>
    internal StaticText FontLabel { get; }

    /// <summary>The font, read-only, such as "Cascadia Mono, 11 points".</summary>
    internal TextCtrl FontField { get; }

    /// <summary>Change Font: Windows' font dialog.</summary>
    internal Button FontButton { get; }

    /// <summary>Whether new tabs wrap long lines.</summary>
    internal CheckBox WordWrap { get; }

    /// <summary>The label of <see cref="Limit"/>.</summary>
    internal StaticText LimitLabel { get; }

    /// <summary>The size of the largest file colored, in megabytes.</summary>
    internal TextCtrl Limit { get; }

    /// <summary>
    /// Asks for a font, the one shown selected, and gives the choice, or null when the user canceled;
    /// tests replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<EditorFont, EditorFont?> ChooseFont { get; set; }

    /// <summary>What the font field says of <paramref name="font"/>: its face and its size.</summary>
    internal static string Describe(EditorFont font) {
        ArgumentNullException.ThrowIfNull(font);

        // TRANSLATORS: {0} is a font's face, {1} its size in points.
        return _n("{0}, {1} point", "{0}, {1} points", font.Size, font.FaceName, font.Size);
    }

    /// <summary>Change Font: asks for a font, and shows the one chosen in the field. The focus stays on the button.</summary>
    internal void ChangeFont() {
        if (ChooseFont(ShownFont) is { } font) {
            chosenFont = font;
            ShownFont = font;
            FontField.ChangeValue(Describe(font));
        }
    }

    /// <inheritdoc/>
    public override FieldError? Check() {
        var text = Limit.Value.Trim();
        if (!Int32.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var limit)) {
            return new FieldError(
                Limit,
                // TRANSLATORS: {0} is the largest size a file can have and open, in megabytes.
                _(
                    "Type the size of files to color as a whole number of megabytes, from 1 to {0}.",
                    MaximumLargeFileLimit
                )
            );
        }

        if (limit < 1 || limit > MaximumLargeFileLimit) {
            return new FieldError(
                Limit,
                // TRANSLATORS: {0} is the size typed, {1} the largest a file can have and open, in megabytes.
                _("Files of {0} megabytes can't be colored. Type a size from 1 to {1}.", limit, MaximumLargeFileLimit)
            );
        }

        return null;
    }

    /// <inheritdoc/>
    public override AppSettings WriteTo(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);

        var limit = Int32.Parse(Limit.Value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture);
        // A face the settings name stays, though it isn't installed, until another is chosen.
        return settings with {
            Editor = settings.Editor with {
                FontFace = chosenFont?.FaceName ?? settings.Editor.FontFace,
                FontSize = chosenFont?.Size ?? settings.Editor.FontSize,
                WordWrap = WordWrap.IsChecked,
                LargeFileLimitMegabytes = limit,
            },
        };
    }

    /// <summary>Windows' font dialog, listing fixed-width faces alone, with no effects or color.</summary>
    internal EditorFont? AskForFont(EditorFont current) {
        FontData data = new() {
            InitialFont = new Font(
                current.Size,
                FontFamily.Teletype,
                FontStyle.Normal,
                FontWeight.Normal,
                false,
                current.FaceName,
                FontEncoding.Default
            ),
            RestrictSelection = FontRestriction.FixedPitch,
            ShowEffects = false,
            AllowSymbols = false,
        };
        data.SetRange(MinimumFontSize, MaximumFontSize);
        using FontDialog dialog = new(this, data);
        if (dialog.ShowModal() != StandardId.Ok || dialog.FontData?.ChosenFont is not { } chosen
            || String.IsNullOrWhiteSpace(chosen.FaceName)) {
            return null;
        }

        return new EditorFont(chosen.FaceName, Math.Clamp(chosen.PointSize, MinimumFontSize, MaximumFontSize));
    }
}
