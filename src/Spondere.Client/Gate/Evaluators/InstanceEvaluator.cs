using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;
using Spondere.Client.Services.Entities;
using Spondere.Core.Entities;

namespace Spondere.Client.Gate;

/// <summary>The evaluator for resource type Instance: the dispatch grants the calling instance holds.</summary>
/// <remarks>
/// Every declared parameter carrying resource type <see cref="ResourceTypes.Instance"/> is checked against the
/// grants in the policy bundle (<c>Dispatch</c>), keyed by instance id. An argument matching a granted instance id
/// permits the call. An argument matching a stream of a granted instance permits the call; a full id or a substring
/// of one matches. An argument that is neither denies. The check is fail-closed: an unresolvable target denies,
/// as does any error while resolving it. Dispatch knows no supervision: the outcome is
/// permit or deny, never a hold.
/// </remarks>
internal sealed class InstanceEvaluator : IGateEvaluator
{
    private readonly EntityService _entityService;

    /// <summary>Creates the evaluator over the entity service used to resolve streams to their owning instance.</summary>
    /// <param name="entityService">The entity service that reads instances and streams.</param>
    internal InstanceEvaluator(EntityService entityService)
    {
        _entityService = entityService;
    }

    /// <inheritdoc/>
    public string ResourceType => ResourceTypes.Instance;

    /// <inheritdoc/>
    /// <remarks>
    /// A declaration whose argument is missing or not a string denies. Grants are read from the bundle gathered for
    /// the calling instance: a grant set naming the target is the only thing that permits the call. Re-evaluation
    /// after a hold behaves identically; this evaluator never holds.
    /// </remarks>
    public async Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            IReadOnlyList<string> granted = input.Policy.Dispatch.Select(grant => grant.InstanceId).ToList();
            HashSet<string> grantedSet = new(granted, StringComparer.Ordinal);

            foreach (ToolParameterDeclaration declaration in input.Declarations)
            {
                if (!input.Request.Arguments.TryGetValue(declaration.ParameterName, out object? argValue)
                    || argValue is not string target
                    || string.IsNullOrWhiteSpace(target))
                    return GateEvaluatorResult.Deny(ResourceType, $"The call carries no target for parameter '{declaration.ParameterName}'.");

                if (grantedSet.Contains(target))
                    continue;

                GateEvaluatorResult? streamResult = await MatchStreamAsync(target, granted, cancellationToken);
                if (streamResult is not null)
                    return streamResult;
            }

            return GateEvaluatorResult.Permit(ResourceType, "The dispatch policy permits the call.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return GateEvaluatorResult.Deny(ResourceType, $"The dispatch policy could not be evaluated: {exception.Message}");
        }
    }

    /// <inheritdoc/>
    public void CleanupRun(string runId)
    {
        // No per-run state.
    }

    /// <summary>Matches a target against the streams of the granted instances.</summary>
    /// <remarks>A full stream id or a substring of one matches. Any match permits.</remarks>
    /// <param name="target">The argument value: a stream id or a substring of one.</param>
    /// <param name="granted">The instance ids the calling instance may dispatch to.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A deny result when no granted stream contains the target; null when one does.</returns>
    private async Task<GateEvaluatorResult?> MatchStreamAsync(string target, IReadOnlyList<string> granted, CancellationToken cancellationToken)
    {
        foreach (string instanceId in granted)
        {
            IReadOnlyList<EventStream> streams = await _entityService.ListEventStreamsAsync(instanceId, null, cancellationToken);
            if (streams.Any(stream => stream.Id.Contains(target, StringComparison.Ordinal)))
                return null;
        }

        return GateEvaluatorResult.Deny(ResourceType, $"The dispatch policy does not permit dispatch to '{target}'.");
    }
}
