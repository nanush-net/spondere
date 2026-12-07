import type { ConfigDraft, DispatchDraft, ToolDraft } from "../store/configStore";
import type { ConfigEntry, Profile, ToolPolicyRuleType } from "../types/entities";
import type { StreamConfigDto } from "../types/config";

// Whether a level holds a value for a key, as opposed to inheriting one from the
// level below. An explicit null is not a value: it reads as "nothing set here".
export function isSetValue(value: unknown): boolean {
  return value !== undefined && value !== null;
}

// Structural equality for config values. Replaces JSON.stringify comparisons
// that are order-sensitive and fail for undefined. Config values are
// primitives, plain objects, or arrays - no functions, no cycles.
export function valueEquals(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (a === null || b === null) return false;
  if (typeof a !== typeof b) return false;
  if (typeof a !== "object") return false;

  const aObj = a as Record<string, unknown>;
  const bObj = b as Record<string, unknown>;
  const aKeys = Object.keys(aObj);
  const bKeys = Object.keys(bObj);
  if (aKeys.length !== bKeys.length) return false;

  return aKeys.every(
    (key) => bKeys.includes(key) && valueEquals(aObj[key], bObj[key]),
  );
}

// Whether the edit buffer holds unsaved changes against the stored profile.
// Derived so there is no separate dirty flag to keep in sync. An absent stored
// profile (still loading) or absent buffer is not dirty.
// The source is compared alongside the value: a type that supports both a pool
// and an embedded value can switch source without touching the value, and that
// switch is a change worth saving.
export function isDirty(
  draft: ConfigDraft | undefined,
  stored: Profile | undefined,
): boolean {
  if (!draft || !stored) return false;

  const keys = new Set([...Object.keys(draft.values), ...Object.keys(stored.values)]);
  for (const key of keys) {
    if (!valueEquals(draft.values[key], stored.values[key]?.value)) {
      return true;
    }

    const draftSource = key in draft.values ? draft.source[key] : undefined;
    if (draftSource !== stored.values[key]?.source) {
      return true;
    }
  }
  return false;
}

// Whether the tool-rule buffer holds unsaved picks against the stored policy.
// A pick that equals the stored rule is not a change.
export function isToolDraftDirty(draft: ToolDraft | undefined): boolean {
  if (!draft) return false;
  const keys = new Set([...Object.keys(draft.rules), ...Object.keys(draft.baseline)]);
  for (const key of keys) {
    if (draft.rules[key] !== draft.baseline[key]) return true;
  }
  return false;
}

// Whether the dispatch grant buffer differs from the stored policy. An added or
// removed grant against the baseline is a change.
export function isDispatchDraftDirty(draft: DispatchDraft | undefined): boolean {
  if (!draft) return false;
  const key = (rule: { instanceId: string }) => rule.instanceId;
  const baseline = new Set(draft.baseline.map(key));
  const rules = new Set(draft.rules.map(key));
  if (baseline.size !== rules.size) return true;
  for (const entry of rules) {
    if (!baseline.has(entry)) return true;
  }
  return false;
}

// The tool names whose buffered pick differs from the stored rule.
export function changedToolRules(
  draft: ToolDraft | undefined,
): { toolName: string; rule: ToolDraft["rules"][string] }[] {
  if (!draft) return [];
  return Object.keys(draft.rules)
    .filter((tool) => draft.rules[tool] !== draft.baseline[tool])
    .map((toolName) => ({ toolName, rule: draft.rules[toolName] }));
}

// The full rule set for an instance write: every known tool with the user's
// pick applied. The instance write replaces the whole set, so every tool the
// buffer holds is sent.
export function fullToolRules(
  draft: ToolDraft,
): { toolName: string; policyRule: ToolDraft["rules"][string] }[] {
  return Object.entries(draft.rules).map(([toolName, policyRule]) => ({ toolName, policyRule }));
}

// The per-tool overrides to write for a stream: one entry per changed tool.
// Picking the instance base value clears the override (null), anything else
// narrows to the picked rule. The instance base map comes from the tool policy
// query, keyed by tool name.
export function changedStreamOverrides(
  draft: ToolDraft,
  instanceBase: Record<string, ToolPolicyRuleType>,
): { toolName: string; restriction: ToolPolicyRuleType | null }[] {
  const changed: { toolName: string; restriction: ToolPolicyRuleType | null }[] = [];
  for (const toolName of Object.keys(draft.rules)) {
    if (draft.rules[toolName] === draft.baseline[toolName]) continue;
    const base = instanceBase[toolName];
    changed.push({
      toolName,
      restriction: base !== undefined && base === draft.rules[toolName] ? null : draft.rules[toolName],
    });
  }
  return changed;
}

// Instance mode: the buffer becomes the new Instance Profile.
export function buildProfile(draft: ConfigDraft): Profile {
  const values: Record<string, ConfigEntry> = {};
  for (const [key, value] of Object.entries(draft.values)) {
    values[key] = { value, source: draft.source[key] ?? "Embedded" };
  }
  return { values };
}

// Stream mode: one ConfigChanged override per changed field. Compare the buffer
// against the effective profile to find changed keys; the old value is the
// effective value, the new value is the buffer value. Comparing against the
// effective profile - not the base - is what lets a draft that equals the base
// but differs from the effective write the base value back, which is how an
// override is reverted. A key whose source changed without its value changing
// still overrides, because the source decides the resolution path. `apply`
// writes one override event.
export function saveStreamOverrides(
  draft: ConfigDraft,
  streamConfig: StreamConfigDto,
  apply: (params: {
    key: string;
    oldValue: unknown;
    newValue: unknown;
    source: string;
  }) => Promise<unknown>,
): Promise<unknown>[] {
  const applied: Promise<unknown>[] = [];

  for (const [key, value] of Object.entries(draft.values)) {
    const effectiveEntry = streamConfig.effectiveProfile.values[key];
    const oldValue = effectiveEntry?.value ?? null;
    const source = draft.source[key] ?? "Embedded";

    if (valueEquals(oldValue, value) && effectiveEntry?.source === source) continue;
    applied.push(apply({ key, oldValue, newValue: value, source }));
  }

  return applied;
}
