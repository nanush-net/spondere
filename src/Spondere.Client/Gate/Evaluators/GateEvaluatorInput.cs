using Spondere.Abstractions.Gate;
using Spondere.Abstractions.Tools;
using Spondere.Client.Policy;

namespace Spondere.Client.Gate;

/// <summary>What one evaluator receives for a single pipeline run.</summary>
/// <remarks>
/// The input carries the request context the gate resolves itself (user, project), the declarations for the
/// evaluator's resource type, and the policy bundle the evaluator reads its sections from. A resolution attached to
/// the input marks a re-evaluation; the input without one is arrival. Evaluators never see each other.
/// </remarks>
internal sealed class GateEvaluatorInput
{
    /// <summary>Creates an evaluator input for one pipeline run.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="declarations">The declarations for this evaluator's resource type.</param>
    /// <param name="user">Id of the signed-in user, resolved by the gate from the login session.</param>
    /// <param name="project">Id of the project the call acts within, resolved by the gate from the stream's entity, in the server-minted string form.</param>
    /// <param name="policy">The policy bundle gathered for this evaluation.</param>
    /// <param name="holdResolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    internal GateEvaluatorInput(
        GateRequest request,
        IReadOnlyList<ToolParameterDeclaration> declarations,
        Guid? user,
        string? project,
        PolicyBundle policy,
        GateHoldResolution? holdResolution)
    {
        Request = request;
        Declarations = declarations;
        User = user;
        Project = project;
        Policy = policy;
        HoldResolution = holdResolution;
    }

    /// <summary>The submitted tool call.</summary>
    internal GateRequest Request { get; }

    /// <summary>The declarations for this evaluator's resource type.</summary>
    internal IReadOnlyList<ToolParameterDeclaration> Declarations { get; }

    /// <summary>Id of the signed-in user, resolved by the gate from the login session.</summary>
    internal Guid? User { get; }

    /// <summary>Id of the project the call acts within, resolved by the gate from the stream's entity, in the server-minted string form.</summary>
    internal string? Project { get; }

    /// <summary>The policy bundle gathered for this evaluation.</summary>
    /// <remarks>The gate gathers the bundle once per evaluation and hands the same bundle to every evaluator of the call, so no evaluator sees a different policy state than its sibling.</remarks>
    internal PolicyBundle Policy { get; }

    /// <summary>The hold's resolution on re-evaluation, or null on arrival.</summary>
    internal GateHoldResolution? HoldResolution { get; }
}
