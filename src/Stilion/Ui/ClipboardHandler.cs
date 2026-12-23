using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// Runs a text control's Cut and Copy, from a key, a menu or a command, and says so when another program has the
/// clipboard open: Windows' text controls then do nothing, and say nothing. A cut that couldn't copy keeps the text.
/// </summary>
/// <remarks>
/// wxWidgets raises an event before each, whichever way it came. This takes the event and has the control do it
/// again, now watched, until it works (<see cref="SystemClipboard"/>). Must be used on the GUI thread.
/// </remarks>
internal sealed class ClipboardHandler {
    private readonly TextCtrl control;

    /// <summary>Whether the control cuts or copies for this, so its events go through to it.</summary>
    private bool isRunning;

    private ClipboardHandler(TextCtrl control) {
        this.control = control;
        ShowInUse = () => SystemClipboard.ShowInUse(control);
        control.Copying += OnCopying;
        control.Cutting += OnCutting;
    }

    /// <summary>Tells the user that another program has the clipboard; a message box over the control's window until set.</summary>
    internal Action ShowInUse { get; set; }

    /// <summary>Handles Cut and Copy in the editor, which pastes by itself (<see cref="EditorPage"/>).</summary>
    public static ClipboardHandler AttachToEditor(TextCtrl editor) {
        ArgumentNullException.ThrowIfNull(editor);

        return new ClipboardHandler(editor);
    }

    /// <summary>Handles Cut, Copy and Paste in <paramref name="field"/>, a dialog's.</summary>
    public static ClipboardHandler AttachToField(TextCtrl field) {
        ArgumentNullException.ThrowIfNull(field);

        ClipboardHandler handler = new(field);
        field.Pasting += handler.OnPasting;
        return handler;
    }

    private void OnCopying(object? sender, CommandEventArgs e) {
        if (isRunning || control.SelectionLength == 0) {
            e.Skip();
            return;
        }

        Run(() => SystemClipboard.TryCopy(control.Copy));
    }

    private void OnCutting(object? sender, CommandEventArgs e) {
        if (isRunning || !control.CanCut) {
            e.Skip();
            return;
        }

        // The control takes the text away only once it's on the clipboard.
        Run(() => SystemClipboard.Retry(() => {
            control.Cut();
            return control.SelectionLength == 0;
        }));
    }

    private void OnPasting(object? sender, CommandEventArgs e) {
        if (SystemClipboard.WaitUntilFree(control)) {
            e.Skip();
        } else {
            ShowInUse();
        }
    }

    private void Run(Func<bool> work) {
        bool isDone;
        isRunning = true;
        try {
            isDone = work();
        } finally {
            isRunning = false;
        }

        if (!isDone) {
            ShowInUse();
        }
    }
}
