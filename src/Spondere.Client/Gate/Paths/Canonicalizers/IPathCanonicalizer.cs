namespace Spondere.Client.Gate;

/// <summary>Produces the one form of a path that policy is matched against.</summary>
/// <remarks>
/// Canonical form: the home token expanded, the path made absolute, symlinks resolved, <c>..</c> collapsed,
/// separators normalized, and case normalized as the platform compares it. Canonicalization runs at evaluation,
/// never at rule-write time, so a stored rule set stays portable across machines.
/// <para>
/// Three implementations, one per platform, behind this interface. The composition root picks by platform, and
/// no caller knows which implementation it holds.
/// </para>
/// </remarks>
internal interface IPathCanonicalizer
{
    /// <summary>Canonicalizes one path.</summary>
    /// <remarks>The path need not exist. Two paths that name one file produce one canonical form.</remarks>
    /// <param name="path">The path to canonicalize. May be relative, and may carry the home token.</param>
    /// <returns>The canonical form. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or carries a character the platform rejects.</exception>
    /// <exception cref="PathTooLongException"><paramref name="path"/> exceeds the platform's length limit.</exception>
    string Canonicalize(string path);

    /// <summary>Normalizes the case of a path or name as this platform compares it.</summary>
    /// <remarks>No disk access: the value is not made absolute and symlinks are not resolved. The deny patterns use
    /// this for fragments and depth-free names, which carry no location.</remarks>
    /// <param name="path">The path or name to normalize.</param>
    /// <returns>The value in the case form this platform compares in. Never null.</returns>
    string NormalizeCase(string path);
}
