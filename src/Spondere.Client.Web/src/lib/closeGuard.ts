import { Actions, type Model, TabNode } from "flexlayout-react";
import { useEditorStore } from "../store/editorStore";
import { useConfigStore } from "../store/configStore";
import { scopeKey } from "./scopeKey";
import { buildProfile, saveStreamOverrides } from "./configUtils";
import { TabComponents } from "../layout/tabComponents";
import type { Profile } from "../types/entities";
import type { StreamConfigDto } from "../types/config";

// One close path for every viewport tab. The guard resolves a tab's
// dirty state from the surface that owns it, saves it through the matching hub
// call on demand, and performs the actual model close. The outer Layout's
// onAction and the middle-click handler both route here, so the guard and the
// close live in one place - never spread across the components.

export type TabCloseTarget =
  | { kind: "archetype"; editorKey: string }
  | { kind: "instance-config"; instanceId: string }
  | { kind: "stream-config"; streamId: string };

// The hub calls the guard needs to save each surface. The owning component
// (App, ViewportContent) builds this from its hooks, so the guard stays free of
// React and hook wiring.
export interface TabSaveActions {
  saveArchetype: (editorKey: string) => Promise<unknown>;
  updateProfile: (params: { instanceId: string; profile: Profile }) => Promise<unknown>;
  applyOverride: (params: {
    streamId: string;
    key: string;
    oldValue: unknown;
    newValue: unknown;
    source: string;
  }) => Promise<unknown>;
  readStreamConfig: (streamId: string) => StreamConfigDto | null | undefined;
}

// Resolve a tab to its close target from the tab's component and config. Null
// for tabs with no unsaved concept (roster, admin, catalog, the stream Chat and
// Live Graph panes). Only the outer layout is queried, so a 'viewport' tab is
// the stream viewport whose stream config pane owns the unsaved state.
export function resolveTabCloseTarget(model: Model, tabId: string): TabCloseTarget | null {
  const node = model.getNodeById(tabId);
  if (!(node instanceof TabNode)) return null;
  const config = node.getConfig() ?? {};

  switch (node.getComponent()) {
    case TabComponents.archetypeEditor:
      return config.archetypeId ? { kind: "archetype", editorKey: config.archetypeId } : null;
    case TabComponents.config:
      return config.instanceId ? { kind: "instance-config", instanceId: config.instanceId } : null;
    case TabComponents.viewport:
      return config.streamId ? { kind: "stream-config", streamId: config.streamId } : null;
    default:
      return null;
  }
}

// Whether the tab has unsaved changes, read from the surface that owns the
// signal - never recomputed here.
export function isTargetDirty(target: TabCloseTarget): boolean {
  switch (target.kind) {
    case "archetype":
      return useEditorStore.getState().editors[target.editorKey]?.isDirty ?? false;
    case "instance-config":
      return useConfigStore.getState().unsaved[scopeKey("instance", target.instanceId)] ?? false;
    case "stream-config":
      return useConfigStore.getState().unsaved[scopeKey("stream", target.streamId)] ?? false;
  }
}

// Save the tab's pending changes through the matching hub call. Archetypes save
// the editor document; instance config saves the profile; stream config writes
// one override event per changed field.
export async function saveTarget(
  target: TabCloseTarget,
  actions: TabSaveActions,
): Promise<void> {
  switch (target.kind) {
    case "archetype":
      await actions.saveArchetype(target.editorKey);
      return;
    case "instance-config": {
      const draft = useConfigStore.getState().instanceDrafts[target.instanceId];
      if (draft) {
        await actions.updateProfile({
          instanceId: target.instanceId,
          profile: buildProfile(draft),
        });
      }
      return;
    }
    case "stream-config": {
      const draft = useConfigStore.getState().streamDrafts[target.streamId];
      const streamConfig = actions.readStreamConfig(target.streamId);
      if (!draft || !streamConfig) return;
      await Promise.allSettled(
        saveStreamOverrides(draft, streamConfig, (params) =>
          actions.applyOverride({ streamId: target.streamId, ...params }),
        ),
      );
      return;
    }
  }
}

// Perform the close: dispatch the delete action on the tab's own model, then
// drop the surface's editing state. Uses model.doAction directly, which
// bypasses Layout.onAction - no re-entry into the guard.
export function performTabClose(model: Model, tabId: string, target: TabCloseTarget): void {
  model.doAction(Actions.deleteTab(tabId));

  switch (target.kind) {
    case "archetype":
      useEditorStore.getState().closeEditor(target.editorKey);
      return;
    case "instance-config":
      useConfigStore.getState().clearInstanceDraft(target.instanceId);
      return;
    case "stream-config":
      useConfigStore.getState().clearStreamDraft(target.streamId);
      return;
  }
}
