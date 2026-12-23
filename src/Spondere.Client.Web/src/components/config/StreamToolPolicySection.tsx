import { useEffect } from "react";
import { Undo2 } from "lucide-react";
import { useStreamToolPolicy } from "../../queries/useStreamToolPolicy";
import { useStreamConfig, useApplyConfigOverride } from "../../queries/useStreamConfig";
import type { ToolPolicyRuleType } from "../../types/entities";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { Tooltip } from "../ui/Tooltip";
import { IconButton } from "../ui/IconButton";
import { BudgetControls } from "./BudgetControls";
import { useBudgetDraft } from "./useBudgetDraft";
import { useConfigStore } from "../../store/configStore";
import { valueEquals } from "../../lib/configUtils";
import { BUDGET_KEY } from "../../lib/budget";
import { LEVELS } from "../projects/fileAccessTree";
import { groupBy } from "../../lib/groupBy";

interface StreamToolPolicySectionProps {
  streamId: string;
}

// The stream's effective tool policy. The select shows the effective rule;
// picking the instance base value clears the override, anything else narrows
// to the picked value. The budget card edits the stream's budget override;
// the revert control writes the instance base value back as an override, the
// same write-then-sync pattern the field-level revert uses.
export function StreamToolPolicySection({ streamId }: StreamToolPolicySectionProps) {
  const { data: tools, isLoading } = useStreamToolPolicy(streamId);
  const { data: streamConfig } = useStreamConfig(streamId);
  const applyOverride = useApplyConfigOverride();

  const initToolDraft = useConfigStore((s) => s.initStreamToolDraft);
  const setToolRule = useConfigStore((s) => s.setToolRule);
  const toolDraft = useConfigStore((s) => s.streamToolDrafts[streamId]);
  const updateValue = useConfigStore((s) => s.updateValue);
  const removeValue = useConfigStore((s) => s.unsetValue);

  const { budget, setTotal, setTool } = useBudgetDraft("stream", streamId);

  useEffect(() => {
    if (!tools) return;
    initToolDraft(
      streamId,
      Object.fromEntries(
        tools.map((tool) => [tool.toolName, tool.streamEffective ?? tool.instancePolicyRule]),
      ),
    );
  }, [tools, streamId, initToolDraft]);

  const shownRule = (toolName: string, shown: ToolPolicyRuleType) =>
    toolDraft?.rules[toolName] ?? shown;

  const baseBudget = streamConfig?.baseProfile.values[BUDGET_KEY]?.value;
  const effectiveBudget = streamConfig?.effectiveProfile.values[BUDGET_KEY]?.value;
  const budgetOverridden = !valueEquals(baseBudget ?? null, effectiveBudget ?? null);

  // Revert the stream's budget to the instance base. The override fold starts
  // from the base profile and removes the key on a null override, so restoring
  // the base means writing the base value when there is one, or null when the
  // instance sets no budget. The draft is synced to match, so the page reads clean.
  const handleRevertBudget = () => {
    if (!streamConfig) return;
    const base = baseBudget ?? null;
    applyOverride.mutate(
      {
        streamId,
        key: BUDGET_KEY,
        oldValue: effectiveBudget ?? null,
        newValue: base,
        source: "Embedded",
      },
      {
        onSuccess: () => {
          if (base === null) {
            removeValue("stream", streamId, BUDGET_KEY);
          } else {
            updateValue("stream", streamId, BUDGET_KEY, base, "Embedded");
          }
        },
      },
    );
  };

  const visible = tools?.filter((tool) => tool.instancePolicyRule !== "Deny");
  const groupedVisible = visible ? [...groupBy(visible, (tool) => tool.category).entries()] : [];
  const allowedCount = visible?.filter(
    (tool) => shownRule(tool.toolName, tool.streamEffective ?? tool.instancePolicyRule) !== "Deny",
  ).length;

  return (
    <CollapsibleSection
      title="Tool Policy"
      count={allowedCount}
      countLabel="Total allowed tools:"
      defaultOpen={false}
    >
      {isLoading && <p className="project-section-empty">Loading tools…</p>}

      {!isLoading && visible?.length === 0 && (
        <p className="project-section-empty">No tools available. The instance denies them all.</p>
      )}

      {visible && visible.length > 0 && (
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
            {budgetOverridden && (
              <IconButton
                icon={Undo2}
                tooltip="Revert to the instance budget"
                framed
                size={22}
                iconSize={12}
                onClick={handleRevertBudget}
              />
            )}
          </div>

          {groupedVisible.map(([category, categoryTools]) => (
            <CollapsibleSection key={category} title={category} count={categoryTools.length} defaultOpen={false}>
              {categoryTools.map((tool) => {
                const effective = tool.streamEffective ?? tool.instancePolicyRule;
                const rule = shownRule(tool.toolName, effective);
                const overridden = tool.streamOverride !== null;
                const channel = budget.tools[tool.toolName];
                const locked = tool.userOverridable === false;
                return (
                  <div
                    key={tool.toolName}
                    className={`tool-policy-row${overridden ? " config-field--set" : ""}${locked ? " tool-policy-row--locked" : ""}`}
                  >
                    <div className="tool-policy-line1">
                      <span className="tool-policy-text">
                        <span className="tool-policy-name">{tool.displayName}</span>
                        <span className="tool-policy-description">{tool.description}</span>
                      </span>
                      <label className="tool-access">
                        <Tooltip
                          content={
                            locked
                              ? "The graph provides this tool and it cannot be changed."
                              : "What this tool may do. Deny blocks it entirely; HITL holds each call for approval. Picking the instance value clears the override."
                          }
                        >
                          <span className="tool-access-label">Tool Access</span>
                        </Tooltip>
                        <select
                          className={`fs-access-select fs-access-select--${rule.toLowerCase()} tool-policy-select`}
                          value={rule}
                          disabled={locked}
                          onChange={(event) =>
                            setToolRule("stream", streamId, tool.toolName, event.target.value as ToolPolicyRuleType)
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
                          locked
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
                        disabled={locked}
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
