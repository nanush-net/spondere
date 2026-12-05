import type { CollectionItem } from "./projections";

// Wire types for a whole-tape query (StreamHub.SearchTape).

export interface TapeSearchCriteria {
  // Null constrains nothing; an empty nodeIds matches nothing.
  eventType: string | null;
  nodeIds: string[] | null;
  nodeType: string | null;
  // Absolute instants: the caller resolves the reader's local selection.
  fromUtc: string | null;
  toUtc: string | null;
}

export interface TapeSearchQuery {
  criteria: TapeSearchCriteria;
  // Null searches the whole tape; a sequence number searches only what follows it.
  afterSeq: number | null;
  limit: number;
}

export interface TapeSearchResult {
  // Tape order, oldest first.
  matches: CollectionItem[];
  // The next query's afterSeq.
  tipSeq: number;
  // Older events were left unread, so older matches may exist.
  truncated: boolean;
}
