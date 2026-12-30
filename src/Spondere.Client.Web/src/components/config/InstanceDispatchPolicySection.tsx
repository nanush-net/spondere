import { useEffect, useMemo } from "react";
import { useInstanceDispatchPolicy } from "../../queries/useInstanceDispatchPolicy";
import { useInstances } from "../../queries/useInstances";
import { useConfigStore } from "../../store/configStore";
import type { DispatchRule } from "../../types/entities";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { Tooltip } from "../ui/Tooltip";

interface InstanceDispatchPolicySectionProps {
  instanceId: string;
}

// The instance's dispatch grants: the targets its dispatch tool may reach. A
// grant covers every stream of the target, including ones created later. The
// whole set saves with the page's Save, like the tool policy. A grant whose
// target this client cannot resolve is shown as unavailable; its rule is kept
// and can be removed here.
export function InstanceDispatchPolicySection({ instanceId }: InstanceDispatchPolicySectionProps) {
  const { data: grants, isLoading } = useInstanceDispatchPolicy(instanceId);
  const { data: instances } = useInstances();
  const initDispatchDraft = useConfigStore((s) => s.initInstanceDispatchDraft);
  const setRules = useConfigStore((s) => s.setInstanceDispatchRules);
  const draft = useConfigStore((s) => s.instanceDispatchDrafts[instanceId]);

  const storedRules = useMemo<DispatchRule[]>(
    () => (grants ?? []).map((grant) => ({ instanceId: grant.instanceId })),
    [grants],
  );

  const availability = useMemo(
    () => new Map((grants ?? []).map((grant) => [grant.instanceId, grant.available])),
    [grants],
  );

  useEffect(() => {
    if (!grants) return;
    initDispatchDraft(instanceId, storedRules);
  }, [grants, storedRules, instanceId, initDispatchDraft]);

  const shown = draft?.rules ?? storedRules;

  const isGranted = (targetInstanceId: string) =>
    shown.some((rule) => rule.instanceId === targetInstanceId);

  const toggle = (targetInstanceId: string) => {
    if (isGranted(targetInstanceId)) {
      setRules(instanceId, shown.filter((rule) => rule.instanceId !== targetInstanceId));
      return;
    }
    setRules(instanceId, [...shown, { instanceId: targetInstanceId }]);
  };

  const unavailableGrants = shown.filter((rule) => availability.get(rule.instanceId) === false);
  const hasContent = (instances?.length ?? 0) > 0 || unavailableGrants.length > 0;

  return (
    <CollapsibleSection
      title="Dispatch Policy"
      count={shown.length}
      countLabel="Grants:"
      defaultOpen={false}
    >
      {isLoading && <p className="project-section-empty">Loading dispatch grants…</p>}

      {!isLoading && !hasContent && (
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

      {!isLoading && unavailableGrants.map((rule) => (
        <div key={rule.instanceId} className="tool-policy-row tool-policy-row--locked">
          <div className="tool-policy-line1">
            <span className="tool-policy-text">
              <span className="tool-policy-name">{rule.instanceId}</span>
              <span className="tool-policy-description">
                Not available on this client. The grant is kept until it is removed here.
              </span>
            </span>
            <label className="tool-access">
              <Tooltip content="This instance cannot be resolved from this client. Uncheck to revoke the grant.">
                <span className="tool-access-label">Allow Dispatch</span>
              </Tooltip>
              <input
                type="checkbox"
                className="budget-checkbox"
                checked
                onChange={() => toggle(rule.instanceId)}
              />
            </label>
          </div>
        </div>
      ))}
    </CollapsibleSection>
  );
}
