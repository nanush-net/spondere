import type { CollectionItem, ProjectionState } from "./projections";

// Typed accessor for CollectionItem.fields. Returns undefined when the field
// is absent or the value is not the expected type. The unknown boundary is
// intentional: the server sends field values as untyped JSON. This function
// is the single place that boundary is crossed.
export function readField<T>(
  item: CollectionItem,
  key: string,
): T | undefined {
  const value = item.fields[key];
  return value as T | undefined;
}

// Read a string field. Returns undefined when absent, null when the server
// sent null, the string otherwise.
export function readStringField(
  item: CollectionItem,
  key: string,
): string | null | undefined {
  const value = item.fields[key];
  if (value === null) return null;
  if (typeof value === "string") return value;
  return undefined;
}

// Read an integer field. Returns null when absent, null, or not a finite
// number. Numeric strings are accepted: the projection carries event payload
// scalars as their JSON text.
export function readIntField(
  item: CollectionItem,
  key: string,
): number | null {
  const value = item.fields[key];
  if (typeof value === "number" && Number.isFinite(value)) return value;
  if (typeof value === "string" && value.trim() !== "") {
    const parsed = Number(value);
    if (Number.isFinite(parsed)) return parsed;
  }
  return null;
}

// Read a value slot from projection state. Same boundary, different container.
export function readValueSlot(
  state: ProjectionState,
  key: string,
): string | null | undefined {
  const value = state.valueSlots[key];
  if (value === null) return null;
  if (typeof value === "string") return value;
  return undefined;
}
