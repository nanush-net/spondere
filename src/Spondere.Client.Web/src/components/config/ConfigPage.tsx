import { useEffect } from "react";
import { useRoster } from "../../queries/useRoster";
import { useConfigSurface } from "../../queries/useConfigSurface";
import { useArchetype } from "../../queries/useArchetype";
import { useStreamConfig, useApplyConfigOverride } from "../../queries/useStreamConfig";
import { useUpdateProfile } from "../../queries/useUpdateProfile";
import { useConfigStore, type ConfigDraft } from "../../store/configStore";
import { ConfigHeader } from "./ConfigHeader";
import { ConfigForm } from "./ConfigForm";
import type {
  ConfigEntry,
  ConfigPageLayout,
  Profile,
  StreamConfigDto,
} from "../../types/wire";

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
// save path differs by mode.
export function ConfigPage({ mode, instanceId, archetypeId, streamId, title }: ConfigPageProps) {
  const scopeId = mode === "instance" ? instanceId : (streamId ?? "");

  const { data: surface, isLoading: surfaceLoading } = useConfigSurface(archetypeId);
  const { data: archetype } = useArchetype(archetypeId);
  const { data: roster } = useRoster();
  const { data: streamConfig } = useStreamConfig(mode === "stream" ? (streamId ?? null) : null);

  const initInstanceDraft = useConfigStore((s) => s.initInstanceDraft);
  const initStreamDraft = useConfigStore((s) => s.initStreamDraft);
  const updateValue = useConfigStore((s) => s.updateValue);
  const markSaved = useConfigStore((s) => s.markSaved);
  const draft = useConfigStore((s) =>
    mode === "instance" ? s.instanceDrafts[scopeId] : s.streamDrafts[scopeId],
  );

  const updateProfile = useUpdateProfile();
  const applyOverride = useApplyConfigOverride(streamId ?? "");

  // Seed the draft from the source profile once it is available. init* is a
  // no-op when a draft already exists, so this never clobbers unsaved edits.
  useEffect(() => {
    if (mode === "instance") {
      const instance = roster?.instances.find((i) => i.id === instanceId);
      if (instance) initInstanceDraft(instanceId, instance.profile);
    } else if (streamConfig) {
      initStreamDraft(scopeId, streamConfig.effectiveProfile);
    }
  }, [mode, instanceId, scopeId, roster, streamConfig, initInstanceDraft, initStreamDraft]);

  if (surfaceLoading || !surface) {
    return <div className="config-page-loading">Loading config…</div>;
  }

  const layout: ConfigPageLayout = archetype?.layout ?? { sections: [] };
  const values = draft?.values ?? {};

  const handleChange = (key: string, value: unknown, source: string) =>
    updateValue(mode, scopeId, key, value, source);

  // Stream mode: fields the stream overrides - the effective value differs
  // from the instance base. Value-based, so a field reverted to its base value
  // stops showing the revert button (the revert is itself another event).
  const overriddenKeys =
    mode === "stream" && streamConfig ? overriddenKeysOf(streamConfig) : new Set<string>();

  // Revert an override: confirm, then write a ConfigChanged back to the base
  // value (D-CS-024 - overrides are events; reverting is another event) and
  // update the draft to match.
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
          // Sync the draft to the reverted value, then clear dirty: the revert
          // already wrote the event, nothing is pending.
          updateValue(mode, scopeId, key, baseValue, baseEntry?.source ?? "FreeForm");
          markSaved(mode, scopeId);
        },
      },
    );
  };

  const handleSave = () => {
    if (!draft) return;
    if (mode === "instance") {
      updateProfile.mutate(
        { instanceId, profile: buildProfile(draft) },
        {
          onSuccess: (result) => {
            if (result.success) markSaved(mode, scopeId);
          },
        },
      );
    } else if (streamConfig) {
      const applied = saveStreamOverrides(draft, streamConfig, applyOverride.mutateAsync);
      void Promise.allSettled(applied).then((results) => {
        if (results.every((r) => r.status === "fulfilled")) markSaved(mode, scopeId);
      });
    }
  };

  const saving = updateProfile.isPending || applyOverride.isPending;

  return (
    <div className="config-page">
      <ConfigHeader
        title={title}
        onSave={handleSave}
        saving={saving}
        dirty={draft?.dirty ?? false}
      />
      <ConfigForm
        surface={surface}
        layout={layout}
        values={values}
        issues={surface.issues}
        overriddenKeys={overriddenKeys}
        onRevert={handleRevert}
        onChange={handleChange}
      />
    </div>
  );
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
    if (JSON.stringify(baseValue) !== JSON.stringify(effectiveValue)) {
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

// Instance mode: the draft becomes the new Instance Profile.
function buildProfile(draft: ConfigDraft): Profile {
  const values: Record<string, ConfigEntry> = {};
  for (const [key, value] of Object.entries(draft.values)) {
    values[key] = { value, source: draft.source[key] ?? "FreeForm" };
  }
  return { values };
}

// Stream mode: one ConfigChanged override per changed field. Compare the draft
// against the base profile to find changed keys; the old value is the base
// value, the new value is the draft value.
function saveStreamOverrides(
  draft: ConfigDraft,
  streamConfig: StreamConfigDto,
  apply: (params: { key: string; oldValue: unknown; newValue: unknown }) => Promise<unknown>,
): Promise<unknown>[] {
  const applied: Promise<unknown>[] = [];

  for (const [key, value] of Object.entries(draft.values)) {
    const oldValue = streamConfig.baseProfile.values[key]?.value ?? null;
    if (JSON.stringify(oldValue) === JSON.stringify(value)) continue;
    applied.push(apply({ key, oldValue, newValue: value }));
  }

  return applied;
}
