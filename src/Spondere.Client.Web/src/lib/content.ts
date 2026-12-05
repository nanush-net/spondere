import type { ContentPart } from "../types/content";

// The data URL that renders a resolved binary part in an <img>. The media type
// comes from the part, not the bytes, so the URL carries the format the
// content was classified as at intake.
export function contentDataUrl(part: ContentPart, base64: string): string {
  return `data:${part.mediaType.toLowerCase()}/${part.fileFormat ?? "octet-stream"};base64,${base64}`;
}
