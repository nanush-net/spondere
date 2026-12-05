// Wire types for content: the parts a content array carries on the projection
// state, and the resolved form StreamHub.ResolveContent returns.

// The media categories the wire carries. Mirrors the client's MediaType enum,
// serialized as the enum name.
export type MediaType = "Text" | "Image" | "Audio" | "Video";

// One entry of a content array (an event's or a message's `content_infos`): a
// reference to bytes in the content store plus the metadata needed to render
// them. Bytes never travel with the array.
export interface ContentPart {
  contentRef: string;
  mediaType: MediaType;
  fileFormat: string | null;
  fileName: string | null;
}

// One content part resolved through StreamHub.ResolveContent. Data is the text
// itself for a Text part, base64 otherwise.
export interface ResolvedContent {
  mediaType: MediaType;
  data: string;
}
