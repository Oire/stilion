using Oire.Stilion.Engine.Text;
using Oire.Stilion.Ui.Commands;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Dialogs;

/// <summary>
/// Edit, Find and Edit, Replace: a modeless dialog, owned by the main window, with "Find what", and
/// in Replace mode "Replace with" under it, the Match case, Whole word and Regular expression check
/// boxes, and Find Next, Find Previous, Replace and Replace All. It finds nothing itself: each button
/// raises its event, which <see cref="FindReplaceController"/> handles for the current tab.
/// </summary>
/// <remarks>
/// <para>
/// Each field has its label created just before it, which names it for screen readers; each check
/// box is named by its own label. Find Next is the default button, so Enter in either field finds.
/// F3 and Shift+F3 find the next and previous match here too, and Ctrl+F and Ctrl+H switch to Find
/// and to Replace, through the dialog's own accelerators. Escape, Close and the title bar's close button hide the dialog, which keeps what
/// it holds, the options included, for the window's session, and raise <see cref="Closed"/>.
/// </para>
/// <para>
/// What the last search found wrong, or how many Replace All replaced, shows in a text after the
/// Find field (<see cref="Message"/>); the controller announces it too.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class FindDialog: Dialog {
    /// <summary>The fields' smallest width, in device-independent pixels.</summary>
    private const int FieldWidth = 320;

    /// <summary>The width the message wraps at, in device-independent pixels.</summary>
    private const int MessageWidth = 320;

    /// <summary>The Replace field and its label, shown in Replace mode alone.</summary>
    private readonly BoxSizer replaceRow;

    /// <summary>The row of buttons that find and replace.</summary>
    private readonly BoxSizer actions;

    /// <summary>Replace and Replace All, in <see cref="actions"/>, shown in Replace mode alone.</summary>
    private readonly BoxSizer replaceButtons;

    /// <summary>Creates the dialog over <paramref name="parent"/>, hidden, in Find mode.</summary>
    // TRANSLATORS: The dialog's title.
    public FindDialog(Window parent) : base(parent, _("Find")) {
        // Each label first: a field takes its accessible name from the StaticText just before it.
        FindLabel = new StaticText(this, _("Fi&nd what:"));
        // Code, or a pattern.
        FindField = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        ClipboardHandler.AttachToField(FindField);
        FindField.MinSize = new Size(FromDip(FieldWidth), -1);
        // After the field, so it names nothing; empty until a search has something to say.
        Message = new StaticText(this, String.Empty);
        ReplaceLabel = new StaticText(this, _("Re&place with:"));
        ReplaceField = TextDirection.MakeLeftToRight(this, () => new TextCtrl(this));
        ClipboardHandler.AttachToField(ReplaceField);
        ReplaceField.MinSize = new Size(FromDip(FieldWidth), -1);
        MatchCaseBox = new CheckBox(this, _("Match &case"));
        // TRANSLATORS: Check box: finds the text only where it isn't a part of a longer word.
        WholeWordBox = new CheckBox(this, _("Whole &word"));
        RegularExpressionBox = new CheckBox(this, _("Regular e&xpression"));
        FindNextButton = new Button(this, _("&Find Next"));
        FindPreviousButton = new Button(this, _("Find Pre&vious"));
        ReplaceButton = new Button(this, _("&Replace"));
        ReplaceAllButton = new Button(this, _("Replace &All"));
        // Cancel's id, so Escape presses it; its own handler hides the dialog rather than ending it.
        CloseButton = new Button(this, _("C&lose"), StandardId.Cancel);

        FindNextButton.SetDefault();
        FindNextButton.Click += (_, _) => FindNextRequested?.Invoke(this, EventArgs.Empty);
        FindPreviousButton.Click += (_, _) => FindPreviousRequested?.Invoke(this, EventArgs.Empty);
        ReplaceButton.Click += (_, _) => ReplaceRequested?.Invoke(this, EventArgs.Empty);
        ReplaceAllButton.Click += (_, _) => ReplaceAllRequested?.Invoke(this, EventArgs.Empty);
        CloseButton.Click += (_, _) => HideAndRaiseClosed();
        // The title bar's close button and Alt+F4: hidden, kept for the next Find.
        Closing += (_, e) => {
            if (!e.CanCancel) {
                e.Skip();
                return;
            }

            e.Cancel = true;
            HideAndRaiseClosed();
        };
        // The main window's shortcuts for these, which its accelerators don't take while the focus
        // is here: accelerators of the dialog's own, so they reach it before the focused control.
        Accelerators = [
            new Accelerator(KeyModifiers.None, KeyCode.F3, (int)CommandId.FindNext),
            new Accelerator(KeyModifiers.Shift, KeyCode.F3, (int)CommandId.FindPrevious),
            new Accelerator(KeyModifiers.Control, 'F', (int)CommandId.Find),
            new Accelerator(KeyModifiers.Control, 'H', (int)CommandId.Replace),
        ];
        Bind(EventType.MenuItemClick, (int)CommandId.FindNext, (_, _) => FindNextRequested?.Invoke(this, EventArgs.Empty));
        Bind(EventType.MenuItemClick, (int)CommandId.FindPrevious, (_, _) => FindPreviousRequested?.Invoke(this, EventArgs.Empty));
        Bind(EventType.MenuItemClick, (int)CommandId.Find, (_, _) => SwitchMode(isReplace: false));
        Bind(EventType.MenuItemClick, (int)CommandId.Replace, (_, _) => SwitchMode(isReplace: true));

        var border = FromDip(10);
        var gap = FromDip(5);
        BoxSizer sizer = new(Orientation.Vertical);
        sizer.Add(FindLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(FindField, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(Message, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        replaceRow = new BoxSizer(Orientation.Vertical);
        replaceRow.Add(ReplaceLabel, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        replaceRow.Add(ReplaceField, new SizerFlags().Expand().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(replaceRow, new SizerFlags().Expand());
        sizer.Add(MatchCaseBox, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        sizer.Add(WholeWordBox, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, gap));
        sizer.Add(RegularExpressionBox, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, gap));
        actions = new BoxSizer(Orientation.Horizontal);
        actions.Add(FindNextButton, new SizerFlags().Border(Direction.Right, gap));
        actions.Add(FindPreviousButton, new SizerFlags().Border(Direction.Right, gap));
        replaceButtons = new BoxSizer(Orientation.Horizontal);
        replaceButtons.Add(ReplaceButton, new SizerFlags().Border(Direction.Right, gap));
        replaceButtons.Add(ReplaceAllButton, new SizerFlags());
        actions.Add(replaceButtons, new SizerFlags());
        sizer.Add(actions, new SizerFlags().Border(Direction.Left | Direction.Right | Direction.Top, border));
        StdDialogButtonSizer buttons = new();
        buttons.AddButton(CloseButton);
        buttons.Realize();
        sizer.Add(buttons, new SizerFlags().Expand().Border(Direction.All, border));
        Sizer = sizer;

        SetMode(isReplace: false);
        CenterOnParent();
    }

    /// <summary>Raised by Find Next, Enter in a field, and F3.</summary>
    public event EventHandler? FindNextRequested;

    /// <summary>Raised by Find Previous and Shift+F3.</summary>
    public event EventHandler? FindPreviousRequested;

    /// <summary>Raised by Replace.</summary>
    public event EventHandler? ReplaceRequested;

    /// <summary>Raised by Replace All.</summary>
    public event EventHandler? ReplaceAllRequested;

    /// <summary>Raised once the dialog is hidden by Escape, Close or the title bar's close button.</summary>
    public event EventHandler? Closed;

    /// <summary>The label before the Find field, which names it.</summary>
    internal StaticText FindLabel { get; }

    /// <summary>What to find.</summary>
    internal TextCtrl FindField { get; }

    /// <summary>
    /// What the last search found wrong, or had to say, after the Find field; empty while there's nothing.
    /// </summary>
    internal StaticText Message { get; }

    /// <summary>The label before the Replace field, which names it; shown in Replace mode alone.</summary>
    internal StaticText ReplaceLabel { get; }

    /// <summary>What replaces each match; shown in Replace mode alone.</summary>
    internal TextCtrl ReplaceField { get; }

    /// <summary>Match case.</summary>
    internal CheckBox MatchCaseBox { get; }

    /// <summary>Whole word.</summary>
    internal CheckBox WholeWordBox { get; }

    /// <summary>Regular expression.</summary>
    internal CheckBox RegularExpressionBox { get; }

    /// <summary>Find Next, the default button.</summary>
    internal Button FindNextButton { get; }

    /// <summary>Find Previous.</summary>
    internal Button FindPreviousButton { get; }

    /// <summary>Replace; shown in Replace mode alone.</summary>
    internal Button ReplaceButton { get; }

    /// <summary>Replace All; shown in Replace mode alone.</summary>
    internal Button ReplaceAllButton { get; }

    /// <summary>Close, which Escape presses too.</summary>
    internal Button CloseButton { get; }

    /// <summary>Whether the dialog is in Replace mode, with the Replace field and buttons shown.</summary>
    internal bool IsReplaceMode { get; private set; }

    /// <summary>What to find, as the Find field holds it.</summary>
    internal string Query => FindField.Value;

    /// <summary>What replaces each match, as the Replace field holds it.</summary>
    internal string Replacement => ReplaceField.Value;

    /// <summary>The options the check boxes say.</summary>
    internal TextSearchOptions Options => new() {
        MatchCase = MatchCaseBox.IsChecked,
        WholeWord = WholeWordBox.IsChecked,
        IsRegularExpression = RegularExpressionBox.IsChecked,
    };

    /// <summary>
    /// Shows the Replace field and buttons, or hides them, and titles the dialog Replace or Find. The
    /// fields keep their text.
    /// </summary>
    internal void SetMode(bool isReplace) {
        IsReplaceMode = isReplace;
        // TRANSLATORS: The dialog's title.
        Title = isReplace ? _("Replace") : _("Find");
        Sizer!.Show(replaceRow, isReplace);
        actions.Show(replaceButtons, isReplace);
        Layout();
        Fit();
    }

    /// <summary>Shows <paramref name="message"/> after the Find field, wrapped, unless it shows already; empty clears it.</summary>
    internal void ShowMessage(string message) {
        ArgumentNullException.ThrowIfNull(message);
        if (String.Equals(Message.Label, message, StringComparison.Ordinal)) {
            return;
        }

        Message.Label = message;
        Message.Wrap(FromDip(MessageWidth));
        Layout();
        Fit();
    }

    /// <summary>
    /// Ctrl+F and Ctrl+H in the dialog: switches to Find with the focus in the Find field, or to
    /// Replace with the focus in the Replace field, its text selected.
    /// </summary>
    private void SwitchMode(bool isReplace) {
        SetMode(isReplace);
        var field = isReplace ? ReplaceField : FindField;
        field.SetFocus();
        field.SelectAll();
    }

    /// <summary>Hides the dialog, keeping what it holds, and raises <see cref="Closed"/>.</summary>
    private void HideAndRaiseClosed() {
        Hide();
        Closed?.Invoke(this, EventArgs.Empty);
    }
}
