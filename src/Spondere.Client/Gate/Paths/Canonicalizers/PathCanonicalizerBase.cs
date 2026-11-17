namespace Spondere.Client.Gate;

/// <summary>Performs the canonicalization steps every platform shares, leaving case and root policy to the platform.</summary>
/// <remarks>
/// The steps run in one order: the home token expands, the path becomes absolute, the segments resolve left to
/// right, and case normalizes by the platform's own comparison rule.
/// <para>
/// A segment resolves to its symbolic link's final target before the next segment is read, so <c>..</c> after a
/// link steps out of the directory the link reaches. A segment that names nothing on disk resolves as written, so a
/// rule written for a folder the user has not created yet still matches the path once it exists.
/// </para>
/// </remarks>
internal abstract class PathCanonicalizerBase : IPathCanonicalizer
{
    /// <summary>The token a portable rule uses for the home directory.</summary>
    protected const string HomeToken = "~";

    /// <summary>The prefix a Windows long-path form carries.</summary>
    protected const string WindowsLongPathPrefix = @"\\?\";

    /// <summary>The prefix a Windows long-path UNC form carries.</summary>
    protected const string WindowsLongPathUncPrefix = @"\\?\UNC\";

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or carries a character the platform rejects.</exception>
    /// <exception cref="PathTooLongException"><paramref name="path"/> exceeds the platform's length limit.</exception>
    public string Canonicalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string expanded = ExpandHome(path);
        string absolute = Path.IsPathFullyQualified(expanded)
            ? expanded
            : Path.Combine(Environment.CurrentDirectory, expanded);

        return NormalizeCase(ResolveSegments(absolute));
    }

    /// <summary>Normalizes a path's case as this platform compares it.</summary>
    /// <remarks>
    /// A case-sensitive platform returns the path unchanged. A case-insensitive platform folds the case, so two
    /// spellings of one path produce one canonical form. No disk access: the value is not made absolute and symlinks are not resolved. The deny patterns
    /// use this for fragments and depth-free names, which carry no location.
    /// </remarks>
    /// <param name="path">The path to normalize.</param>
    /// <returns>The path in the case form this platform compares in. Never null.</returns>
    public abstract string NormalizeCase(string path);

    /// <summary>Normalizes the root a path is resolved against.</summary>
    /// <remarks>
    /// The default returns the root unchanged. A platform that spells one root in more than one form reduces them
    /// here, so every spelling resolves against one root.
    /// </remarks>
    /// <param name="root">The root the platform reports for the path.</param>
    /// <returns>The root to resolve against. Never null.</returns>
    protected virtual string NormalizeRoot(string root) => root;

    /// <summary>Expands a leading home token to the home directory.</summary>
    /// <param name="path">The path as given.</param>
    /// <returns>The path with the token expanded, or the path unchanged when it carries no token. Never null.</returns>
    private static string ExpandHome(string path)
    {
        if (path == HomeToken)
            return HomeDirectory();

        if (path.Length > 1 && path[0] == HomeToken[0] && Separators.Contains(path[1]))
            return HomeDirectory() + path[1..];

        return path;
    }

    /// <summary>The home directory this platform reports for the signed-in user.</summary>
    /// <returns>The home directory. Never null.</returns>
    private static string HomeDirectory()
        => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Resolves a path's segments left to right, following each symbolic link to its final target.</summary>
    /// <param name="absolute">An absolute path, in either separator form.</param>
    /// <returns>The resolved path, in the platform's separator form. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="absolute"/> has no root.</exception>
    private string ResolveSegments(string absolute)
    {
        // The root is read and normalized separately: a platform may spell one root in more than one form, so the
        // normalized root's length is not the length of the root in the path as given.
        string givenRoot = Path.GetPathRoot(absolute)
            ?? throw new ArgumentException($"'{absolute}' has no filesystem root.", nameof(absolute));
        string root = NormalizeRoot(givenRoot);

        Stack<string> pending = [];
        PushReversed(pending, Split(absolute[givenRoot.Length..]));

        string current = root;

        while (pending.Count > 0)
        {
            string segment = pending.Pop();

            if (segment.Length == 0 || segment == ".")
                continue;

            if (segment == "..")
            {
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }

            string candidate = Path.Combine(current, segment);
            string? linkTarget = FinalLinkTarget(candidate);

            if (linkTarget is null)
            {
                current = candidate;
                continue;
            }

            string givenTargetRoot = Path.GetPathRoot(linkTarget) ?? root;
            current = NormalizeRoot(givenTargetRoot);
            PushReversed(pending, Split(linkTarget[givenTargetRoot.Length..]));
        }

        return current;
    }

    /// <summary>Reads a path's final symbolic link target.</summary>
    /// <param name="path">The path to read.</param>
    /// <returns>The final target's path, or null when the path is not a link or names nothing on disk.</returns>
    /// <exception cref="IOException">The link chain is longer than the platform follows.</exception>
    private static string? FinalLinkTarget(string path)
    {
        if (Directory.Exists(path))
            return Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName;

        if (File.Exists(path))
            return File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName;

        return null;
    }

    /// <summary>Splits a path into its segments, in either separator form.</summary>
    /// <param name="path">The path to split.</param>
    /// <returns>The segments, in the order they appear. Never null.</returns>
    private static string[] Split(string path)
        => path.Split(Separators, StringSplitOptions.None);

    /// <summary>Pushes segments so that popping yields them in the order they appear.</summary>
    /// <param name="pending">The stack to push onto.</param>
    /// <param name="segments">The segments, in the order they appear.</param>
    private static void PushReversed(Stack<string> pending, string[] segments)
    {
        for (int index = segments.Length - 1; index >= 0; index--)
            pending.Push(segments[index]);
    }
}
