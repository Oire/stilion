using System.Globalization;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Search;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Go, Go to File, which is Quick Open: a <see cref="FilterListDialog"/> of files, found by any letters of their names in
/// order, each with its folder. A line, or a line and a column, may follow the name, as in <c>main.cs:12:5</c>; with no
/// name before it, the one item listed is that line of the current file, so what Enter does is always what is listed.
/// </summary>
/// <remarks>
/// The files may still be on their way (<see cref="ShowFiles"/>). When the user heard how many match before they were all
/// there, they hear it once more at the end, if it has changed. Every member must be called on the GUI thread.
/// </remarks>
internal sealed class QuickOpenDialog: FilterListDialog {
    /// <summary>What the item for a line of the current file stands for.</summary>
    private static readonly object CurrentFile = new();

    private readonly string? currentName;
    private bool isListing;

    /// <summary>Whether the number of matches was said while more files were to come.</summary>
    private bool isSaidEarly;

    /// <summary>Creates the dialog over <paramref name="parent"/>, listing <paramref name="files"/> in their order.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="workspace">The open folder, which its files' paths are relative to; null for none.</param>
    /// <param name="files">
    /// The files: those of the folder as <see cref="ProjectFileList.ItemOf"/> makes them, the others with their
    /// <see cref="QuickOpenFile"/>.
    /// </param>
    /// <param name="isListing">Whether more files are to come.</param>
    /// <param name="currentName">The name of the current document, null when none is open.</param>
    /// <param name="announcer">What says how many files match.</param>
    public QuickOpenDialog(
        Window parent,
        IWorkspace? workspace,
        IReadOnlyList<FilterListItem> files,
        bool isListing,
        string? currentName,
        IAnnouncer announcer
    ) : base(
        parent,
        new FilterListLabels(
            // TRANSLATORS: The title of the dialog that finds a file of the open folder by its name and opens it.
            _("Go to File"),
            // TRANSLATORS: The field over the list of files: only the files with these letters in their names are listed.
            _("&File name:"),
            // TRANSLATORS: The list of files to go to.
            _("F&iles:"),
            // TRANSLATORS: What the list of files to go to is called by a screen reader.
            _("Files")
        ),
        files,
        announcer,
        isLeftToRight: true
    ) {
        Folder = workspace;
        this.isListing = isListing;
        this.currentName = currentName;
    }

    /// <summary>The open folder whose files it lists; null for none.</summary>
    internal IWorkspace? Folder { get; }

    /// <summary>What the user chose, with the place typed after the name; null when nothing is selected.</summary>
    internal QuickOpenChoice? Chosen {
        get {
            if (ChosenItem is not { } item) {
                return null;
            }

            var query = QuickOpenQuery.Parse(Filter.Value);
            return new QuickOpenChoice(FileOf(item), query.Line, query.Column);
        }
    }

    /// <summary>
    /// Lists <paramref name="files"/> in place of the files, silently (<see cref="FilterListDialog.SetItems"/>).
    /// </summary>
    /// <param name="files">The files, which must not change after.</param>
    /// <param name="isListing">Whether more are to come still.</param>
    internal void ShowFiles(IReadOnlyList<FilterListItem> files, bool isListing) {
        this.isListing = isListing;
        SetItems(files);
        if (!isListing && isSaidEarly) {
            isSaidEarly = false;
            AnnounceResultAgain();
        }
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<FilterListItem> FindMatches(
        IReadOnlyList<FilterListItem> candidates,
        string filter,
        CancellationToken cancellationToken
    ) {
        var query = QuickOpenQuery.Parse(filter);
        if (!query.IsLineAlone) {
            // With no name yet, as for a colon alone, all of them.
            return base.FindMatches(candidates, query.Name, cancellationToken);
        }

        return currentName is null ? [] : [new FilterListItem(TextOf(currentName, query), Tag: CurrentFile)];
    }

    /// <inheritdoc/>
    protected override string DescribeResult() {
        if (QuickOpenQuery.Parse(Filter.Value) is { IsLineAlone: true, Line: { } line } && currentName is not null) {
            // TRANSLATORS: Said when only a line number is typed in the dialog that goes to a file: {0} is the line that
            // OK then goes to, {1} the name of the current file.
            return _("Line {0} of {1}.", line, currentName);
        }

        isSaidEarly = isListing;
        return base.DescribeResult();
    }

    /// <inheritdoc/>
    protected override string DescribeNoMatch() =>
        QuickOpenQuery.Parse(Filter.Value).IsLineAlone ? _("No file is open.")
        // TRANSLATORS: Said when no file listed so far has the letters typed, while Stilion still lists the folder's files.
        : isListing ? _("No matches so far. Stilion is still listing the files.")
        : base.DescribeNoMatch();

    /// <summary>The name of the current file with the place typed, as it would be typed, in every language.</summary>
    private static string TextOf(string name, QuickOpenQuery query) {
        var column = query.Column is { } number ? ":" + number.ToString(CultureInfo.InvariantCulture) : String.Empty;
        return $"{name}:{query.Line?.ToString(CultureInfo.InvariantCulture)}{column}";
    }

    /// <summary>The file <paramref name="item"/> stands for; null for the current one.</summary>
    private QuickOpenFile? FileOf(FilterListItem item) => item.Tag switch {
        QuickOpenFile file => file,
        string path when Folder is { } folder => new QuickOpenFile(folder, folder.Combine(folder.Root, path)),
        _ when item.Tag == CurrentFile => null,
        _ => throw new InvalidOperationException($"\"{item.Text}\" isn't a file."),
    };
}
