import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";
import type { Profile } from "../types/entities";
import type { DraftScope } from "../lib/scopeKey";
import { valueEquals } from "../lib/configUtils";

// Config edit buffer. FlexLayout destroys and recreates tab content on switch,
// so unsaved edits live here, not in component state. Two namespaces: instance
// buffers keyed by instanceId (instance config path) and stream buffers keyed by
// streamId (stream config path). Persisted to sessionStorage so edits survive a
// tab switch or refresh. The buffer holds only unsaved edits - Save persists the
// profile on the server and the buffer is cleared. Whether the buffer
// is dirty (differs from the stored profile) is derived by the caller, not
// stored here. (UI-only state is Zustand + sessionStorage.)
export interface ConfigDraft {
  values: Record<string, unknown>;
  source: Record<string, string>; // "Embedded" | "Pool" per key
  // The profile values the buffer was last synced against. A key whose buffer
  // value differs from its baseline is a user edit; a key that only moved
  // because the profile changed upstream still equals its baseline. See
  // reconcileDraft - this is what lets an open stream config pane reflect an
  // instance-profile change without discarding the user's unsaved overrides.
  baseline: Record<string, unknown>;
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
  unsetValue: (scope: DraftScope, scopeId: string, key: string) => void;
  clearInstanceDraft: (instanceId: string) => void;
  clearStreamDraft: (streamId: string) => void;
}

function draftFromProfile(profile: Profile): ConfigDraft {
  const values: Record<string, unknown> = {};
  const source: Record<string, string> = {};
  const baseline: Record<string, unknown> = {};

  for (const [key, entry] of Object.entries(profile.values)) {
    values[key] = entry.value;
    source[key] = entry.source;
    baseline[key] = entry.value;
  }

  return { values, source, baseline };
}

// Merge an incoming profile into an existing buffer. A key the user edited
// (buffer value differs from the baseline) keeps the user's value; a key that
// only moved because the profile changed upstream (buffer still equals the
// baseline) adopts the new value. Keys the profile adds are seeded; keys it
// drops are removed. The baseline then advances to the incoming profile. This
// is what lets an open stream config pane reflect an instance-profile change
// without discarding the user's unsaved overrides.
function reconcileDraft(draft: ConfigDraft, profile: Profile): ConfigDraft {
  const values: Record<string, unknown> = {};
  const source: Record<string, string> = {};
  const baseline: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(draft.values), ...Object.keys(profile.values)]);

  for (const key of keys) {
    const inProfile = key in profile.values;
    const userEdited = key in draft.values && !valueEquals(draft.values[key], draft.baseline[key]);

    if (userEdited) {
      values[key] = draft.values[key];
      source[key] = draft.source[key];
    } else if (inProfile) {
      values[key] = profile.values[key].value;
      source[key] = profile.values[key].source;
    }

    if (inProfile) baseline[key] = profile.values[key].value;
  }

  return { values, source, baseline };
}

// Structural equality of two drafts across all three maps. Used to keep the
// existing reference when a re-init produced no change, so an unchanged profile
// does not churn the store (and re-render the tab indicator).
function draftsEqual(a: ConfigDraft, b: ConfigDraft): boolean {
  return mapsEqual(a.values, b.values)
    && mapsEqual(a.source, b.source)
    && mapsEqual(a.baseline, b.baseline);
}

function mapsEqual(a: Record<string, unknown>, b: Record<string, unknown>): boolean {
  const keys = Object.keys(a);
  if (keys.length !== Object.keys(b).length) return false;
  return keys.every((key) => key in b && valueEquals(a[key], b[key]));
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
    baseline: draft.baseline,
  };
}

// Drop a key from the buffer, so the level holds no value and inherits again.
function removeValue(draft: ConfigDraft, key: string): ConfigDraft {
  const values = { ...draft.values };
  const source = { ...draft.source };
  delete values[key];
  delete source[key];
  return { values, source, baseline: draft.baseline };
}

// Backfill the baseline for buffers persisted before it existed. Without it a
// reloaded buffer has no reference to tell an edit from an upstream change, so
// the current values become the baseline - the pre-existing "keep the edits"
// behavior for a legacy buffer.
function withBaseline(drafts: Record<string, ConfigDraft> | undefined): Record<string, ConfigDraft> {
  if (!drafts) return {};
  const next: Record<string, ConfigDraft> = {};
  for (const [id, draft] of Object.entries(drafts)) {
    next[id] = draft.baseline ? draft : { ...draft, baseline: draft.values };
  }
  return next;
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
      // (after a push update) reconciles the buffer against the incoming profile
      // rather than clobbering the user's unsaved edits - see reconcileDraft.
      initInstanceDraft: (instanceId, profile) => {
        const existing = get().instanceDrafts[instanceId];
        if (!existing) {
          set((s) => ({ instanceDrafts: { ...s.instanceDrafts, [instanceId]: draftFromProfile(profile) } }));
          return;
        }
        const next = reconcileDraft(existing, profile);
        if (draftsEqual(existing, next)) return;
        set((s) => ({ instanceDrafts: { ...s.instanceDrafts, [instanceId]: next } }));
      },

      initStreamDraft: (streamId, profile) => {
        const existing = get().streamDrafts[streamId];
        if (!existing) {
          set((s) => ({ streamDrafts: { ...s.streamDrafts, [streamId]: draftFromProfile(profile) } }));
          return;
        }
        const next = reconcileDraft(existing, profile);
        if (draftsEqual(existing, next)) return;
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

      unsetValue: (scope, scopeId, key) => {
        set((s) => {
          if (scope === "instance") {
            const draft = s.instanceDrafts[scopeId];
            if (!draft) return s;
            return {
              instanceDrafts: {
                ...s.instanceDrafts,
                [scopeId]: removeValue(draft, key),
              },
            };
          }

          const draft = s.streamDrafts[scopeId];
          if (!draft) return s;
          return {
            streamDrafts: {
              ...s.streamDrafts,
              [scopeId]: removeValue(draft, key),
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
      merge: (persisted, current) => {
        const p = (persisted ?? {}) as Partial<ConfigStore>;
        return {
          ...current,
          ...p,
          instanceDrafts: withBaseline(p.instanceDrafts),
          streamDrafts: withBaseline(p.streamDrafts),
        };
      },
    },
  ),
);
