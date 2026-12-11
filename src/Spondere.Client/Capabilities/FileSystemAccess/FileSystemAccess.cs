using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Policy;
using Spondere.Client.Gate;
using Spondere.Client.Policy;
using Spondere.Core.Policy;

namespace Spondere.Client.Capabilities;

// The gate-fed filesystem: the class is split by concern, one partial file per concern.
/// <summary>The IFileSystemAccess implementation: checks every touched path against the envelope, then performs the IO.</summary>
/// <remarks>
/// One instance serves one tool call, bound to the envelope the gate produced for that call.
/// A move or copy checks both the source and the destination.
/// </remarks>
internal sealed partial class FileSystemAccess : IFileSystemAccess
{
    private readonly GatePathEnvelope _envelope;
    private readonly bool _moveToTrash;
    private readonly string _trashDir;

    /// <summary>Creates the access over one call's envelope.</summary>
    /// <param name="envelope">The envelope the gate produced for the call.</param>
    /// <param name="moveToTrash">Whether deletes move to the trash directory instead of deleting permanently.</param>
    /// <param name="trashDir">The trash directory deletes move into when moveToTrash is on.</param>
    internal FileSystemAccess(GatePathEnvelope envelope, bool moveToTrash = false, string? trashDir = null)
    {
        _envelope = envelope;
        _moveToTrash = moveToTrash;
        _trashDir = trashDir ?? Path.Combine(Path.GetTempPath(), "spondere-trash");
    }

    /// <inheritdoc/>
    public Task<FSAccessResult<IReadOnlyList<string>>> ListRootsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        List<PathRule> rules = _envelope.Rules.ToList();

        // A root with no read permission stays invisible, matching the gate's hidden-path behavior.
        List<PathRule> readable = rules
            .Where(rule => rule.ReadType != PolicyRuleType.Deny)
            .ToList();

        // Drop a root already covered by another rule that includes subfolders; the covering rule is the root.
        List<string> roots = readable
            .Where(rule => !readable.Any(other =>
                !ReferenceEquals(other, rule)
                && other.IncludeSubfolders
                && PathRuleMatcher.ContainsPath(other.Path, rule.Path, includeSubfolders: true)
                && other.Path.Length < rule.Path.Length))
            .Select(rule => rule.Path)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return Task.FromResult(FileSystemAccessHelpers.Succeeded<IReadOnlyList<string>>(roots));
    }

    /// <summary>Finds the first descendant the envelope denies, or null when the whole tree is permitted.</summary>
    /// <remarks>Hidden descendants collapse to absence and are skipped without a count. Shared by the move, delete, and trash paths, which all fail fast on the first denied descendant.</remarks>
    /// <param name="directoryPath">The directory whose descendants to check.</param>
    /// <returns>The first denied descendant path, or null when none is denied.</returns>
    private string? FindDeniedDescendant(string directoryPath)
    {
        foreach (string childPath in Directory.EnumerateFileSystemEntries(directoryPath))
        {
            GatePathCheckOutcome check = _envelope.Check(childPath, PathAccessLevel.Write);

            if (check == GatePathCheckOutcome.Hidden)
                continue;

            if (check == GatePathCheckOutcome.DeniedByUserPolicy)
                return childPath;

            if (Directory.Exists(childPath))
            {
                string? denied = FindDeniedDescendant(childPath);
                if (denied is not null)
                    return denied;
            }
        }

        return null;
    }
}
