// The two config edit scopes: instance config and stream config. Shared by the
// store, the config page, and the unsaved-indicator key format so the union has
// a single definition.
export type DraftScope = "instance" | "stream";

// Build the unsaved-indicator scope key. Used by the config pages (publish) and
// ConfigUnsavedDot (read). Centralized so the format cannot drift.
export function scopeKey(scope: DraftScope, id: string): string {
  return `${scope}:${id}`;
}
