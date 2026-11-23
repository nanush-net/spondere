import { useEffect } from "react";
import { useInstance } from "../../queries/useInstance";
import { useConfigSurface } from "../../queries/useConfigSurface";
import { useArchetype } from "../../queries/useArchetype";
import { useInstanceProfileIssues } from "../../queries/useInstanceProfileIssues";
import { useRoster } from "../../queries/useRoster";
import { useUpdateProfile } from "../../queries/useUpdateProfile";
import { useRenameInstance } from "../../queries/useRenameInstance";
import { useConfigStore } from "../../store/configStore";
import { ConfigHeader } from "./ConfigHeader";
import { ConfigForm } from "./ConfigForm";
import { InstanceDescriptionSection } from "./InstanceDescriptionSection";
import { InstanceToolPolicySection } from "./InstanceToolPolicySection";
import { isDirty, buildProfile } from "../../lib/configUtils";
import { scopeKey } from "../../lib/scopeKey";
import { useNavigation } from "../shell/NavigationContext";
import type { ConfigPageLayout } from "../../types/entities";

interface InstanceConfigPageProps {
  instanceId: string;
  archetypeId: string;
  title: string;
}

// Instance config viewport (outer tab): edits the Instance Profile. Save
// persists the profile whether or not it validates; issues ride back
// in the result. Shares the presentational layer (ConfigHeader, ConfigForm) with
// the stream config pane; only the save path differs.
export function InstanceConfigPage({
  instanceId,
  archetypeId,
  title,
}: InstanceConfigPageProps) {
  const { openArchetypeEditor } = useNavigation();
  const { data: surface, isLoading: surfaceLoading } = useConfigSurface(archetypeId);
  const { data: archetype } = useArchetype(archetypeId);
  const { data: instance } = useInstance(instanceId);
  const { data: roster } = useRoster();
  const { data: profileIssues } = useInstanceProfileIssues(instanceId);

  const initInstanceDraft = useConfigStore((s) => s.initInstanceDraft);
  const updateValue = useConfigStore((s) => s.updateValue);
  const unsetValue = useConfigStore((s) => s.unsetValue);
  const setUnsaved = useConfigStore((s) => s.setUnsaved);
  const draft = useConfigStore((s) => s.instanceDrafts[instanceId]);

  const updateProfile = useUpdateProfile();
  const renameInstance = useRenameInstance();

  // Seed the edit buffer from the stored profile once it is available. init* is
  // a no-op when a buffer already exists, so this never clobbers unsaved edits.
  useEffect(() => {
    if (instance) initInstanceDraft(instanceId, instance.profile);
  }, [instance, instanceId, initInstanceDraft]);

  // Dirty is derived, never stored: the buffer differs from the stored profile.
  // After a successful save the instance cache catches up, so this clears itself.
  const dirty = isDirty(draft, instance?.profile);
  const values = draft?.values ?? {};
  const sources = draft?.source ?? {};

  // Publish the derived flag for the viewport tab's unsaved indicator. Computed
  // before the loading return so the hook order stays stable.
  useEffect(() => {
    setUnsaved(scopeKey("instance", instanceId), dirty);
  }, [instanceId, dirty, setUnsaved]);

  if (surfaceLoading || !surface) {
    return <div className="config-page-loading">Loading config…</div>;
  }

  const layout: ConfigPageLayout = archetype?.layout ?? { sections: [] };
  const promoted = roster?.promoted.some((p) => p.instanceRef === instanceId) ?? false;

  // Prefer the live instance name over the tab-config snapshot, so a
  // rename reflects immediately; the snapshot is the fallback until it loads.
  const instanceTitle = instance?.name ?? title;

  const handleChange = (key: string, value: unknown, source: string) =>
    updateValue("instance", instanceId, key, value, source);

  // Clearing a field drops the key from the buffer, so on save the instance
  // profile drops it and the field inherits the graph value again.
  const handleUnset = (key: string) => unsetValue("instance", instanceId, key);

  // Save persists the profile whether or not it validates. No success
  // bookkeeping: the mutation updates the stored profile, against which the
  // buffer then reads clean and the issues surface.
  const handleSave = () => {
    if (!draft) return;
    updateProfile.mutate({ instanceId, profile: buildProfile(draft) });
  };

  return (
    <div className="config-page">
      <ConfigHeader
        label="Instance"
        title={instanceTitle}
        onSave={handleSave}
        saving={updateProfile.isPending}
        dirty={dirty}
        promoted={promoted}
        onOpenArchetype={() => openArchetypeEditor(archetypeId, archetype?.name ?? "Untitled")}
        onRenameTitle={(next) => renameInstance.mutate({ instanceId, name: next })}
      />
      <div className="config-page__content">
        {/* Two sections: what the instance is (description), then how it runs
            (profile). Each saves independently. */}
        <InstanceDescriptionSection instanceId={instanceId} description={instance?.description} />

        <InstanceToolPolicySection instanceId={instanceId} />

        <section className="instance-profile-section">
          <header className="instance-profile-header">
            <span className="instance-profile-title">Profile</span>
          </header>
          <ConfigForm
            surface={surface}
            layout={layout}
            values={values}
            sources={sources}
            issues={[...surface.issues, ...(profileIssues ?? [])]}
            onUnset={handleUnset}
            onChange={handleChange}
          />
        </section>
      </div>
    </div>
  );
}
