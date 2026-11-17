namespace Spondere.Client.Gate;

/// <summary>Canonicalizes paths on Linux.</summary>
/// <remarks>
/// Linux compares paths case-sensitively, so case is left as written. The separator is <c>/</c>.
/// </remarks>
internal sealed class LinuxPathCanonicalizer : PathCanonicalizerBase
{
    /// <inheritdoc/>
    /// <remarks>Linux compares paths case-sensitively, so the path is returned unchanged.</remarks>
    public override string NormalizeCase(string path) => path;
}
