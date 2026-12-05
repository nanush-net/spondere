import type { CollectionItem, ProjectionState } from "./projections";
import type { ContentPart, MediaType } from "./content";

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

// The media categories a content array entry can name. Anything else is not a
// part this UI can render, so the entry is dropped.
const MEDIA_TYPES: readonly MediaType[] = ["Text", "Image", "Audio", "Video"];

// Read a content array field (`content_infos` and friends). The projection
// carries the array as JSON text, written with snake_case keys and the media
// type as the enum name. An absent or unreadable array reads as no parts.
export function readContentParts(
  item: CollectionItem,
  key: string,
): ContentPart[] {
  const raw = item.fields[key];
  if (typeof raw !== "string" || raw.length === 0) return [];

  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    return [];
  }
  if (!Array.isArray(parsed)) return [];

  const parts: ContentPart[] = [];
  for (const entry of parsed as unknown[]) {
    if (typeof entry !== "object" || entry === null) continue;
    const record = entry as Record<string, unknown>;
    const contentRef = record.content_ref;
    const mediaType = record.media_type;
    if (typeof contentRef !== "string") continue;
    if (typeof mediaType !== "string") continue;
    if (!MEDIA_TYPES.includes(mediaType as MediaType)) continue;
    parts.push({
      contentRef,
      mediaType: mediaType as MediaType,
      fileFormat: typeof record.file_format === "string" ? record.file_format : null,
      fileName: typeof record.file_name === "string" ? record.file_name : null,
    });
  }
  return parts;
}
