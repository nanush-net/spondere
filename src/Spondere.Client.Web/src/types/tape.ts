import type { CollectionItem } from "./projections";

// Wire types for a whole-tape query (StreamHub.SearchTape).

// One inclusive range of event sequence numbers, as typed in the filter.
export interface SeqRange {
  from: number;
  to: number;
}

export interface TapeSearchCriteria {
  // Null constrains nothing; an empty list matches nothing. Terms are
  // case-insensitive substrings, ORed within the field.
  eventTypes: string[] | null;
  // Null constrains nothing; an empty list matches nothing.
  nodeIds: string[] | null;
  nodeTypes: string[] | null;
  // Null constrains nothing; an empty list matches nothing. An event the stream
  // has not numbered never matches a range.
  seqRanges: SeqRange[] | null;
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
