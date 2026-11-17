namespace Spondere.Client.Gate;

/// <summary>Canonicalizes paths on macOS.</summary>
/// <remarks>
/// The default macOS filesystem compares paths case-insensitively, so case is folded. The separator is <c>/</c>.
/// </remarks>
internal sealed class MacPathCanonicalizer : PathCanonicalizerBase
{
    /// <inheritdoc/>
    /// <remarks>The default macOS filesystem compares paths case-insensitively, so case is folded to lower case.</remarks>
    public override string NormalizeCase(string path) => path.ToLowerInvariant();
}
