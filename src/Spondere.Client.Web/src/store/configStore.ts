import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";
import type { Profile } from "../types/wire";
import type { DraftScope } from "../lib/scopeKey";

// Config edit buffer. FlexLayout destroys and recreates tab content on switch,
// so unsaved edits live here, not in component state. Two namespaces: instance
// buffers keyed by instanceId (instance config path) and stream buffers keyed by
// streamId (stream config path). Persisted to sessionStorage so edits survive a
// tab switch or refresh. The buffer holds only unsaved edits - Save persists the
// profile on the server (D-CS-053) and the buffer is cleared. Whether the buffer
// is dirty (differs from the stored profile) is derived by the caller, not
// stored here. (D-UI-049: UI-only state is Zustand + sessionStorage.)
export interface ConfigDraft {
  values: Record<string, unknown>;
  source: Record<string, string>; // "FreeForm" | "Pool" per key
}

interface ConfigStore {
  instanceDrafts: Record<string, ConfigDraft>;
  streamDrafts: Record<string, ConfigDraft>;
  // Derived unsaved signal, published by the config pages for the viewport tab
  // indicator (keyed "instance:<id>" / "stream:<id>"). Not a source of truth -
  // dirty is recomputed from the buffer against the stored profile.
  unsaved: Record<string, boolean>;
  setUnsaved: (key: string, dirty: boolean) => void;
  initInstanceDraft: (instanceId: string, profile: Profile) => void;
  initStreamDraft: (streamId: string, profile: Profile) => void;
  updateValue: (
    scope: DraftScope,
    scopeId: string,
    key: string,
    value: unknown,
    source: string,
  ) => void;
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

  return { values, source };
}

// Merge profile keys the buffer lacks into an existing buffer. The buffer holds
// unsaved edits, but it must still be a complete snapshot: dirty is derived
// against the profile's full key set (configUtils.isDirty), so a key the buffer
// never saw reads as a change forever and save writes nothing for it (the save
// path iterates only the buffer's keys). This happens when a config input is
// added to the graph after the buffer was seeded. Existing values are never
// clobbered - unsaved edits survive. Returns the same reference when no key is
// missing, so an unchanged profile does not churn the store.
function reconcileDraft(draft: ConfigDraft, profile: Profile): ConfigDraft {
  const missing = Object.keys(profile.values).filter((key) => !(key in draft.values));
  if (missing.length === 0) return draft;

  const values = { ...draft.values };
  const source = { ...draft.source };
  for (const key of missing) {
    values[key] = profile.values[key].value;
    source[key] = profile.values[key].source;
  }
  return { values, source };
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
  };
}

export const useConfigStore = create<ConfigStore>()(
  persist(
    (set, get) => ({
      instanceDrafts: {},
      streamDrafts: {},
      unsaved: {},

      // Publish the derived unsaved flag. Guarded so an unchanged value does not
      // churn the store (and re-render the tab indicator).
      setUnsaved: (key, dirty) =>
        set((s) =>
          (s.unsaved[key] ?? false) === dirty ? s : { unsaved: { ...s.unsaved, [key]: dirty } },
        ),

      // Seed the buffer from the source profile once it is available. A re-init
      // (after a push update) reconciles keys the buffer lacks rather than
      // clobbering the user's unsaved edits - see reconcileDraft.
      initInstanceDraft: (instanceId, profile) => {
        const existing = get().instanceDrafts[instanceId];
        const next = existing ? reconcileDraft(existing, profile) : draftFromProfile(profile);
        if (next === existing) return;
        set((s) => ({ instanceDrafts: { ...s.instanceDrafts, [instanceId]: next } }));
      },

      initStreamDraft: (streamId, profile) => {
        const existing = get().streamDrafts[streamId];
        const next = existing ? reconcileDraft(existing, profile) : draftFromProfile(profile);
        if (next === existing) return;
        set((s) => ({ streamDrafts: { ...s.streamDrafts, [streamId]: next } }));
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
