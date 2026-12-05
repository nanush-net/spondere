import { useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import { readIntField } from "../types/fieldAccess";
import type { CollectionItem } from "../types/projections";
import type {
  TapeSearchCriteria,
  TapeSearchQuery,
  TapeSearchResult,
} from "../types/tape";

// Same size as the projection window, so a filtered pane shows no more than an
// unfiltered one.
export const TAPE_SEARCH_LIMIT = 200;

const CRITERIA_SETTLE_MS = 250;
const CATCH_UP_SETTLE_MS = 300;

// What an unfiltered pane's query entry holds. Nothing searches it.
const NO_SEARCH: TapeSearchResult = { matches: [], tipSeq: 0, truncated: false };

export interface TapeSearchView {
  // Tape order, oldest first.
  matches: CollectionItem[];
  truncated: boolean;
  // The first search of these conditions has not answered yet.
  isLoading: boolean;
  // The last search failed. What is on screen succeeded before it.
  failed: boolean;
  retry: () => void;
}

// Answers the filter from the tape, so it finds events the window has dropped.
//
// One fetch does both jobs: with no cached result it searches the whole tape, and
// with one it reads only what the tape gained since that result's tip. The cached
// result is both the answer and the cursor.
export function useTapeSearch(
  streamId: string,
  criteria: TapeSearchCriteria | null,
  tapeTipSeq: number,
): TapeSearchView {
  const { stream } = useHubs();
  const queryClient = useQueryClient();

  // Held still before querying, so a typed filter reads the tape once.
  const [settled, setSettled] = useState<TapeSearchCriteria | null>(criteria);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(criteria), CRITERIA_SETTLE_MS);
    return () => clearTimeout(timer);
  }, [criteria]);

  const queryKey = queryKeys.tapeSearch(
    streamId,
    settled === null ? "none" : JSON.stringify(settled),
  );

  const { data, refetch, isPending, isError } = useQuery<TapeSearchResult>({
    queryKey,
    queryFn: async () => {
      if (settled === null) return NO_SEARCH;

      const previous = queryClient.getQueryData<TapeSearchResult>(queryKey);
      const query: TapeSearchQuery = {
        criteria: settled,
        afterSeq: previous?.tipSeq ?? null,
        limit: TAPE_SEARCH_LIMIT,
      };

      const result = await stream.invoke<TapeSearchResult>("SearchTape", streamId, query);

      // A catch-up starts at the tip the previous read reached, so it can meet
      // events the results already hold.
      return previous === undefined ? result : foldSearchResult(previous, result);
    },
    refetchOnWindowFocus: false,
  });

  // The tape moved past what the results read. A failure leaves the results as
  // they were and is reported through failed.
  useEffect(() => {
    if (settled === null || data === undefined || tapeTipSeq <= data.tipSeq) return;

    const timer = setTimeout(() => void refetch(), CATCH_UP_SETTLE_MS);
    return () => clearTimeout(timer);
  }, [settled, data, refetch, tapeTipSeq]);

  // Settling is loading too: the query still holds the previous conditions' answer.
  const settling = settled !== criteria;

  return {
    matches: settled === null ? [] : (data?.matches ?? []),
    truncated: settled === null ? false : (data?.truncated ?? false),
    isLoading: criteria !== null && (settling || isPending),
    failed: settled !== null && isError,
    retry: () => void refetch(),
  };
}

// Keeps one copy of each match, identified by its sequence number, and the newest
// matches when the cap overflows.
function foldSearchResult(
  current: TapeSearchResult,
  next: TapeSearchResult,
): TapeSearchResult {
  const seen = new Set<number>();
  for (const item of current.matches) {
    const seq = eventSeqOf(item);
    if (seq !== null) seen.add(seq);
  }

  const added = next.matches.filter((item) => {
    const seq = eventSeqOf(item);
    if (seq === null) return true;
    if (seen.has(seq)) return false;

    seen.add(seq);
    return true;
  });

  const folded = [...current.matches, ...added];
  const overflow = folded.length > TAPE_SEARCH_LIMIT;

  return {
    matches: overflow ? folded.slice(folded.length - TAPE_SEARCH_LIMIT) : folded,
    tipSeq: next.tipSeq,
    // Older events stay unread: folding newer matches in does not search them.
    truncated: current.truncated || next.truncated || overflow,
  };
}

// Null for an event the stream has not numbered, which cannot be matched.
function eventSeqOf(item: CollectionItem): number | null {
  return readIntField(item, "seq");
}
