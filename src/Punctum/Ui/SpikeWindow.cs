using WxKit;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Ui;

/// <summary>
/// The coloring spike's window: one rich text control filling a frame, where the coloring
/// pipeline is built and measured.
/// </summary>
internal sealed class SpikeWindow: Frame {
    /// <summary>The size the window opens at, in device-independent pixels.</summary>
    private static readonly Size InitialSize = new(800, 600);

    public SpikeWindow() : base(null, App.Name) {
        Size = FromDip(InitialSize);

        // Rich2 is the Windows RichEdit control, which coloring reaches through TOM. On Windows it
        // counts a line break as one character, as Value does, so positions in one are positions in
        // the other. Tab types a tab, as in any editor; code lines don't wrap.
        Editor = new TextCtrl(
            this,
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap
        );
    }

    /// <summary>The text control the code is shown and edited in.</summary>
    internal TextCtrl Editor { get; }
}
