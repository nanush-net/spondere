using Spondere.Abstractions.Capabilities.Interfaces;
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

    /// <summary>Creates the access over one call's envelope.</summary>
    /// <param name="envelope">The envelope the gate produced for the call.</param>
    internal FileSystemAccess(GatePathEnvelope envelope)
    {
        _envelope = envelope;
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
}
