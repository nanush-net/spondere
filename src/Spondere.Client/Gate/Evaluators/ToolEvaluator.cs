using Spondere.Abstractions.Gate;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Policy;
using Spondere.Core.Content;

namespace Spondere.Client.Gate;

internal sealed class ToolEvaluator :IGateEvaluator
{
    public string ResourceType => ResourceTypes.Tool;

    public Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken)
    {
        if (input.HoldResolution is not null)
        {
            if (input.HoldResolution.Decision == GateHoldDecision.Deny)
               return Task.FromResult(GateEvaluatorResult.Deny(ResourceType, input.HoldResolution.Message ?? "Tool call was denied by policy"));
            if (input.HoldResolution.Decision is GateHoldDecision.Approve or GateHoldDecision.ApproveStream)
                return Task.FromResult(GateEvaluatorResult.Permit(ResourceType, input.HoldResolution.Message ?? "The tool evaluator permitted the call."));
        }

        GateRequest request = input.Request;
        PolicyBundle policy = input.Policy;

         if (!policy.Tools.TryGetValue(request.ToolName, out PolicyRuleType rule) || rule == PolicyRuleType.Deny)
               return Task.FromResult(GateEvaluatorResult.Deny(ResourceType, $"Tool '{request.ToolName}' is not available"));

         if (rule == PolicyRuleType.Hitl)
             return Task.FromResult(GateEvaluatorResult.Hold(ResourceType, "Tool requires supervision.", GateHoldType.Supervision));

        return Task.FromResult(GateEvaluatorResult.Permit(ResourceType, "The tool evaluator permitted the call."));
    }
}
