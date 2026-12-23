using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// The explorer's New File and New Folder: asks for the name, labeled "Name", with a name no other
/// item of the folder has filled in and selected, and OK and Cancel. OK, or Enter, closes with the
/// name; a name that's taken or that the file system refuses keeps the dialog open and says why
/// beside the field and through the screen reader. Escape cancels.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class NameDialog: Dialog {
    /// <summary>The field's smallest width, in device-independent pixels.</summary>
    private const int FieldWidth = 280;

    /// <summary>
    /// The width the problem beside the field wraps at, in device-independent pixels, so a long one
    /// takes more lines rather than a wider dialog.
    /// </summary>
    private const int ProblemWidth = 320;

    private readonly IAnnouncer announcer;
    private readonly Func<string, string?> check;

    /// <summary>Creates the dialog over <paramref name="parent"/>, with <paramref name="initialName"/> filled in and selected.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="title">Its title, such as "New File".</param>
    /// <param name="initialName">The name filled in at first.</param>
    /// <param name="announcer">What says why a name can't be taken.</param>
    /// <param name="check">Says what's wrong with a name, in a short sentence, or null when nothing is.</param>
    public NameDialog(Window parent, string title, string initialName, IAnnouncer announcer, Func<string, string?> check)
        : base(parent, title) {
        ArgumentException.ThrowIfNullOrEmpty(title);
        ArgumentNullException.ThrowIfNull(initialName);
        ArgumentNullException.ThrowIfNull(announcer);
        ArgumentNullException.ThrowIfNull(check);

        this.announcer = announcer;
        this.check = check;

        // The label first: a control takes its accessible name from the StaticText just before it.
        // TRANSLATORS: The name of the new file or folder.
        FieldLabel = new StaticText(this, _("&Name:"));
        // The name of a file or a folder.
        Field = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        ClipboardHandler.AttachToField(Field);
        Field.MinSize = new Size(FromDip(FieldWidth), -1);
        Field.ChangeValue(initialName);
        // After the field, so it names nothing; empty until a name can't be taken.
        Problem = new StaticText(this, String.Empty);
        Field.TextChanged += (_, _) => ShowProblem(String.Empty);

        var border = FromDip(10);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(FieldLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Field, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Problem, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        var buttons = CreateStdDialogButtonSizer(DialogButtons.Ok | DialogButtons.Cancel);
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.All, border));
        Sizer = sizer;
        // Before wxWidgets' own handler, which would close the dialog whatever the field holds.
        OkButton = buttons.AffirmativeButton ?? throw new InvalidOperationException("The dialog has no OK button.");
        OkButton.Click += (_, e) => {
            if (TryAccept()) {
                // wxWidgets closes the dialog, modal or not.
                e.Skip();
            }
        };
        Fit();
        CenterOnParent();
        Field.SetFocus();
        // Typing replaces it.
        Field.SelectAll();
    }

    /// <summary>The label before the field, which names it.</summary>
    internal StaticText FieldLabel { get; }

    /// <summary>The field the name is typed in.</summary>
    internal TextCtrl Field { get; }

    /// <summary>What's wrong with the field's name, beside it; empty while nothing is.</summary>
    internal StaticText Problem { get; }

    /// <summary>The OK button, the dialog's default, which Enter presses.</summary>
    internal Button OkButton { get; }

    /// <summary>The name accepted, once OK took it; null until then.</summary>
    internal string? AcceptedName { get; private set; }

    /// <summary>
    /// Asks for a name over <paramref name="parent"/>, with <paramref name="initialName"/> filled in
    /// and selected, until <paramref name="check"/> finds nothing wrong with it or the user cancels.
    /// </summary>
    /// <returns>The name, or null when the user canceled.</returns>
    public static string? Ask(
        Window parent,
        string title,
        string initialName,
        IAnnouncer announcer,
        Func<string, string?> check
    ) {
        using NameDialog dialog = new(parent, title, initialName, announcer, check);
        return dialog.ShowModal() == StandardId.Ok ? dialog.AcceptedName : null;
    }

    /// <summary>
    /// Takes the field's name and says true, or, when something's wrong with it, shows why beside
    /// the field, announces it, and says false. The focus and the field's text stay as they are
    /// either way. What OK and Enter do, before the dialog closes.
    /// </summary>
    internal bool TryAccept() {
        var name = Field.Value;
        if (check(name) is { } problem) {
            ShowProblem(problem);
            announcer.Announce(problem, AnnouncementPriority.Medium);
            return false;
        }

        AcceptedName = name;
        return true;
    }

    /// <summary>Shows <paramref name="problem"/> beside the field, wrapped, unless it shows already; empty clears it.</summary>
    private void ShowProblem(string problem) {
        if (String.Equals(Problem.Label, problem, StringComparison.Ordinal)) {
            return;
        }

        Problem.Label = problem;
        Problem.Wrap(FromDip(ProblemWidth));
        Fit();
    }
}
