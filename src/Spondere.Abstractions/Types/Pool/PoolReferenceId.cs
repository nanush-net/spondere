using Spondere.Abstractions.Infrastructure;

namespace Spondere.Abstractions.Types;

/// <summary>The qualified form of a pool reference id.</summary>
/// <remarks>
/// A reference names its scope, so <c>client/llama3</c> and <c>server/llama3</c> are different references to
/// different entries. This type is the one place the format lives: the pool facade splits on it to select a
/// store, and the config picker emits it. Nothing else parses the string.
/// </remarks>
public static class PoolReferenceId
{
    /// <summary>The separator between the scope prefix and the entry id.</summary>
    public const char Separator = '/';

    /// <summary>Builds a qualified reference id.</summary>
    /// <param name="scope">The scope the entry lives in.</param>
    /// <param name="entryId">The entry's id within that scope. Cannot be null or empty.</param>
    /// <returns>The qualified id. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="entryId"/> is null, empty, or already qualified.</exception>
    public static string Qualify(ComponentScope scope, string entryId)
    {
        if (string.IsNullOrEmpty(entryId))
            throw new ArgumentException("An entry id cannot be empty.", nameof(entryId));

        if (entryId.Contains(Separator))
            throw new ArgumentException($"Entry id '{entryId}' is already qualified.", nameof(entryId));

        return $"{ScopeToken(scope)}{Separator}{entryId}";
    }

    /// <summary>Splits a qualified reference id into its scope and entry id.</summary>
    /// <param name="referenceId">The reference id to split.</param>
    /// <param name="scope">The scope the reference names, when the split succeeds.</param>
    /// <param name="entryId">The entry id within that scope, when the split succeeds.</param>
    /// <returns>True when the id is qualified and names a known scope; false otherwise.</returns>
    public static bool TrySplit(string? referenceId, out ComponentScope scope, out string entryId)
    {
        scope = default;
        entryId = "";

        if (string.IsNullOrEmpty(referenceId))
            return false;

        int separatorIndex = referenceId.IndexOf(Separator);
        if (separatorIndex <= 0 || separatorIndex == referenceId.Length - 1)
            return false;

        string token = referenceId[..separatorIndex];
        string id = referenceId[(separatorIndex + 1)..];

        ComponentScope? parsed = token switch
        {
            "client" => ComponentScope.Client,
            "server" => ComponentScope.Server,
            _ => null
        };

        if (parsed is null)
            return false;

        scope = parsed.Value;
        entryId = id;
        return true;
    }

    /// <summary>Reports whether a string is a usable pool entry id.</summary>
    /// <remarks>
    /// An entry id has to serve as two things at once: a token inside a qualified reference
    /// (<c>client/&lt;entry-id&gt;</c>) and a single path segment, because a credential file is named after it.
    /// One character set satisfies both - letters, digits, dot, underscore, hyphen - so a value that passes here
    /// cannot carry the reference separator and cannot traverse a path.
    /// A leading dot is refused: it names the directory itself or nothing, and it hides the file on disk.
    /// There is deliberately no length limit. Length is not what makes an id safe, and a cap would reject
    /// identifiers for no gain.
    /// <para>
    /// This is the one place the rule lives. Ids are rejected, never rewritten: an id is a reference key, so
    /// silently changing one would break every profile already bound to it.
    /// </para>
    /// </remarks>
    /// <param name="entryId">The candidate id, unqualified.</param>
    /// <returns>True when the id is usable as a reference token and a path segment.</returns>
    public static bool IsValidEntryId(string? entryId)
    {
        if (string.IsNullOrEmpty(entryId))
            return false;

        if (entryId[0] == '.')
            return false;

        foreach (char character in entryId)
        {
            bool allowed = char.IsAsciiLetterOrDigit(character)
                || character == '.'
                || character == '_'
                || character == '-';

            if (!allowed)
                return false;
        }

        return true;
    }

    /// <summary>The failure message for an unusable entry id.</summary>
    /// <param name="entryId">The rejected id.</param>
    /// <returns>A message naming the id and the rule it breaks. Never null.</returns>
    public static string EntryIdRuleMessage(string? entryId) =>
        $"Entry id '{entryId}' is not usable. Use letters, digits, dots, underscores, and hyphens, and do not start with a dot.";

    /// <summary>Reads the scope a qualified reference id names.</summary>
    /// <param name="referenceId">The reference id to read.</param>
    /// <returns>The scope, or null when the id is not qualified with a known scope.</returns>
    public static ComponentScope? ScopeOf(string? referenceId) =>
        TrySplit(referenceId, out ComponentScope scope, out _) ? scope : null;

    /// <summary>The token a scope is written as.</summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The lower-case token. Never null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a known scope.</exception>
    public static string ScopeToken(ComponentScope scope) => scope switch
    {
        ComponentScope.Client => "client",
        ComponentScope.Server => "server",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown pool scope.")
    };
}
