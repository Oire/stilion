namespace Oire.Punctum.Utils.Constants;

/// <summary>The input method values Punctum reads, from <c>imm.h</c>.</summary>
internal static class InputMethod {
    /// <summary>
    /// <c>GCS_COMPSTR</c> (<c>imm.h</c>): the composition string, the characters an input method is
    /// composing and the user hasn't chosen yet, for <c>ImmGetCompositionStringW</c>.
    /// </summary>
    public const uint GcsCompStr = 0x0008;
}
