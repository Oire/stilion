namespace Oire.Punctum.Measuring;

/// <summary>
/// How <see cref="ColoringMeasurer"/> types a character into the control. Each raises
/// <see cref="WxKit.TextCtrl.TextChanged"/> before it returns, so the controller has colored the
/// character by then.
/// </summary>
internal enum KeystrokeMethod {
    /// <summary>
    /// <see cref="WxKit.TextCtrl.WriteText"/>: wxWidgets sends <c>EM_REPLACESEL</c>, undoable, and
    /// counts the <c>EN_CHANGE</c> that comes back.
    /// </summary>
    WriteText,

    /// <summary><c>EM_REPLACESEL</c>, undoable, sent to the control's window directly, past wxWidgets.</summary>
    ReplaceSelection,

    /// <summary>
    /// <c>WM_CHAR</c> sent to the control's window, as a key typed on the keyboard arrives after
    /// <c>TranslateMessage</c>: through wxWidgets' window procedure, which raises
    /// <see cref="WxKit.Window.CharTyped"/>, then RichEdit's own handling of typing.
    /// </summary>
    CharMessage,
}
