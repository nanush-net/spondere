using System.Text;
using System.Text.RegularExpressions;

namespace Spondere.Client.Gate;

/// <summary>Applies the server deny patterns to one canonical path.</summary>
/// <remarks>
/// The deny patterns speak the gitignore dialect, anchored at the filesystem root instead of the repo root, and
/// the forward slash is the separator. A pattern with a leading or middle slash names paths under the root of the
/// volume the touch lives on; a bare name matches at any depth. A trailing slash means the directory and its
/// content. A <c>**</c> segment matches zero or more whole segments; at the end, it covers the content and not the
/// directory itself. <c>*</c> matches any run inside one segment, <c>?</c> matches one character inside one
/// segment, and <c>[a-z]</c> is a character class. The home token <c>~</c> expands to the home directory.
/// <para>
/// A pattern list is an ordered sequence, and the last matching pattern decides: a pattern that starts with
/// <c>!</c> negates, so the path it matches is allowed rather than denied. An ancestor directory of the path is
/// checked first: when a pattern denies an ancestor, the path is denied whatever a later negation says, the same
/// way git never descends into an excluded directory. Negations reach no further than the pattern list: the network
/// floor and the protected zones are checked before this matcher runs.
/// </para>
/// <para>
/// The literal part of a pattern is canonicalized: a prefix that names a location goes through the same
/// canonicalization as a touch path, so a deny names the real location behind a symlink. A volume-relative prefix
/// names no single volume, so it folds case only. A bare name carries no location, so it folds case only. Each
/// pattern list is compiled once into one matcher, and the compiled matcher is applied per touch. The translated
/// expressions match in linear time.
/// </para>
/// </remarks>
internal sealed class DenyPatternMatcher
{
    /// <summary>The glob forms the translation writes, one named constant per form.</summary>
    /// <remarks>Each constant states the glob it translates; nothing translation-shaped lives inline.</remarks>
    private static class GlobForms
    {
        /// <summary>A <c>**</c> segment before a literal: zero or more whole segments, each ending in a slash.</summary>
        internal const string SegmentsBeforeALiteral = @"(?:[^/]+/)*";

        /// <summary>A <c>**</c> segment after a literal: zero or more whole segments, each starting with a slash.</summary>
        internal const string SegmentsAfterALiteral = @"(?:/[^/]+)*";

        /// <summary>A final <c>**</c> after literals: the content, one or more segments, never the directory itself.</summary>
        internal const string ContentAfterTheLastLiteral = @"(?:/[^/]+)+";

        /// <summary>A final <c>**</c> with no literal before it: any path, including the bare root.</summary>
        internal const string AnyPath = @"(?:[^/]+/)*[^/]*";

        /// <summary>A <c>*</c> inside one segment: any run of characters that is not a separator.</summary>
        internal const string AnyRunInsideOneSegment = "[^/]*";

        /// <summary>A <c>?</c> inside one segment: one character that is not a separator.</summary>
        internal const string OneCharacterInsideOneSegment = "[^/]";
    }

    /// <summary>The patterns in order, each with its body matcher and its decision.</summary>
    private readonly IReadOnlyList<(Regex Body, bool Negated)> _patterns;

    /// <summary>Compiles one deny pattern list into a matcher.</summary>
    /// <param name="patterns">The deny patterns, in order. Cannot be null.</param>
    /// <param name="canonicalizer">The canonicalizer the literal prefixes are formed with. Cannot be null.</param>
    internal DenyPatternMatcher(IReadOnlyList<string> patterns, IPathCanonicalizer canonicalizer)
    {
        List<(Regex Body, bool Negated)> compiled = [];

        foreach (string pattern in patterns)
            compiled.Add(CompileOne(pattern, canonicalizer));

        _patterns = compiled;
    }

    /// <summary>Answers whether the pattern list denies one canonical path.</summary>
    /// <param name="canonicalPath">The canonical path being checked.</param>
    /// <returns>True when the list denies the path.</returns>
    internal bool IsDeniedPath(string canonicalPath)
    {
        string slashForm = ToSlashForm(canonicalPath);

        // The ancestor rule: a denied ancestor directory denies the path, whatever a later negation says - the
        // same way git never descends into an excluded directory.
        foreach (string ancestor in AncestorDirectories(slashForm))
        {
            if (LastMatchDecides(_patterns, ancestor) == Decision.Denied)
                return true;
        }

        return LastMatchDecides(_patterns, slashForm) == Decision.Denied;
    }

    /// <summary>The answer one pattern list gives for one path.</summary>
    private enum Decision
    {
        /// <summary>No pattern matched the path.</summary>
        NoMatch,

        /// <summary>The last matching pattern denies the path.</summary>
        Denied,

        /// <summary>The last matching pattern allows the path.</summary>
        Allowed,
    }

    /// <summary>Applies the ordered pattern list to one path.</summary>
    /// <remarks>The last matching pattern decides. A path no pattern matches is not denied.</remarks>
    private static Decision LastMatchDecides(IReadOnlyList<(Regex Body, bool Negated)> patterns, string slashPath)
    {
        Decision decision = Decision.NoMatch;

        foreach ((Regex body, bool negated) in patterns)
        {
            if (body.IsMatch(slashPath))
                decision = negated ? Decision.Allowed : Decision.Denied;
        }

        return decision;
    }

    /// <summary>Compiles one deny pattern into its body matcher and its decision.</summary>
    /// <param name="pattern">The pattern as stored.</param>
    /// <param name="canonicalizer">The canonicalizer the literal prefixes are formed with.</param>
    /// <returns>The pattern's body matcher and its decision. Never null.</returns>
    private static (Regex Body, bool Negated) CompileOne(string pattern, IPathCanonicalizer canonicalizer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        bool negated = pattern.StartsWith('!');
        string body = negated ? pattern[1..] : pattern;

        bool directory = body.EndsWith('/');

        if (directory)
            body = body[..^1];

        bool rooted = body.StartsWith('/');

        if (rooted)
            body = body[1..];

        // Git's anchoring rule: a separator at the beginning or middle of the pattern anchors it, and only a bare
        // name matches at any depth. The home token anchors too, because it names a location.
        bool anchored = rooted || body.StartsWith('~') || body.Contains('/');

        string expression = anchored
            ? TranslateAnchoredBody(body, directory, canonicalizer)
            : TranslateDepthFreeBody(canonicalizer.NormalizeCase(body), directory);

        return (new Regex(expression, RegexOptions.NonBacktracking), negated);
    }

    /// <summary>Translates an anchored pattern body into its expression.</summary>
    /// <param name="body">The body, with the negation mark, the directory slash, and the root slash removed.</param>
    /// <param name="directory">Whether the pattern ends in a slash, naming the directory and its content.</param>
    /// <param name="canonicalizer">The canonicalizer the literal prefix is formed with.</param>
    /// <returns>The body's expression. Never null.</returns>
    private static string TranslateAnchoredBody(string body, bool directory, IPathCanonicalizer canonicalizer)
    {
        string literalPrefix = LiteralPrefixOf(body);
        string remainder = body[literalPrefix.Length..];

        bool namesHome = literalPrefix == "~" || literalPrefix.StartsWith("~/") || literalPrefix.StartsWith("~\\");
        string prefixToForm = namesHome || Path.IsPathFullyQualified(literalPrefix)
            ? literalPrefix
            : "/" + literalPrefix;

        // A prefix that names a location is canonicalized as a path, so a deny names the real location behind a
        // symlink, and the home token expands to the home directory. A volume-relative prefix names no single
        // volume, so it folds case only and anchors at the root of every volume.
        string canonicalPrefix = namesHome || Path.IsPathFullyQualified(prefixToForm)
            ? canonicalizer.Canonicalize(prefixToForm)
            : canonicalizer.NormalizeCase(prefixToForm);

        string prefixSegments = ToSlashForm(canonicalPrefix).Trim('/');

        StringBuilder expression = new("^");
        bool separatorPending = false;

        foreach (string segment in prefixSegments.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (separatorPending)
                expression.Append('/');

            expression.Append(TranslateSegment(segment));
            separatorPending = true;
        }

        AppendSegments(expression, remainder, ref separatorPending);

        expression.Append(directory ? GlobForms.SegmentsAfterALiteral + "$" : "$");

        return expression.ToString();
    }

    /// <summary>Translates a bare-name pattern body into its expression.</summary>
    /// <remarks>A bare name carries no location, so the expression reaches the name at any depth.</remarks>
    /// <param name="body">The body, with its case folded.</param>
    /// <param name="directory">Whether the pattern ends in a slash, naming the directory and its content.</param>
    /// <returns>The body's expression. Never null.</returns>
    private static string TranslateDepthFreeBody(string body, bool directory)
    {
        StringBuilder expression = new("^");
        expression.Append(GlobForms.SegmentsBeforeALiteral);

        bool separatorPending = true;
        AppendSegments(expression, body, ref separatorPending);

        expression.Append(directory ? GlobForms.SegmentsAfterALiteral + "$" : "$");

        return expression.ToString();
    }

    /// <summary>Appends a pattern's segments to the expression.</summary>
    /// <remarks>
    /// A literal segment is separated from the previous literal segment by one slash. A <c>**</c> segment absorbs
    /// the separators around it: the segment that follows it carries a separator only when a literal came before.
    /// A final <c>**</c> covers the content and never the directory itself when literals precede it.
    /// </remarks>
    /// <param name="expression">The expression the segments append to.</param>
    /// <param name="segments">The segments after the literal prefix, as written.</param>
    /// <param name="separatorPending">Whether a literal segment was written before, so the next one carries a slash.</param>
    private static void AppendSegments(StringBuilder expression, string segments, ref bool separatorPending)
    {
        if (segments.Length == 0)
            return;

        string[] parts = segments.Split('/', StringSplitOptions.RemoveEmptyEntries);

        for (int index = 0; index < parts.Length; index++)
        {
            string segment = parts[index];

            if (segment == "**")
            {
                if (index == parts.Length - 1)
                {
                    expression.Append(separatorPending
                        ? GlobForms.ContentAfterTheLastLiteral
                        : GlobForms.AnyPath);
                }
                else
                {
                    expression.Append(separatorPending
                        ? GlobForms.SegmentsAfterALiteral
                        : GlobForms.SegmentsBeforeALiteral);
                }

                continue;
            }

            if (separatorPending)
                expression.Append('/');

            expression.Append(TranslateSegment(segment));
            separatorPending = true;
        }
    }

    /// <summary>Reads the literal prefix of a pattern body: everything before the first wildcard.</summary>
    /// <param name="body">The pattern body.</param>
    /// <returns>The literal prefix. Empty when the body starts with a wildcard.</returns>
    private static string LiteralPrefixOf(string body)
    {
        int wildcardIndex = body.AsSpan().IndexOfAny('*', '?', '[');

        return wildcardIndex < 0 ? body : body[..wildcardIndex];
    }

    /// <summary>Translates one pattern segment into its expression.</summary>
    /// <param name="segment">The pattern segment.</param>
    /// <returns>The segment's expression. Never null.</returns>
    private static string TranslateSegment(string segment)
    {
        StringBuilder expression = new();

        for (int index = 0; index < segment.Length; index++)
        {
            char character = segment[index];

            switch (character)
            {
                case '*':
                    expression.Append(GlobForms.AnyRunInsideOneSegment);
                    break;
                case '?':
                    expression.Append(GlobForms.OneCharacterInsideOneSegment);
                    break;
                case '[':
                    TranslateCharacterClass(segment, ref index, expression);
                    break;
                default:
                    expression.Append(Regex.Escape(character.ToString()));
                    break;
            }
        }

        return expression.ToString();
    }

    /// <summary>Translates one character class into its expression.</summary>
    /// <remarks>The class syntax passes through; every character outside it is escaped. A class the pattern does
    /// not close, or an empty class, is a literal bracket: the pattern names it, it does not open a class.</remarks>
    /// <param name="segment">The segment that carries the class.</param>
    /// <param name="index">The index of the opening bracket. Advances past the closing bracket.</param>
    /// <param name="expression">The expression the class appends to.</param>
    private static void TranslateCharacterClass(string segment, ref int index, StringBuilder expression)
    {
        int closingIndex = segment.IndexOf(']', index + 1);

        if (closingIndex <= index + 1)
        {
            expression.Append(Regex.Escape("["));
            return;
        }

        string contents = segment[(index + 1)..closingIndex];

        // The pattern spells a negated class with a leading '!'; the expression spells it with a leading '^'.
        if (contents.StartsWith('!'))
            contents = "^" + contents[1..];

        expression.Append('[');
        expression.Append(contents);
        expression.Append(']');

        index = closingIndex;
    }

    /// <summary>Answers the ancestor directories of a path, nearest first.</summary>
    /// <param name="slashPath">The path in slash form, without its volume root.</param>
    /// <returns>One entry per ancestor directory. Empty when the path has no ancestor. Never null.</returns>
    private static IEnumerable<string> AncestorDirectories(string slashPath)
    {
        int separatorIndex = slashPath.LastIndexOf('/');

        while (separatorIndex > 0)
        {
            yield return slashPath[..separatorIndex];
            separatorIndex = slashPath[..separatorIndex].LastIndexOf('/');
        }
    }

    /// <summary>Reduces a canonical path to its slash-separated segments, without the volume root.</summary>
    /// <remarks>
    /// The volume root is dropped, so an anchored pattern matches at the root of the volume the touch lives on:
    /// <c>/env/</c> matches <c>C:\env</c> and <c>D:\env</c>. On a UNC path the volume root is the share root. On
    /// Linux and macOS the volume root is the filesystem root, and a backslash is an ordinary character in a
    /// name, so it is never a separator there.
    /// </remarks>
    /// <param name="canonicalPath">The canonical path.</param>
    /// <returns>The path's segments joined by slashes. Empty for the root itself. Never null.</returns>
    private static string ToSlashForm(string canonicalPath)
    {
        if (!OperatingSystem.IsWindows())
            return canonicalPath.TrimStart('/');

        if (canonicalPath.StartsWith(@"\\"))
        {
            // A UNC path: the share root is the volume root, so the server and share segments are dropped.
            string[] shareSegments = canonicalPath[2..]
                .Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);

            return string.Join("/", shareSegments[2..]);
        }

        // A drive path: the drive letter is dropped, so the pattern anchors at the root of every drive.
        string withoutDrive = canonicalPath.Length > 2
            && canonicalPath[1] == ':'
            && canonicalPath[2] is '\\' or '/'
            ? canonicalPath[3..]
            : canonicalPath;

        return withoutDrive.Replace('\\', '/');
    }
}
