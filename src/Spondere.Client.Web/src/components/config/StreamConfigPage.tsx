import { useEffect, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useConfigSurface } from "../../queries/useConfigSurface";
import { useArchetype } from "../../queries/useArchetype";
import { useStreamConfig, useApplyConfigOverride } from "../../queries/useStreamConfig";
import { useStreamToolPolicy } from "../../queries/useStreamToolPolicy";
import { useConfigStore } from "../../store/configStore";
import { useHubs } from "../../connection/HubContext";
import { queryKeys } from "../../queries/keys";
import { ConfigHeader } from "./ConfigHeader";
import { ConfigForm } from "./ConfigForm";
import { StreamToolPolicySection } from "./StreamToolPolicySection";
import { Modal } from "../ui/Modal";
import { isDirty, isToolDraftDirty, saveStreamOverrides, valueEquals } from "../../lib/configUtils";
import { saveStreamToolOverrides } from "../../lib/toolPolicySave";
import { scopeKey } from "../../lib/scopeKey";
import type { ConfigPageLayout } from "../../types/entities";
import type { ConfigSurface, StreamConfigDto } from "../../types/config";

interface StreamConfigPageProps {
  streamId: string;
  archetypeId: string;
  title: string;
}

// Stream config pane (inner tab): writes ConfigChanged events to the stream
// tape. Shares the presentational layer (ConfigHeader, ConfigForm) with the
// instance config viewport; only the save path differs. Overrides are events -
// save writes one per changed field, revert writes another.
export function StreamConfigPage({ streamId, archetypeId, title }: StreamConfigPageProps) {
  const { data: surface, isLoading: surfaceLoading } = useConfigSurface(archetypeId);
  const { data: archetype } = useArchetype(archetypeId);
  const { data: streamConfig } = useStreamConfig(streamId);

  const initStreamDraft = useConfigStore((s) => s.initStreamDraft);
  const updateValue = useConfigStore((s) => s.updateValue);
  const setUnsaved = useConfigStore((s) => s.setUnsaved);
  const clearStreamToolDraft = useConfigStore((s) => s.clearStreamToolDraft);
  const draft = useConfigStore((s) => s.streamDrafts[streamId]);
  const toolDraft = useConfigStore((s) => s.streamToolDrafts[streamId]);

  const applyOverride = useApplyConfigOverride();
  const { policy } = useHubs();
  const queryClient = useQueryClient();
  const { data: toolPolicy } = useStreamToolPolicy(streamId);
  const [toolSaving, setToolSaving] = useState(false);

  // The key awaiting a revert confirmation, or null when no confirmation is open.
  const [revertingKey, setRevertingKey] = useState<string | null>(null);

  // Seed the edit buffer from the effective profile once it is available.
  // init* is a no-op when a buffer already exists, so this never clobbers
  // unsaved edits.
  useEffect(() => {
    if (streamConfig) initStreamDraft(streamId, streamConfig.effectiveProfile);
  }, [streamConfig, streamId, initStreamDraft]);

  // Dirty is derived, never stored: the buffer differs from the effective
  // profile. After a save the stream config refetches, so this clears itself.
  const configDirty = isDirty(draft, streamConfig?.effectiveProfile);
  const toolDirty = isToolDraftDirty(toolDraft);
  const dirty = configDirty || toolDirty;
  const values = draft?.values ?? {};
  const sources = draft?.source ?? {};

  // Publish the derived flag for the viewport tab's unsaved indicator. Computed
  // before the loading return so the hook order stays stable.
  useEffect(() => {
    setUnsaved(scopeKey("stream", streamId), dirty);
  }, [streamId, dirty, setUnsaved]);

  if (surfaceLoading || !surface) {
    return <div className="config-page-loading">Loading config…</div>;
  }

  const layout: ConfigPageLayout = archetype?.layout ?? { sections: [] };

  // Fields the stream overrides - the effective value differs from the instance
  // base. Value-based, so a field reverted to its base value stops showing the
  // revert button (the revert is itself another event).
  const overriddenKeys = streamConfig ? overriddenKeysOf(streamConfig, surface) : new Set<string>();

  const handleChange = (key: string, value: unknown, source: string) =>
    updateValue("stream", streamId, key, value, source);

  // Revert an override: confirm, then write a ConfigChanged back to the base
  // value (overrides are events; reverting is another event) and
  // update the buffer to match. Requesting the revert only opens the
  // confirmation; the write happens on confirm.
  const handleRevert = (key: string) => {
    if (!streamConfig) return;
    setRevertingKey(key);
  };

  const handleConfirmRevert = () => {
    const key = revertingKey;
    if (!streamConfig || key === null) return;
    setRevertingKey(null);

    const baseEntry = streamConfig.baseProfile.values[key];
    const baseValue = baseEntry?.value ?? null;
    const baseSource = baseEntry?.source ?? "Embedded";
    applyOverride.mutate(
      { streamId, key, oldValue: currentValueOf(streamConfig, key), newValue: baseValue, source: baseSource },
      {
        onSuccess: () => {
          // Sync the buffer to the reverted value: the revert already wrote the
          // event, so once the stored value matches, the buffer reads clean.
          updateValue("stream", streamId, key, baseValue, baseSource);
        },
      },
    );
  };

  // Save persists the overrides whether or not they validate. No
  // success bookkeeping: the mutation refetches the stream config, against which
  // the buffer then reads clean.
  const handleSave = () => {
    if (configDirty && draft && streamConfig) {
      void Promise.allSettled(
        saveStreamOverrides(draft, streamConfig, (params) =>
          applyOverride.mutateAsync({ streamId, ...params }),
        ),
      );
    }
    if (toolDirty && toolDraft) {
      const instanceBase = Object.fromEntries(
        (toolPolicy ?? []).map((tool) => [tool.toolName, tool.instancePolicyRule]),
      );
      setToolSaving(true);
      void (async () => {
        try {
          await saveStreamToolOverrides(policy, streamId, toolDraft, instanceBase);
          await queryClient.invalidateQueries({ queryKey: queryKeys.streamToolPolicy(streamId) });
          clearStreamToolDraft(streamId);
        } finally {
          setToolSaving(false);
        }
      })();
    }
  };

  return (
    <div className="config-page">
      <ConfigHeader
        title={title}
        onSave={handleSave}
        saving={applyOverride.isPending || toolSaving}
        dirty={dirty}
      />
      <div className="config-page__content">
        <StreamToolPolicySection streamId={streamId} />

        <section className="instance-profile-section">
          <header className="instance-profile-header">
            <span className="instance-profile-title">Profile</span>
          </header>
          <ConfigForm
            surface={surface}
            layout={layout}
            values={values}
            sources={sources}
            issues={[...surface.issues]}
            overriddenKeys={overriddenKeys}
            onRevert={handleRevert}
            onChange={handleChange}
          />
        </section>
      </div>

      <Modal
        open={revertingKey !== null}
        onClose={() => setRevertingKey(null)}
        title="Revert override"
        message="Revert this override? The field returns to the instance value."
        buttons={[
          { label: "Cancel", onClick: () => setRevertingKey(null) },
          { label: "Revert", tone: "primary", onClick: handleConfirmRevert },
        ]}
      />
    </div>
  );
}

// Fields whose effective value differs from the instance base value. A fixed
// input is pinned on the graph, so it never renders and never carries an
// override badge.
function overriddenKeysOf(streamConfig: StreamConfigDto, surface: ConfigSurface): Set<string> {
  const fixedKeys = new Set(
    surface.inputs.filter((input) => input.fixedValue).map((input) => input.key),
  );
  const base = streamConfig.baseProfile.values;
  const effective = streamConfig.effectiveProfile.values;
  const keys = new Set([...Object.keys(base), ...Object.keys(effective)]);

  const overridden = new Set<string>();
  for (const key of keys) {
    if (fixedKeys.has(key)) continue;
    const baseValue = base[key]?.value ?? null;
    const effectiveValue = effective[key]?.value ?? null;
    if (!valueEquals(baseValue, effectiveValue)) {
      overridden.add(key);
    }
  }
  return overridden;
}

// The field's current effective value, read from the effective profile: the
// fold applied every override in tape order, so the effective value is the
// latest override's value, or the base value when the key has no override.
function currentValueOf(streamConfig: StreamConfigDto, key: string): unknown {
  return streamConfig.effectiveProfile.values[key]?.value ?? null;
}
