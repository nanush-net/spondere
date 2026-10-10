import { useEffect } from "react";
import { useInstance } from "../../queries/useInstance";
import { useConfigSurface } from "../../queries/useConfigSurface";
import { useArchetype } from "../../queries/useArchetype";
import { useInstanceProfileIssues } from "../../queries/useInstanceProfileIssues";
import { useStreamConfig, useApplyConfigOverride } from "../../queries/useStreamConfig";
import { useUpdateProfile } from "../../queries/useUpdateProfile";
import { useRoster } from "../../queries/useRoster";
import { useConfigStore, type ConfigDraft } from "../../store/configStore";
import { ConfigHeader } from "./ConfigHeader";
import { ConfigForm } from "./ConfigForm";
import type {
  ConfigEntry,
  ConfigPageLayout,
  Profile,
  StreamConfigDto,
} from "../../types/wire";
import { valueEquals } from "../../lib/configUtils";
import { scopeKey } from "../../lib/scopeKey";

interface ConfigPageProps {
  mode: "instance" | "stream";
  instanceId: string;
  archetypeId: string;
  streamId?: string; // required when mode === "stream"
  title: string;
}

// The single shared config form. Used by the instance config viewport (outer
// tab, edits the Instance Profile) and the stream config pane (inner tab,
// writes ConfigChanged events to the stream tape). The form is identical; the
// save path differs by mode. Save persists the profile whether or not it
// validates (D-CS-053); issues ride back in the result.
export function ConfigPage({ mode, instanceId, archetypeId, streamId, title }: ConfigPageProps) {
  const scopeId = mode === "instance" ? instanceId : (streamId ?? "");

  const { data: surface, isLoading: surfaceLoading } = useConfigSurface(archetypeId);
  const { data: archetype } = useArchetype(archetypeId);
  const { data: instance } = useInstance(instanceId);
  const { data: roster } = useRoster();
  const { data: streamConfig } = useStreamConfig(mode === "stream" ? (streamId ?? null) : null);

  // Instance mode only: whether this instance is on the roster.
  const promoted =
    mode === "instance" && (roster?.promoted.some((p) => p.instanceRef === instanceId) ?? false);

  // Instance mode: the stored profile's validation issues (e.g. a missing
  // model). Read-only - the same check the catalog row surfaces. Because save
  // now persists the profile (D-CS-053), after a save this reflects the
  // just-stored profile, valid or not - the single source of field issues.
  // Stream mode has no stored-profile issues to show here.
  const { data: profileIssues } = useInstanceProfileIssues(
    mode === "instance" ? instanceId : "",
  );

  const initInstanceDraft = useConfigStore((s) => s.initInstanceDraft);
  const initStreamDraft = useConfigStore((s) => s.initStreamDraft);
  const updateValue = useConfigStore((s) => s.updateValue);
  const setUnsaved = useConfigStore((s) => s.setUnsaved);
  const draft = useConfigStore((s) =>
    mode === "instance" ? s.instanceDrafts[scopeId] : s.streamDrafts[scopeId],
  );

  const updateProfile = useUpdateProfile();
  const applyOverride = useApplyConfigOverride(streamId ?? "");

  // Seed the edit buffer from the source profile once it is available. init* is
  // a no-op when a buffer already exists, so this never clobbers unsaved edits.
  useEffect(() => {
    if (mode === "instance") {
      if (instance) initInstanceDraft(instanceId, instance.profile);
    } else if (streamConfig) {
      initStreamDraft(scopeId, streamConfig.effectiveProfile);
    }
  }, [mode, instanceId, scopeId, instance, streamConfig, initInstanceDraft, initStreamDraft]);

  // The stored profile the buffer is measured against: the Instance Profile
  // (instance mode) or the stream's effective profile (stream mode).
  const storedProfile = mode === "instance" ? instance?.profile : streamConfig?.effectiveProfile;
  const values = draft?.values ?? {};

  // Dirty is derived, never stored: the buffer differs from the stored profile.
  // After a successful save the stored profile catches up (the instance cache is
  // updated, the stream config refetched), so this clears itself.
  const dirty = isDirty(draft, storedProfile);

  // Publish the derived flag for the viewport tab's unsaved indicator. Computed
  // before the loading return so the hook order stays stable.
  useEffect(() => {
    setUnsaved(scopeKey(mode, scopeId), dirty);
  }, [mode, scopeId, dirty, setUnsaved]);

  if (surfaceLoading || !surface) {
    return <div className="config-page-loading">Loading config…</div>;
  }

  const layout: ConfigPageLayout = archetype?.layout ?? { sections: [] };

  const handleChange = (key: string, value: unknown, source: string) =>
    updateValue(mode, scopeId, key, value, source);

  // Stream mode: fields the stream overrides - the effective value differs
  // from the instance base. Value-based, so a field reverted to its base value
  // stops showing the revert button (the revert is itself another event).
  const overriddenKeys =
    mode === "stream" && streamConfig ? overriddenKeysOf(streamConfig) : new Set<string>();

  // Revert an override: confirm, then write a ConfigChanged back to the base
  // value (D-CS-024 - overrides are events; reverting is another event) and
  // update the buffer to match.
  const handleRevert = (key: string) => {
    if (mode !== "stream" || !streamConfig) return;
    if (!window.confirm("Revert this override? The field returns to the instance value.")) {
      return;
    }

    const baseEntry = streamConfig.baseProfile.values[key];
    const baseValue = baseEntry?.value ?? null;
    applyOverride.mutate(
      { key, oldValue: currentValueOf(streamConfig, key), newValue: baseValue },
      {
        onSuccess: () => {
          // Sync the buffer to the reverted value: the revert already wrote the
          // event, so once the stored value matches, the buffer reads clean.
          updateValue(mode, scopeId, key, baseValue, baseEntry?.source ?? "FreeForm");
        },
      },
    );
  };

  // Save persists the profile whether or not it validates (D-CS-053). No
  // success bookkeeping here: the mutation updates the stored profile (instance
  // cache, or a stream-config refetch after the overrides land), against which
  // the buffer then reads clean and the issues surface.
  const handleSave = () => {
    if (!draft) return;
    if (mode === "instance") {
      updateProfile.mutate({ instanceId, profile: buildProfile(draft) });
    } else if (streamConfig) {
      void Promise.allSettled(saveStreamOverrides(draft, streamConfig, applyOverride.mutateAsync));
    }
  };

  const saving = updateProfile.isPending || applyOverride.isPending;

  return (
    <div className="config-page">
      <ConfigHeader
        title={title}
        onSave={handleSave}
        saving={saving}
        dirty={dirty}
        promoted={promoted}
      />
      <ConfigForm
        surface={surface}
        layout={layout}
        values={values}
        issues={[...surface.issues, ...(profileIssues ?? [])]}
        overriddenKeys={overriddenKeys}
        onRevert={handleRevert}
        onChange={handleChange}
      />
    </div>
  );
}

// Whether the edit buffer holds unsaved changes against the stored profile.
// Derived so there is no separate dirty flag to keep in sync. An absent stored
// profile (still loading) or absent buffer is not dirty.
function isDirty(draft: ConfigDraft | undefined, stored: Profile | undefined): boolean {
  if (!draft || !stored) return false;

  const keys = new Set([...Object.keys(draft.values), ...Object.keys(stored.values)]);
  for (const key of keys) {
    if (!valueEquals(draft.values[key], stored.values[key]?.value)) {
      return true;
    }
  }
  return false;
}

// Fields whose effective value differs from the instance base value.
function overriddenKeysOf(streamConfig: StreamConfigDto): Set<string> {
  const base = streamConfig.baseProfile.values;
  const effective = streamConfig.effectiveProfile.values;
  const keys = new Set([...Object.keys(base), ...Object.keys(effective)]);

  const overridden = new Set<string>();
  for (const key of keys) {
    const baseValue = base[key]?.value ?? null;
    const effectiveValue = effective[key]?.value ?? null;
    if (!valueEquals(baseValue, effectiveValue)) {
      overridden.add(key);
    }
  }
  return overridden;
}

// The field's current effective value: the latest override's new value, or the
// base profile value when the key has no override.
function currentValueOf(streamConfig: StreamConfigDto, key: string): unknown {
  const overrides = streamConfig.overrides.filter((o) => o.key === key);
  if (overrides.length > 0) return overrides[overrides.length - 1].newValue;
  return streamConfig.baseProfile.values[key]?.value ?? null;
}

// Instance mode: the buffer becomes the new Instance Profile.
function buildProfile(draft: ConfigDraft): Profile {
  const values: Record<string, ConfigEntry> = {};
  for (const [key, value] of Object.entries(draft.values)) {
    values[key] = { value, source: draft.source[key] ?? "FreeForm" };
  }
  return { values };
}

// Stream mode: one ConfigChanged override per changed field. Compare the buffer
// against the base profile to find changed keys; the old value is the base
// value, the new value is the buffer value.
function saveStreamOverrides(
  draft: ConfigDraft,
  streamConfig: StreamConfigDto,
  apply: (params: { key: string; oldValue: unknown; newValue: unknown }) => Promise<unknown>,
): Promise<unknown>[] {
  const applied: Promise<unknown>[] = [];

  for (const [key, value] of Object.entries(draft.values)) {
    const oldValue = streamConfig.baseProfile.values[key]?.value ?? null;
    if (valueEquals(oldValue, value)) continue;
    applied.push(apply({ key, oldValue, newValue: value }));
  }

  return applied;
}
