import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";
import type { DispatchRule, Profile, ToolPolicyRuleType } from "../types/entities";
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

// A per-scope buffer of tool policy edits. Mirrors ConfigDraft: the map holds only
// the user's unsaved picks, the baseline records what the stored policy said when
// the buffer was seeded, and a pick that equals its baseline is not a change.
export interface ToolDraft {
  rules: Record<string, ToolPolicyRuleType>;
  baseline: Record<string, ToolPolicyRuleType>;
}

// A per-instance buffer of dispatch grant edits. Mirrors ToolDraft: the rules
// hold the user's unsaved set, the baseline records what the stored policy said
// when the buffer was seeded, and a set equal to its baseline is not dirty.
export interface DispatchDraft {
  rules: DispatchRule[];
  baseline: DispatchRule[];
}

interface ConfigStore {
  instanceDrafts: Record<string, ConfigDraft>;
  streamDrafts: Record<string, ConfigDraft>;
  instanceToolDrafts: Record<string, ToolDraft>;
  streamToolDrafts: Record<string, ToolDraft>;
  instanceDispatchDrafts: Record<string, DispatchDraft>;
  // Derived unsaved signal, published by the config pages for the viewport tab
  // indicator (keyed "instance:<id>" / "stream:<id>"). Not a source of truth -
  // dirty is recomputed from the buffer against the stored profile.
  unsaved: Record<string, boolean>;
  setUnsaved: (key: string, dirty: boolean) => void;
  initInstanceDraft: (instanceId: string, profile: Profile) => void;
  initStreamDraft: (streamId: string, profile: Profile) => void;
  initInstanceToolDraft: (instanceId: string, rules: Record<string, ToolPolicyRuleType>) => void;
  initStreamToolDraft: (streamId: string, rules: Record<string, ToolPolicyRuleType>) => void;
  initInstanceDispatchDraft: (instanceId: string, rules: DispatchRule[]) => void;
  setToolRule: (
    scope: DraftScope,
    scopeId: string,
    toolName: string,
    rule: ToolPolicyRuleType,
  ) => void;
  setInstanceDispatchRules: (instanceId: string, rules: DispatchRule[]) => void;
  clearInstanceToolDraft: (instanceId: string) => void;
  clearStreamToolDraft: (streamId: string) => void;
  clearInstanceDispatchDraft: (instanceId: string) => void;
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

// Merge an incoming tool policy into an existing buffer. A tool the user picked
// (buffer value differs from the baseline) keeps the user's pick; a tool that
// only moved because the stored policy changed upstream adopts the new value.
// Tools the policy no longer lists are dropped. The baseline then advances.
function reconcileToolDraft(
  draft: ToolDraft,
  rules: Record<string, ToolPolicyRuleType>,
): ToolDraft {
  const next: Record<string, ToolPolicyRuleType> = {};

  for (const [tool, rule] of Object.entries(rules)) {
    const userEdited = tool in draft.rules && draft.rules[tool] !== draft.baseline[tool];
    next[tool] = userEdited ? draft.rules[tool] : rule;
  }

  return { rules: next, baseline: { ...rules } };
}

function toolDraftsEqual(a: ToolDraft, b: ToolDraft): boolean {
  return stringMapsEqual(a.rules, b.rules) && stringMapsEqual(a.baseline, b.baseline);
}

function stringMapsEqual(
  a: Record<string, ToolPolicyRuleType>,
  b: Record<string, ToolPolicyRuleType>,
): boolean {
  const keys = Object.keys(a);
  if (keys.length !== Object.keys(b).length) return false;
  return keys.every((key) => key in b && a[key] === b[key]);
}

// Backfill the baseline for tool buffers persisted before it existed.
function withToolBaseline(
  drafts: Record<string, ToolDraft> | undefined,
): Record<string, ToolDraft> {
  if (!drafts) return {};
  const next: Record<string, ToolDraft> = {};
  for (const [id, draft] of Object.entries(drafts)) {
    next[id] = draft.baseline ? draft : { ...draft, baseline: { ...draft.rules } };
  }
  return next;
}

// A stable order for grant sets, by instance id.
function normalizeDispatchRules(rules: DispatchRule[]): DispatchRule[] {
  return [...rules].sort((a, b) => (a.instanceId < b.instanceId ? -1 : a.instanceId === b.instanceId ? 0 : 1));
}

function dispatchRuleKey(rule: DispatchRule): string {
  return rule.instanceId;
}

function dispatchDraftsEqual(a: DispatchDraft, b: DispatchDraft): boolean {
  const left = normalizeDispatchRules(a.rules);
  const right = normalizeDispatchRules(b.rules);
  if (left.length !== right.length) return false;
  return left.every((rule, i) => dispatchRuleKey(rule) === dispatchRuleKey(right[i]));
}

// Merge an incoming grant set into an existing buffer. Grants the user added
// survive; grants the user removed stay removed; grants the user did not touch
// adopt the stored state. The baseline then advances to the stored set.
function reconcileDispatchDraft(
  draft: DispatchDraft,
  rules: DispatchRule[],
): DispatchDraft {
  const baselineKeys = new Set(draft.baseline.map(dispatchRuleKey));
  const draftKeys = new Set(draft.rules.map(dispatchRuleKey));
  const userAdded = draft.rules.filter((rule) => !baselineKeys.has(dispatchRuleKey(rule)));
  const userRemoved = new Set(
    draft.baseline.filter((rule) => !draftKeys.has(dispatchRuleKey(rule))).map(dispatchRuleKey),
  );

  const merged = [
    ...rules.filter((rule) => !userRemoved.has(dispatchRuleKey(rule))),
    ...userAdded,
  ];

  return { rules: merged, baseline: [...rules] };
}

// Backfill the baseline for dispatch buffers persisted before it existed.
function withDispatchBaseline(
  drafts: Record<string, DispatchDraft> | undefined,
): Record<string, DispatchDraft> {
  if (!drafts) return {};
  const next: Record<string, DispatchDraft> = {};
  for (const [id, draft] of Object.entries(drafts)) {
    next[id] = draft.baseline ? draft : { ...draft, baseline: [...draft.rules] };
  }
  return next;
}

export const useConfigStore = create<ConfigStore>()(
  persist(
    (set, get) => ({
      instanceDrafts: {},
      streamDrafts: {},
      instanceToolDrafts: {},
      streamToolDrafts: {},
      instanceDispatchDrafts: {},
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

      initInstanceDispatchDraft: (instanceId, rules) => {
        const existing = get().instanceDispatchDrafts[instanceId];
        if (!existing) {
          set((s) => ({ instanceDispatchDrafts: { ...s.instanceDispatchDrafts, [instanceId]: { rules: [...rules], baseline: [...rules] } } }));
          return;
        }
        const next = reconcileDispatchDraft(existing, rules);
        if (dispatchDraftsEqual(existing, next)) return;
        set((s) => ({ instanceDispatchDrafts: { ...s.instanceDispatchDrafts, [instanceId]: next } }));
      },

      setInstanceDispatchRules: (instanceId, rules) => {
        set((s) => {
          const draft = s.instanceDispatchDrafts[instanceId];
          if (!draft) return s;
          return {
            instanceDispatchDrafts: {
              ...s.instanceDispatchDrafts,
              [instanceId]: { ...draft, rules: [...rules] },
            },
          };
        });
      },

      initInstanceToolDraft: (instanceId, rules) => {
        const existing = get().instanceToolDrafts[instanceId];
        if (!existing) {
          set((s) => ({ instanceToolDrafts: { ...s.instanceToolDrafts, [instanceId]: { rules: { ...rules }, baseline: { ...rules } } } }));
          return;
        }
        const next = reconcileToolDraft(existing, rules);
        if (toolDraftsEqual(existing, next)) return;
        set((s) => ({ instanceToolDrafts: { ...s.instanceToolDrafts, [instanceId]: next } }));
      },

      initStreamToolDraft: (streamId, rules) => {
        const existing = get().streamToolDrafts[streamId];
        if (!existing) {
          set((s) => ({ streamToolDrafts: { ...s.streamToolDrafts, [streamId]: { rules: { ...rules }, baseline: { ...rules } } } }));
          return;
        }
        const next = reconcileToolDraft(existing, rules);
        if (toolDraftsEqual(existing, next)) return;
        set((s) => ({ streamToolDrafts: { ...s.streamToolDrafts, [streamId]: next } }));
      },

      setToolRule: (scope, scopeId, toolName, rule) => {
        set((s) => {
          if (scope === "instance") {
            const draft = s.instanceToolDrafts[scopeId];
            if (!draft) return s;
            return {
              instanceToolDrafts: {
                ...s.instanceToolDrafts,
                [scopeId]: { ...draft, rules: { ...draft.rules, [toolName]: rule } },
              },
            };
          }

          const draft = s.streamToolDrafts[scopeId];
          if (!draft) return s;
          return {
            streamToolDrafts: {
              ...s.streamToolDrafts,
              [scopeId]: { ...draft, rules: { ...draft.rules, [toolName]: rule } },
            },
          };
        });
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

      clearInstanceDispatchDraft: (instanceId) =>
        set((s) => {
          const next = { ...s.instanceDispatchDrafts };
          delete next[instanceId];
          return { instanceDispatchDrafts: next };
        }),

      clearInstanceToolDraft: (instanceId) =>
        set((s) => {
          const next = { ...s.instanceToolDrafts };
          delete next[instanceId];
          return { instanceToolDrafts: next };
        }),

      clearStreamToolDraft: (streamId) =>
        set((s) => {
          const next = { ...s.streamToolDrafts };
          delete next[streamId];
          return { streamToolDrafts: next };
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
          instanceToolDrafts: withToolBaseline(p.instanceToolDrafts),
          streamToolDrafts: withToolBaseline(p.streamToolDrafts),
          instanceDispatchDrafts: withDispatchBaseline(p.instanceDispatchDrafts),
        };
      },
    },
  ),
);
