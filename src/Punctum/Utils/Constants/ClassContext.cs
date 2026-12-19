namespace Oire.Punctum.Utils.Constants;

/// <summary>Where a COM object Punctum creates runs (<c>CLSCTX</c>, <c>wtypesbase.h</c>).</summary>
internal static class ClassContext {
    /// <summary><c>CLSCTX_INPROC_SERVER</c> (<c>wtypesbase.h</c>): the object lives in this process.</summary>
    public const uint InProcessServer = 0x1;
}
