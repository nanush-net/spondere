// Wire types for a project's locations: the folder dialog, the directory
// listing behind the in-browser picker, and the knowledge base bind outcome.

// How a request to the machine's own folder dialog ended. Mirrors the client's
// PathPickStatus. "Unavailable" is an expected outcome - a machine with no desktop
// session, or a browser that is not on the same machine as the client process -
// and the surface falls back to the in-browser picker for it.
export type PathPickStatus = 'Picked' | 'Cancelled' | 'Unavailable' | 'Busy' | 'Failed';

// The outcome of one request to the machine's folder dialog. Path is set only for
// "Picked"; Reason is set for the two outcomes a person may need to act on.
export interface PathPickResult {
  status: PathPickStatus;
  path: string | null;
  reason: string | null;
}

// One entry in a directory listing. Name and kind only: a listing never returns
// file content.
export interface FileSystemEntry {
  name: string;
  isDirectory: boolean;
  fullPath: string;
}

// A directory listing. The path and the parent come from the client process, so
// the browser never works out a separator or a filesystem root itself.
export interface DirectoryListing {
  path: string;
  parentPath: string | null;
  entries: FileSystemEntry[];
}

// The outcome of a knowledge base bind or unbind. A refusal carries its reason
// in words; nothing branches on a kind.
export interface KnowledgeBaseBindResult {
  succeeded: boolean;
  message: string | null;
}
