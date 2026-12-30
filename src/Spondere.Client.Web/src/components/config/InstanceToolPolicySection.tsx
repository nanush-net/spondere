import { useEffect } from "react";
import { useInstanceToolPolicy } from "../../queries/useInstanceToolPolicy";
import type { ToolPolicyRuleType } from "../../types/entities";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { Tooltip } from "../ui/Tooltip";
import { BudgetControls } from "./BudgetControls";
import { useBudgetDraft } from "./useBudgetDraft";
import { useConfigStore } from "../../store/configStore";
import { LEVELS } from "../projects/fileAccessTree";
import { groupBy } from "../../lib/groupBy";

interface InstanceToolPolicySectionProps {
  instanceId: string;
}

// The instance's tool policy: every stored, provided, or registered tool with its
// rule. Rule edits land in the tool draft and persist on the page's Save, which
// replaces the whole rule set. The budget lives in the config draft (reserved budget
// key) and rides the same Save. Tools the graph provides without user override
// render locked: the row shows the declared rule and every control is disabled.
// Tools this client cannot run render unavailable: visible, but their controls are
// disabled and their rules still round-trip on save.
export function InstanceToolPolicySection({ instanceId }: InstanceToolPolicySectionProps) {
  const { data: tools, isLoading } = useInstanceToolPolicy(instanceId);
  const initToolDraft = useConfigStore((s) => s.initInstanceToolDraft);
  const setToolRule = useConfigStore((s) => s.setToolRule);
  const toolDraft = useConfigStore((s) => s.instanceToolDrafts[instanceId]);

  const { budget, setTotal, setTool } = useBudgetDraft("instance", instanceId);

  useEffect(() => {
    if (!tools) return;
    initToolDraft(
      instanceId,
      Object.fromEntries(tools.map((tool) => [tool.toolName, tool.instancePolicyRule])),
    );
  }, [tools, instanceId, initToolDraft]);

  const groupedTools = tools ? [...groupBy(tools, (tool) => tool.category).entries()] : [];

  const shownRule = (toolName: string, stored: ToolPolicyRuleType) =>
    toolDraft?.rules[toolName] ?? stored;

  const allowedCount = tools?.filter(
    (tool) => shownRule(tool.toolName, tool.instancePolicyRule) !== "Deny",
  ).length;

  return (
    <CollapsibleSection
      title="Tool Policy"
      count={allowedCount}
      countLabel="Total allowed tools:"
      defaultOpen={false}
    >
      {isLoading && <p className="project-section-empty">Loading tools…</p>}

      {!isLoading && tools?.length === 0 && (
        <p className="project-section-empty">No tools registered.</p>
      )}

      {tools && tools.length > 0 && (
        <div className="tool-policy">
          <div className="tool-budget-total">
            <span className="tool-policy-text">
              <span className="tool-policy-name">Total budget</span>
              <span className="tool-policy-description">
                Caps tool calls per run across every tool that does not have its own budget
              </span>
            </span>
            <BudgetControls
              idPrefix="budget-total"
              kind="total"
              channel={budget.total}
              onChange={setTotal}
            />
          </div>

          {groupedTools.map(([category, categoryTools]) => (
            <CollapsibleSection key={category} title={category} count={categoryTools.length} defaultOpen={false}>
              {categoryTools.map((tool) => {
                const rule = shownRule(tool.toolName, tool.instancePolicyRule);
                const channel = budget.tools[tool.toolName];
                const locked = tool.userOverridable === false;
                const unavailable = !tool.available;
                const disabled = locked || unavailable;
                return (
                  <div
                    key={tool.toolName}
                    className={`tool-policy-row${disabled ? " tool-policy-row--locked" : ""}`}
                  >
                    <div className="tool-policy-line1">
                      <span className="tool-policy-text">
                        <span className="tool-policy-name">{tool.displayName}</span>
                        <span className="tool-policy-description">{tool.description}</span>
                        {unavailable && (
                          <span className="tool-policy-description">Not available on this client.</span>
                        )}
                      </span>
                      <label className="tool-access">
                        <Tooltip
                          content={
                            unavailable
                              ? "This tool is not available on this client. The saved rule is kept but cannot take effect here."
                              : locked
                                ? "The graph provides this tool and it cannot be changed."
                                : "What this tool may do. Deny blocks it entirely; HITL holds each call for approval."
                          }
                        >
                          <span className="tool-access-label">Tool Access</span>
                        </Tooltip>
                        <select
                          className={`fs-access-select fs-access-select--${rule.toLowerCase()} tool-policy-select`}
                          value={rule}
                          disabled={disabled}
                          onChange={(event) =>
                            setToolRule("instance", instanceId, tool.toolName, event.target.value as ToolPolicyRuleType)
                          }
                        >
                          {LEVELS.map((level) => (
                            <option key={level.value} value={level.value}>
                              {level.word}
                            </option>
                          ))}
                        </select>
                      </label>
                    </div>

                    <div className="tool-policy-line2">
                      <Tooltip
                        content={
                          unavailable
                            ? "This tool is not available on this client."
                            : locked
                              ? "The graph provides this tool and its budget cannot be changed."
                              : "Per-run call budget for this tool. Unchecked, the tool draws from the total budget."
                        }
                      >
                        <span className="tool-budget-label">Budget</span>
                      </Tooltip>
                      <BudgetControls
                        idPrefix={`budget-tool-${tool.toolName}`}
                        kind="tool"
                        channel={channel}
                        disabled={disabled}
                        onChange={(next) => setTool(tool.toolName, next)}
                      />
                    </div>
                  </div>
                );
              })}
            </CollapsibleSection>
          ))}
        </div>
      )}
    </CollapsibleSection>
  );
}
