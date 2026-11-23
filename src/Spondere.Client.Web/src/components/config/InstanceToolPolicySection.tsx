import { useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../../connection/HubContext";
import { queryKeys } from "../../queries/keys";
import { useInstanceToolPolicy } from "../../queries/useInstanceToolPolicy";
import type { ToolPolicyRuleType } from "../../types/entities";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { LEVELS } from "../projects/fileAccessTree";

interface InstanceToolPolicySectionProps {
  instanceId: string;
}

// The instance's tool policy: every registered tool with its rule. A write
// replaces the whole rule set, so the change is applied to the full list the
// query returned and sent back in one call.
export function InstanceToolPolicySection({ instanceId }: InstanceToolPolicySectionProps) {
  const { policy: policyHub } = useHubs();
  const queryClient = useQueryClient();
  const { data: tools, isLoading } = useInstanceToolPolicy(instanceId);

  const changeRule = async (toolName: string, rule: ToolPolicyRuleType) => {
    if (!tools) return;
    const rules = tools.map((tool) => ({
      toolName: tool.toolName,
      policyRule: tool.toolName === toolName ? rule : tool.instancePolicyRule,
    }));
    await policyHub.invoke("WriteInstanceToolRules", instanceId, rules);
    await queryClient.invalidateQueries({ queryKey: queryKeys.instanceToolPolicy(instanceId) });
  };

  return (
    <CollapsibleSection title="Tool Policy" count={tools?.length} defaultOpen={false}>
      {isLoading && <p className="project-section-empty">Loading tools…</p>}

      {!isLoading && tools?.length === 0 && (
        <p className="project-section-empty">No tools registered.</p>
      )}

      {tools && tools.length > 0 && (
        <div className="tool-policy">
          {tools.map((tool) => (
            <div key={tool.toolName} className="tool-policy-row">
              <span className="tool-policy-text">
                <span className="tool-policy-name">{tool.displayName}</span>
                <span className="tool-policy-description">{tool.description}</span>
              </span>
              <select
                className={`fs-access-select fs-access-select--${tool.instancePolicyRule.toLowerCase()} tool-policy-select`}
                value={tool.instancePolicyRule}
                onChange={(event) => void changeRule(tool.toolName, event.target.value as ToolPolicyRuleType)}
              >
                {LEVELS.map((level) => (
                  <option key={level.value} value={level.value}>
                    {level.word}
                  </option>
                ))}
              </select>
            </div>
          ))}
        </div>
      )}
    </CollapsibleSection>
  );
}
