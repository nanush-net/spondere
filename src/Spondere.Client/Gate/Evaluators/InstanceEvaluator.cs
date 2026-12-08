using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Services.Entities;
using Spondere.Core.Entities;

namespace Spondere.Client.Gate;

/// <summary>The evaluator for resource type Instance: the dispatch grants the calling instance holds.</summary>
/// <remarks>
/// Arguments are cleaned before evaluation: a null, empty, or whitespace value counts as absent. A call with no
/// target is the dispatch tool's discovery call and is permitted. A call with both targets denies. A call whose
/// target carries no message denies. A call with a message but no target denies. Otherwise the single provided
/// target is checked against the grants in the policy bundle (<c>Dispatch</c>), keyed by instance id. An instance
/// target permits only on a grant of that instance id. A stream target permits on a full or substring match against
/// the streams of a granted instance. Anything else denies. The check is fail-closed: an unresolvable target denies,
/// as does any error while resolving it. Dispatch knows no supervision: the outcome is permit or deny, never a hold.
/// The parameter names are the dispatch tool's contract.
/// </remarks>
internal sealed class InstanceEvaluator : IGateEvaluator
{
    private const string InstanceIdParameter = "target_instance_id";
    private const string StreamIdParameter = "target_stream_id";
    private const string MessageParameter = "message";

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
    /// Arguments are cleaned before any check: null, empty, and whitespace values are treated as absent. A call
    /// with no target and no message is the discovery call and permits. A call with a message but no target denies,
    /// as does a target without a message, and as do both targets. Re-evaluation after a hold behaves identically;
    /// this evaluator never holds.
    /// </remarks>
    public async Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            IReadOnlyDictionary<string, string> args = CleanArguments(input.Request.Arguments);

            args.TryGetValue(InstanceIdParameter, out string? instanceTarget);
            args.TryGetValue(StreamIdParameter, out string? streamTarget);
            bool hasMessage = args.ContainsKey(MessageParameter);

            if (instanceTarget is not null && streamTarget is not null)
                return GateEvaluatorResult.Deny(ResourceType, $"The call sets both {InstanceIdParameter} and {StreamIdParameter}; set only one.");

            if (instanceTarget is null && streamTarget is null)
            {
                return hasMessage
                    ? GateEvaluatorResult.Deny(ResourceType, "The call sets a message but no target; set target_instance_id or target_stream_id.")
                    : GateEvaluatorResult.Permit(ResourceType, "The call carries no target; nothing to authorize.");
            }

            if (!hasMessage)
                return GateEvaluatorResult.Deny(ResourceType, "The call sets a target without a message; set a target and a message");

            IReadOnlyList<string> granted = input.Policy.Dispatch.Select(grant => grant.InstanceId).ToList();
            HashSet<string> grantedSet = new(granted, StringComparer.Ordinal);

            if (instanceTarget is not null)
                return grantedSet.Contains(instanceTarget) ? Permit() : DenyUnpermitted(instanceTarget);

            return await MatchStreamAsync(streamTarget!, granted, cancellationToken);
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

    /// <summary>Nullifies null, empty, and whitespace arguments so the checks see them as absent.</summary>
    /// <param name="arguments">The validated arguments the call carries.</param>
    /// <returns>The string arguments, trimmed, keyed by parameter name. Never null.</returns>
    private static IReadOnlyDictionary<string, string> CleanArguments(IReadOnlyDictionary<string, object> arguments)
    {
        Dictionary<string, string> cleaned = new(StringComparer.Ordinal);
        foreach ((string name, object? value) in arguments)
        {
            if (value is string text && !string.IsNullOrWhiteSpace(text))
                cleaned[name] = text.Trim();
        }

        return cleaned;
    }

    /// <summary>Matches a stream target against the streams of the granted instances.</summary>
    /// <remarks>A full stream id or a substring of one matches. Any match permits.</remarks>
    /// <param name="targetStream">The argument value: a stream id or a substring of one.</param>
    /// <param name="granted">The instance ids the calling instance may dispatch to.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>Permit when a granted stream contains the target; deny otherwise.</returns>
    private async Task<GateEvaluatorResult> MatchStreamAsync(string targetStream, IReadOnlyList<string> granted, CancellationToken cancellationToken)
    {
        foreach (string instanceId in granted)
        {
            IReadOnlyList<EventStream> streams = await _entityService.ListEventStreamsAsync(instanceId, null, cancellationToken);
            if (streams.Any(stream => stream.Id.Contains(targetStream, StringComparison.Ordinal)))
                return Permit();
        }

        return DenyUnpermitted(targetStream);
    }

    /// <summary>Permit the call; the grant set authorizes it.</summary>
    private GateEvaluatorResult Permit() =>
        GateEvaluatorResult.Permit(ResourceType, "The dispatch policy permits the call.");

    /// <summary>Deny the call; no grant authorizes the target.</summary>
    /// <param name="target">The target that no grant covers.</param>
    private GateEvaluatorResult DenyUnpermitted(string target) =>
        GateEvaluatorResult.Deny(ResourceType, $"The dispatch policy does not permit dispatch to '{target}'.");
}
