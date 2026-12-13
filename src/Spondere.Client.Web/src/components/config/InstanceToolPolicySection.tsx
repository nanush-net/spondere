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

// The instance's tool policy: every registered tool with its rule. Rule edits
// land in the tool draft and persist on the page's Save, which replaces the
// whole rule set. The budget lives in the config draft (reserved budget key)
// and rides the same Save.
export function InstanceToolPolicySection({ instanceId }: InstanceToolPolicySectionProps) {
  const { data: tools, isLoading } = useInstanceToolPolicy(instanceId);
  // Tools the graph provides without user override do not render as editable rows.
  // The draft still seeds from the full list so hidden rows round-trip their rules on save.
  const visibleTools = tools?.filter((tool) => tool.userOverridable !== false);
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

  const groupedTools = visibleTools ? [...groupBy(visibleTools, (tool) => tool.category).entries()] : [];

  const shownRule = (toolName: string, stored: ToolPolicyRuleType) =>
    toolDraft?.rules[toolName] ?? stored;

  const allowedCount = visibleTools?.filter(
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

      {visibleTools && visibleTools.length > 0 && (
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
                return (
                  <div key={tool.toolName} className="tool-policy-row">
                    <div className="tool-policy-line1">
                      <span className="tool-policy-text">
                        <span className="tool-policy-name">{tool.displayName}</span>
                        <span className="tool-policy-description">{tool.description}</span>
                      </span>
                      <label className="tool-access">
                        <Tooltip content="What this tool may do. Deny blocks it entirely; HITL holds each call for approval.">
                          <span className="tool-access-label">Tool Access</span>
                        </Tooltip>
                        <select
                          className={`fs-access-select fs-access-select--${rule.toLowerCase()} tool-policy-select`}
                          value={rule}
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
                      <Tooltip content="Per-run call budget for this tool. Unchecked, the tool draws from the total budget.">
                        <span className="tool-budget-label">Budget</span>
                      </Tooltip>
                      <BudgetControls
                        idPrefix={`budget-tool-${tool.toolName}`}
                        kind="tool"
                        channel={channel}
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
