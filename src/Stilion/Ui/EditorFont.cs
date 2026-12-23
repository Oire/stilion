using Oire.Stilion.Services.Configuration;
using WxKit;

namespace Oire.Stilion.Ui;

/// <summary>
/// The font the editor's text is shown in: its face and its size in points, which go on the text
/// through <see cref="TextCtrl.SetStyles"/> (<see cref="EditorPage.TextFont"/>).
/// </summary>
/// <param name="FaceName">The face, such as <c>Cascadia Mono</c>; one that is installed.</param>
/// <param name="Size">The size in points; above zero.</param>
internal sealed record EditorFont(string FaceName, int Size) {
    /// <summary>
    /// The font the settings name, in <see cref="EditorSettings.FallbackFontFace"/> when their face
    /// isn't installed, as <paramref name="isInstalled"/> says (<see cref="FontEnumerator.IsValidFaceName"/>
    /// when null).
    /// </summary>
    public static EditorFont From(EditorSettings settings, Func<string, bool>? isInstalled = null) {
        ArgumentNullException.ThrowIfNull(settings);

        var installed = isInstalled ?? FontEnumerator.IsValidFaceName;
        var face = installed(settings.FontFace) ? settings.FontFace : EditorSettings.FallbackFontFace;
        return new EditorFont(face, settings.FontSize);
    }

    /// <summary>The font the default settings give: Cascadia Mono, or Consolas where it isn't installed, at 11 points.</summary>
    public static EditorFont Default => From(new EditorSettings());
}
