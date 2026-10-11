import type { ConfigDraft } from "../store/configStore";
import type { ConfigEntry, Profile, StreamConfigDto } from "../types/wire";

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
  }
  return false;
}

// Instance mode: the buffer becomes the new Instance Profile.
export function buildProfile(draft: ConfigDraft): Profile {
  const values: Record<string, ConfigEntry> = {};
  for (const [key, value] of Object.entries(draft.values)) {
    values[key] = { value, source: draft.source[key] ?? "FreeForm" };
  }
  return { values };
}

// Stream mode: one ConfigChanged override per changed field. Compare the buffer
// against the base profile to find changed keys; the old value is the base
// value, the new value is the buffer value. `apply` writes one override event.
export function saveStreamOverrides(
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
