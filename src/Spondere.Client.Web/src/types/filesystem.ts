// Wire types for a file preview from FilesystemHub: what a file is, and for a
// binary file its bytes as a data URL rendered inline.

// A preview built from the same bytes that would be stored and sent, so the
// thumbnail is what the model would receive. A text file carries no data URL:
// there is nothing to draw, only its name and format.
export interface FilePreview {
  fileName: string | null;
  fileFormat: string | null;
  dataUrl: string | null;
}

// The outcome of one preview request. Preview is set on success, Error names
// why not on failure. Never both.
export interface FilePreviewResult {
  preview: FilePreview | null;
  error: string | null;
}

// The outcome of staging one file's bytes into the client process's temp
// directory. Path is set on success; Error names why not on failure. Never both.
export interface StagedAttachmentResult {
  path: string | null;
  error: string | null;
}

// What a path is when the client process is asked. "Unknown" carries the
// reason in `reason`; File and Directory carry null.
export type PathKind = "File" | "Directory" | "Unknown";

export interface PathClassification {
  path: string;
  kind: PathKind;
  reason: string | null;
}
