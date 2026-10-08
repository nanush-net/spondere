import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";
import type { Profile } from "../types/wire";

// Config draft state. FlexLayout destroys and recreates tab content on switch,
// so drafts live here, not in component state. Two namespaces: instance drafts
// keyed by instanceId (instance config path) and stream drafts keyed by
// streamId (stream config path). Persisted to sessionStorage so a draft
// survives a tab switch or refresh. (D-UI-049: UI-only state is Zustand +
// sessionStorage; invariant 5 of step 7.)
export interface ConfigDraft {
  values: Record<string, unknown>;
  source: Record<string, string>; // "FreeForm" | "Pool" per key
  dirty: boolean;
}

interface ConfigStore {
  instanceDrafts: Record<string, ConfigDraft>;
  streamDrafts: Record<string, ConfigDraft>;
  initInstanceDraft: (instanceId: string, profile: Profile) => void;
  initStreamDraft: (streamId: string, profile: Profile) => void;
  updateValue: (
    scope: "instance" | "stream",
    scopeId: string,
    key: string,
    value: unknown,
    source: string,
  ) => void;
  markSaved: (scope: "instance" | "stream", scopeId: string) => void;
  clearInstanceDraft: (instanceId: string) => void;
  clearStreamDraft: (streamId: string) => void;
}

function draftFromProfile(profile: Profile): ConfigDraft {
  const values: Record<string, unknown> = {};
  const source: Record<string, string> = {};

  for (const [key, entry] of Object.entries(profile.values)) {
    values[key] = entry.value;
    source[key] = entry.source;
  }

  return { values, source, dirty: false };
}

function applyValue(
  draft: ConfigDraft,
  key: string,
  value: unknown,
  source: string,
): ConfigDraft {
  return {
    values: { ...draft.values, [key]: value },
    source: { ...draft.source, [key]: source },
    dirty: true,
  };
}

export const useConfigStore = create<ConfigStore>()(
  persist(
    (set, get) => ({
      instanceDrafts: {},
      streamDrafts: {},

      // Do not overwrite an in-progress draft: a re-init after a push update
      // must not clobber the user's unsaved edits.
      initInstanceDraft: (instanceId, profile) => {
        if (get().instanceDrafts[instanceId]) return;
        set((s) => ({
          instanceDrafts: { ...s.instanceDrafts, [instanceId]: draftFromProfile(profile) },
        }));
      },

      initStreamDraft: (streamId, profile) => {
        if (get().streamDrafts[streamId]) return;
        set((s) => ({
          streamDrafts: { ...s.streamDrafts, [streamId]: draftFromProfile(profile) },
        }));
      },

      updateValue: (scope, scopeId, key, value, source) => {
        set((s) => {
          if (scope === "instance") {
            const draft = s.instanceDrafts[scopeId];
            if (!draft) return s;
            return {
              instanceDrafts: {
                ...s.instanceDrafts,
                [scopeId]: applyValue(draft, key, value, source),
              },
            };
          }

          const draft = s.streamDrafts[scopeId];
          if (!draft) return s;
          return {
            streamDrafts: {
              ...s.streamDrafts,
              [scopeId]: applyValue(draft, key, value, source),
            },
          };
        });
      },

      // Clear the dirty flag after a successful save, so the Save button
      // grays out again once the draft matches what is persisted.
      markSaved: (scope, scopeId) =>
        set((s) => {
          if (scope === "instance") {
            const draft = s.instanceDrafts[scopeId];
            if (!draft) return s;
            return {
              instanceDrafts: { ...s.instanceDrafts, [scopeId]: { ...draft, dirty: false } },
            };
          }

          const draft = s.streamDrafts[scopeId];
          if (!draft) return s;
          return {
            streamDrafts: { ...s.streamDrafts, [scopeId]: { ...draft, dirty: false } },
          };
        }),

      clearInstanceDraft: (instanceId) =>
        set((s) => {
          const next = { ...s.instanceDrafts };
          delete next[instanceId];
          return { instanceDrafts: next };
        }),

      clearStreamDraft: (streamId) =>
        set((s) => {
          const next = { ...s.streamDrafts };
          delete next[streamId];
          return { streamDrafts: next };
        }),
    }),
    {
      name: "spondere-config",
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
);
