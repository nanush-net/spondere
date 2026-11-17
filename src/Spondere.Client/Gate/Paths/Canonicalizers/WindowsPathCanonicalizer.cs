namespace Spondere.Client.Gate;

/// <summary>Canonicalizes paths on Windows.</summary>
/// <remarks>
/// Windows compares paths case-insensitively, so case is folded. The separator is <c>\</c>.
/// <para>
/// A UNC path and a long-path form (<c>\\?\</c>) name the same file as their plain form, so both reduce to one
/// canonical form.
/// </para>
/// </remarks>
internal sealed class WindowsPathCanonicalizer : PathCanonicalizerBase
{
    /// <inheritdoc/>
    /// <remarks>Windows compares paths case-insensitively, so case is folded to upper case.</remarks>
    public override string NormalizeCase(string path) => path.ToUpperInvariant();

    /// <inheritdoc/>
    /// <remarks>A long-path form drops its prefix, and a long-path UNC form becomes the plain UNC form.</remarks>
    protected override string NormalizeRoot(string root)
    {
        if (root.StartsWith(WindowsLongPathUncPrefix, StringComparison.OrdinalIgnoreCase))
            return @"\\" + root[WindowsLongPathUncPrefix.Length..];

        if (root.StartsWith(WindowsLongPathPrefix, StringComparison.OrdinalIgnoreCase))
            return root[WindowsLongPathPrefix.Length..];

        return root;
    }
}
