using Oire.Punctum.Coloring;
using TextMateSharp.Grammars;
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

    /// <summary>The extension of the language the window colors until it can open files.</summary>
    private const string InitialExtension = ".cs";

    public SpikeWindow() : base(null, App.Name) {
        Size = FromDip(InitialSize);

        // Rich2 is the Windows RichEdit control, which coloring reaches through TOM. On Windows it
        // counts a line break as one character, as Value does, so positions in one are positions in
        // the other. Tab types a tab, as in any editor; code lines don't wrap.
        Editor = new TextCtrl(
            this,
            style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2 | TextCtrlStyle.ProcessTab | TextCtrlStyle.DontWrap
        );

        GrammarCatalog catalog = new();
        Coloring = new ColoringController(
            Editor,
            catalog.FindGrammar(InitialExtension)!,
            catalog.LoadTheme(ThemeName.LightPlus)
        );
        // The TOM document is released before the control goes; when the window is destroyed
        // without closing, the controller releases it once the control is gone.
        Closing += (_, _) => Coloring.Dispose();
    }

    /// <summary>The text control the code is shown and edited in.</summary>
    internal TextCtrl Editor { get; }

    /// <summary>Keeps the editor's lines in view colored.</summary>
    internal ColoringController Coloring { get; }
}
