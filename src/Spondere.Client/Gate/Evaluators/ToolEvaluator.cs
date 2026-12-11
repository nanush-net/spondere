using System.Collections.Concurrent;
using Spondere.Abstractions.Gate;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Policy;
using Spondere.Client.Policy;
using Spondere.Core.Policy;

namespace Spondere.Client.Gate;

internal sealed class ToolEvaluator :IGateEvaluator
{
    public string ResourceType => ResourceTypes.Tool;

    private readonly ConcurrentDictionary<string, RunBudgetCounter> _runBudgetCounters = [];

    public Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken)
    {
        PolicyBundle policy = input.Policy;
        GateRequest request = input.Request;

        if (input.HoldResolution is not null)
        {
            if (input.HoldResolution.Decision is GateHoldDecision.Deny or GateHoldDecision.EndRun) // the end run case here is a failsafe in case a future bug is introduced and the gate core does not intercept EndRun.
                return Task.FromResult(GateEvaluatorResult.Deny(ResourceType, input.HoldResolution.Message ?? "Tool call was denied by policy"));

            if (input.HoldResolution.Decision is GateHoldDecision.Approve or GateHoldDecision.ApproveStream)
            {
                if (input.HoldResolution.Grant is { } grant)
                    GrantBudget(grant, request.RunId, request.ToolName, policy.Budget);

                return Task.FromResult(GateEvaluatorResult.Permit(ResourceType, input.HoldResolution.Message ?? "The tool evaluator permitted the call."));
            }
        }

        (BudgetRule budgetResult, GateBudgetHold? budgetHold) = TryConsumeBudget(request.RunId, request.ToolName, policy.Budget);
        if (budgetResult == BudgetRule.Hitl)
            return Task.FromResult(GateEvaluatorResult.Hold(ResourceType, "Budget Exhausted - Waiting For Approval", GateHoldType.BudgetExhaustion, budgetHold));
        if (budgetResult == BudgetRule.Deny)
            return Task.FromResult(GateEvaluatorResult.Deny(ResourceType, "Budget Exhausted - Call Denied"));
        if (budgetResult == BudgetRule.EndRun)
            return Task.FromResult(GateEvaluatorResult.EndRun(ResourceType, "Budget Exhausted - Ending Run"));


        if (!policy.Tools.TryGetValue(request.ToolName, out PolicyRuleType rule) || rule == PolicyRuleType.Deny)
            return Task.FromResult(GateEvaluatorResult.Deny(ResourceType, $"Tool '{request.ToolName}' is not available"));

        if (rule == PolicyRuleType.Hitl)
            return Task.FromResult(GateEvaluatorResult.Hold(ResourceType, "Tool requires supervision.", GateHoldType.Supervision));

        return Task.FromResult(GateEvaluatorResult.Permit(ResourceType, "The tool evaluator permitted the call."));
    }

    private void TryInitBudgets(string runId, string toolName, BudgetPolicy budgetPolicy)
    {
        if (!_runBudgetCounters.ContainsKey(runId))
            _runBudgetCounters[runId] = new RunBudgetCounter();
        if (budgetPolicy.Tools.ContainsKey(toolName))
            if (!_runBudgetCounters[runId].Tools.ContainsKey(toolName)) _runBudgetCounters[runId].Tools[toolName] = new BudgetChannelCounter();
    }

    private void GrantBudget(int amount, string runId, string toolName, BudgetPolicy budgetPolicy)
    {
        TryInitBudgets(runId, toolName, budgetPolicy);
        var runBudgets = _runBudgetCounters[runId];

        if (budgetPolicy.Tools.TryGetValue(toolName, out var tool) && tool.Rule != BudgetRule.Allow)
            runBudgets.Tools[toolName].Grant(amount);
        else
            runBudgets.Total.Grant(amount);
    }

    private (BudgetRule Rule, GateBudgetHold? Hold) TryConsumeBudget(string runId, string toolName, BudgetPolicy budgetPolicy)
    {
        TryInitBudgets(runId, toolName, budgetPolicy);
        var runBudgets = _runBudgetCounters[runId];

        if (budgetPolicy.Tools.TryGetValue(toolName, out var tool) && tool.Rule != BudgetRule.Allow)
            return runBudgets.Tools[toolName].TryConsume(tool.Limit)
                ? (BudgetRule.Allow, null)
                : (tool.Rule, new GateBudgetHold(false, runBudgets.Tools[toolName].Count, tool.Limit ?? 0));

        return runBudgets.Total.TryConsume(budgetPolicy.Total.Limit)
            ? (BudgetRule.Allow, null)
            : (budgetPolicy.Total.Rule, new GateBudgetHold(true, runBudgets.Total.Count, budgetPolicy.Total.Limit ?? 0));
    }

    /// <inheritdoc/>
    public void CleanupRun(string runId) => _runBudgetCounters.TryRemove(runId, out _);

    private sealed class RunBudgetCounter
    {
        public readonly BudgetChannelCounter Total = new();
        public readonly ConcurrentDictionary<string, BudgetChannelCounter> Tools = [];
    }

    private sealed class BudgetChannelCounter
    {
        private int _count = 0;
        private int _granted = 0;

        /// <summary>Units consumed so far, including granted units.</summary>
        public int Count => _count;

        ///<summary>Consume a budget and return success or fail, fail means budget has reached it limit</summary>
        public bool TryConsume(int? limit)
        {
            if (limit != null && _count >= _granted + limit)
                return false;

            _count++;
            return true;
        }

        public void Grant(int amount) => _granted += amount;
    }
}
