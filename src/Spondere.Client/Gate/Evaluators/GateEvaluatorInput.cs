namespace Spondere.Client.Gate;

/// <summary>What one evaluator receives for a single pipeline run.</summary>
/// <remarks>
/// The input carries the request context the gate resolves itself (user, project) and the mapping-declared
/// parameters for the evaluator's resource type. A resolution attached to the input marks a re-evaluation; the
/// input without one is arrival. Evaluators never see each other.
/// </remarks>
internal sealed class GateEvaluatorInput
{
    /// <summary>Creates an evaluator input for one pipeline run.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="mappedParameters">Mapping-declared parameters routed to this evaluator's resource type.</param>
    /// <param name="user">Id of the signed-in user, resolved by the gate from the login session.</param>
    /// <param name="project">Id of the project the call acts within, resolved by the gate from the stream's entity.</param>
    /// <param name="resolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    internal GateEvaluatorInput(
        GateRequest request,
        IReadOnlyList<GateMapping> mappedParameters,
        Guid? user,
        Guid? project,
        GateHoldResolution? resolution)
    {
        Request = request;
        MappedParameters = mappedParameters;
        User = user;
        Project = project;
        Resolution = resolution;
    }

    /// <summary>The submitted tool call.</summary>
    internal GateRequest Request { get; }

    /// <summary>Mapping-declared parameters routed to this evaluator's resource type.</summary>
    internal IReadOnlyList<GateMapping> MappedParameters { get; }

    /// <summary>Id of the signed-in user, resolved by the gate from the login session.</summary>
    internal Guid? User { get; }

    /// <summary>Id of the project the call acts within, resolved by the gate from the stream's entity.</summary>
    internal Guid? Project { get; }

    /// <summary>The hold's resolution on re-evaluation, or null on arrival.</summary>
    internal GateHoldResolution? Resolution { get; }
}
