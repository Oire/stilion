using Oire.Stilion.Engine.Text;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Asks for an encoding, for File, Reopen with Encoding and Save with Encoding: a labeled list of
/// encodings, UTF-8 first, the document's own selected, with OK and Cancel. Enter, or a double
/// click, chooses; Escape cancels.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class EncodingDialog: Dialog {
    /// <summary>The list's smallest size, in device-independent pixels, so a dozen encodings show at once.</summary>
    private static readonly Size ListSize = new(280, 260);

    /// <summary>
    /// The legacy code pages listed after the Unicode encodings, each with the script or the
    /// languages it's for, Windows' own first, then ISO, DOS, East Asian and Mac ones.
    /// </summary>
    private static readonly (int CodePage, Func<string> Description)[] LegacyCodePages = [
        (1250, () => _p("encoding", "Central European")),
        (1251, () => _p("encoding", "Cyrillic")),
        (1252, () => _p("encoding", "Western European")),
        (1253, () => _p("encoding", "Greek")),
        (1254, () => _p("encoding", "Turkish")),
        (1255, () => _p("encoding", "Hebrew")),
        (1256, () => _p("encoding", "Arabic")),
        (1257, () => _p("encoding", "Baltic")),
        (1258, () => _p("encoding", "Vietnamese")),
        (874, () => _p("encoding", "Thai")),
        (28592, () => _p("encoding", "Central European")),
        (28595, () => _p("encoding", "Cyrillic")),
        (28597, () => _p("encoding", "Greek")),
        (28605, () => _p("encoding", "Western European")),
        (20866, () => _p("encoding", "Russian")),
        (21866, () => _p("encoding", "Ukrainian")),
        (866, () => _p("encoding", "Cyrillic, DOS")),
        (437, () => _p("encoding", "English, DOS")),
        (850, () => _p("encoding", "Western European, DOS")),
        (932, () => _p("encoding", "Japanese")),
        (51932, () => _p("encoding", "Japanese")),
        (936, () => _p("encoding", "Simplified Chinese")),
        (54936, () => _p("encoding", "Simplified Chinese")),
        (950, () => _p("encoding", "Traditional Chinese")),
        (949, () => _p("encoding", "Korean")),
        (10000, () => _p("encoding", "Western European, Mac")),
    ];

    /// <summary>
    /// Creates the dialog over <paramref name="parent"/>, listing <paramref name="choices"/> with
    /// <paramref name="current"/> selected, or the first when it isn't one of them.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="title">Its title: the command's name, such as "Reopen with Encoding".</param>
    /// <param name="choices">The encodings to list, in order.</param>
    /// <param name="current">The encoding selected at first.</param>
    public EncodingDialog(Window parent, string title, IReadOnlyList<EncodingChoice> choices, EncodingChoice? current)
        : base(parent, title) {
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Count == 0) {
            throw new ArgumentException("There's no encoding to choose.", nameof(choices));
        }

        Choices = choices;
        // The label first: a control takes its accessible name from the StaticText just before it.
        StaticText label = new(this, _("&Encoding:"));
        List = new ListBox(this, choices.Select(choice => choice.Name), style: ListBoxStyle.Single);
        List.AccessibleName = _("Encoding");
        List.MinSize = FromDip(ListSize);
        var index = current is null ? -1 : IndexOf(choices, current);
        List.SelectedIndex = index >= 0 ? index : 0;
        List.EnsureVisible(List.SelectedIndex);
        List.ItemDoubleClicked += (_, _) => EndModal(StandardId.Ok);

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(label, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(List, new SizerFlags(1).Expand().Border(Direction.All, border));
        sizer.Add(
            CreateStdDialogButtonSizer(DialogButtons.Ok | DialogButtons.Cancel),
            new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, border)
        );
        Sizer = sizer;
        Fit();
        CenterOnParent();
        List.SetFocus();
    }

    /// <summary>The encodings listed, in order.</summary>
    internal IReadOnlyList<EncodingChoice> Choices { get; }

    /// <summary>The list of encodings.</summary>
    internal ListBox List { get; }

    /// <summary>The encoding selected, or null when none is.</summary>
    public EncodingChoice? Chosen => List.SelectedIndex is var index and >= 0 && index < Choices.Count ? Choices[index] : null;

    /// <summary>
    /// Asks for an encoding over <paramref name="parent"/>, with <paramref name="current"/>'s
    /// selected, and waits for the answer.
    /// </summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="title">Its title: the command's name.</param>
    /// <param name="withByteOrderMarks">
    /// Whether UTF-8 with a byte order mark is listed apart from UTF-8, to save in; reading finds the
    /// mark on its own.
    /// </param>
    /// <param name="current">The document's format, whose encoding is selected at first.</param>
    /// <returns>The encoding chosen, or null when the user canceled.</returns>
    public static EncodingChoice? Ask(Window parent, string title, bool withByteOrderMarks, TextFileFormat current) {
        ArgumentNullException.ThrowIfNull(current);

        var choices = ChoicesFor(withByteOrderMarks);
        using EncodingDialog dialog = new(parent, title, choices, ChoiceOf(choices, current));
        return dialog.ShowModal() == StandardId.Ok ? dialog.Chosen : null;
    }

    /// <summary>
    /// The encodings listed: UTF-8, UTF-8 with BOM when <paramref name="withByteOrderMarks"/>, UTF-16
    /// LE and BE, each with its byte order mark, then the legacy code pages .NET has, each named as
    /// the status bar names it, with what it's for.
    /// </summary>
    internal static IReadOnlyList<EncodingChoice> ChoicesFor(bool withByteOrderMarks) {
        List<EncodingChoice> choices = [new("UTF-8", CodePage.Utf8, false)];
        if (withByteOrderMarks) {
            // TRANSLATORS: An encoding's name: BOM, the byte order mark, stays as it is.
            choices.Add(new EncodingChoice(_("UTF-8 with BOM"), CodePage.Utf8, true));
        }

        choices.Add(new EncodingChoice("UTF-16 LE", CodePage.Utf16LittleEndian, true));
        choices.Add(new EncodingChoice("UTF-16 BE", CodePage.Utf16BigEndian, true));
        foreach (var (codePage, description) in LegacyCodePages) {
            var name = FormatNames.OfEncoding(new TextFileFormat(codePage, false, LineEnding.Lf));
            // TRANSLATORS: {0} is an encoding, such as Windows-1251, {1} what it's for, such as Cyrillic.
            choices.Add(new EncodingChoice(_("{0}, {1}", name, description()), codePage, false));
        }

        return choices;
    }

    /// <summary>
    /// The choice of <paramref name="choices"/> for <paramref name="format"/>'s encoding: its code page,
    /// and its byte order mark where UTF-8 is listed with and without one; null when none is.
    /// </summary>
    internal static EncodingChoice? ChoiceOf(IReadOnlyList<EncodingChoice> choices, TextFileFormat format) {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(format);

        return choices.FirstOrDefault(choice => choice.CodePage == format.CodePage
                && (choice.HasByteOrderMark == format.HasByteOrderMark || choice.CodePage != CodePage.Utf8))
            ?? choices.FirstOrDefault(choice => choice.CodePage == format.CodePage);
    }

    private static int IndexOf(IReadOnlyList<EncodingChoice> choices, EncodingChoice choice) {
        for (var i = 0; i < choices.Count; i++) {
            if (choices[i] == choice) {
                return i;
            }
        }

        return -1;
    }
}
