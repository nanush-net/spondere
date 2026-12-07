import { useEffect } from "react";
import { useInstanceDispatchPolicy } from "../../queries/useInstanceDispatchPolicy";
import { useInstances } from "../../queries/useInstances";
import { useConfigStore } from "../../store/configStore";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { Tooltip } from "../ui/Tooltip";

interface InstanceDispatchPolicySectionProps {
  instanceId: string;
}

// The instance's dispatch grants: the targets its dispatch tool may reach. A
// grant covers every stream of the target, including ones created later. The
// whole set saves with the page's Save, like the tool policy.
export function InstanceDispatchPolicySection({ instanceId }: InstanceDispatchPolicySectionProps) {
  const { data: grants, isLoading } = useInstanceDispatchPolicy(instanceId);
  const { data: instances } = useInstances();
  const initDispatchDraft = useConfigStore((s) => s.initInstanceDispatchDraft);
  const setRules = useConfigStore((s) => s.setInstanceDispatchRules);
  const draft = useConfigStore((s) => s.instanceDispatchDrafts[instanceId]);

  useEffect(() => {
    if (!grants) return;
    initDispatchDraft(instanceId, grants);
  }, [grants, instanceId, initDispatchDraft]);

  const shown = draft?.rules ?? grants ?? [];

  const isGranted = (targetInstanceId: string) =>
    shown.some((rule) => rule.instanceId === targetInstanceId);

  const toggle = (targetInstanceId: string) => {
    if (isGranted(targetInstanceId)) {
      setRules(instanceId, shown.filter((rule) => rule.instanceId !== targetInstanceId));
      return;
    }
    setRules(instanceId, [...shown, { instanceId: targetInstanceId }]);
  };

  return (
    <CollapsibleSection
      title="Dispatch Policy"
      count={shown.length}
      countLabel="Grants:"
      defaultOpen={false}
    >
      {isLoading && <p className="project-section-empty">Loading dispatch grants…</p>}

      {!isLoading && !instances?.length && (
        <p className="project-section-empty">No instances to dispatch to.</p>
      )}

      {!isLoading && instances?.map((instance) => (
        <div key={instance.id} className="tool-policy-row">
          <div className="tool-policy-line1">
            <span className="tool-policy-text">
              <span className="tool-policy-name">{instance.name ?? instance.id}</span>
              {instance.description && (
                <span className="tool-policy-description">{instance.description}</span>
              )}
            </span>
            <label className="tool-access">
              <Tooltip content="Allow this instance to dispatch work to the target, on any of its streams.">
                <span className="tool-access-label">Allow Dispatch</span>
              </Tooltip>
              <input
                type="checkbox"
                className="budget-checkbox"
                checked={isGranted(instance.id)}
                onChange={() => toggle(instance.id)}
              />
            </label>
          </div>
        </div>
      ))}
    </CollapsibleSection>
  );
}
