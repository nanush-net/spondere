import { useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../../connection/HubContext";
import { queryKeys } from "../../queries/keys";
import { useStreamToolPolicy } from "../../queries/useStreamToolPolicy";
import type { ToolPolicyRuleType } from "../../types/entities";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { LEVELS } from "../projects/fileAccessTree";

interface StreamToolPolicySectionProps {
  streamId: string;
}

// The stream's effective tool policy. The select shows the effective rule;
// picking the instance base value clears the override, anything else narrows
// to the picked value. A row whose override is set carries the same border
// stripe the config form uses for a field with its own value.
export function StreamToolPolicySection({ streamId }: StreamToolPolicySectionProps) {
  const { policy: policyHub } = useHubs();
  const queryClient = useQueryClient();
  const { data: tools, isLoading } = useStreamToolPolicy(streamId);

  const changeRule = async (toolName: string, instanceBase: ToolPolicyRuleType, selected: ToolPolicyRuleType) => {
    const restriction = selected === instanceBase ? null : selected;
    await policyHub.invoke("WriteStreamToolPolicyOverride", streamId, toolName, restriction);
    await queryClient.invalidateQueries({ queryKey: queryKeys.streamToolPolicy(streamId) });
  };

  const visible = tools?.filter((tool) => tool.instancePolicyRule !== "Deny");

  return (
    <CollapsibleSection title="Tool Policy" count={visible?.length} defaultOpen={false}>
      {isLoading && <p className="project-section-empty">Loading tools…</p>}

      {!isLoading && visible?.length === 0 && (
        <p className="project-section-empty">No tools available. The instance denies them all.</p>
      )}

      {visible && visible.length > 0 && (
        <div className="tool-policy">
          {visible.map((tool) => {
            const shown = tool.streamEffective ?? tool.instancePolicyRule;
            const overridden = tool.streamOverride !== null;
            return (
              <div
                key={tool.toolName}
                className={`tool-policy-row${overridden ? " config-field--set" : ""}`}
              >
                <span className="tool-policy-text">
                  <span className="tool-policy-name">{tool.displayName}</span>
                  <span className="tool-policy-description">{tool.description}</span>
                </span>
                <select
                  className={`fs-access-select fs-access-select--${shown.toLowerCase()} tool-policy-select`}
                  value={shown}
                  onChange={(event) =>
                    void changeRule(tool.toolName, tool.instancePolicyRule, event.target.value as ToolPolicyRuleType)
                  }
                >
                  {LEVELS.map((level) => (
                    <option key={level.value} value={level.value}>
                      {level.word}
                    </option>
                  ))}
                </select>
              </div>
            );
          })}
        </div>
      )}
    </CollapsibleSection>
  );
}
