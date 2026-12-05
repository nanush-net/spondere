import { useMemo, useRef, useState } from "react";
import { useEventTape } from "../../queries/useEventTape";
import { useEventsTapeTip } from "../../queries/useEventsTapeTip";
import { useTapeSearch } from "../../queries/useTapeSearch";
import { useArchetype } from "../../queries/useArchetype";
import { EventRow } from "./EventRow";
import { EventFilterBar } from "./EventFilterBar";
import { useEventScrollAnchor } from "./useEventScrollAnchor";
import {
  EMPTY_EVENT_FILTER,
  toTapeSearchCriteria,
  type EventFilter,
} from "./eventFilter";
import { readStringField } from "../../types/fieldAccess";
import { humanizeTypeName } from "../../lib/humanize";
import type { CollectionItem } from "../../types/projections";

interface EventsPaneProps {
  streamId: string;
  projectionId: string;
  // Undefined while the viewport's instance fetch still runs.
  archetypeId: string | undefined;
}

// The event stream pane: one row per event, newest first, live, and searchable
// across the whole tape.
//
// Unfiltered, it reads the projection cache the subscription fills. Filtered, it
// reads the tape, because a filter has to reach the events the window has dropped.
//
// The archetype is read for a node's name and for the ids behind a typed name. An
// event carries the node's id and type, never its name, so a node the author never
// renamed reads as its type humanized.
export function EventsPane({ streamId, projectionId, archetypeId }: EventsPaneProps) {
  const events = useEventTape(streamId, projectionId);
  const tapeTipSeq = useEventsTapeTip(streamId, projectionId);
  const { data: archetype } = useArchetype(archetypeId);

  const [filter, setFilter] = useState<EventFilter>(EMPTY_EVENT_FILTER);

  const nodeNames = useMemo(() => {
    const names = new Map<string, string>();
    for (const node of archetype?.graph.nodes ?? []) {
      names.set(node.nodeId, node.displayName ?? humanizeTypeName(node.nodeType));
    }
    return names;
  }, [archetype]);

  const criteria = useMemo(
    () => toTapeSearchCriteria(filter, nodeNames),
    [filter, nodeNames],
  );
  const search = useTapeSearch(streamId, criteria, tapeTipSeq);

  const shown = criteria === null ? events : search.matches;

  // The reversal copies: the array in the projection cache is the one
  // applyProjectionChange appends to and the window evicts from.
  //
  // Keys are taken in tape order, before the reversal. A key taken after it would be
  // a position, and every arrival shifts every position.
  const rows = useMemo(() => {
    const keyed = shown.map((item, index) => ({ key: readEventKey(item, index), item }));
    return keyed.reverse();
  }, [shown]);

  const rowKeys = useMemo(() => rows.map((row) => row.key), [rows]);

  const listRef = useRef<HTMLDivElement>(null);
  useEventScrollAnchor(listRef, rowKeys);

  return (
    <div className="events-pane">
      <EventFilterBar filter={filter} onChange={setFilter} />
      <SearchStatus criteria={criteria} search={search} />
      <EventTableHeader />
      <div className="events-list" ref={listRef}>
        {rows.length === 0 ? (
          <EmptyListMessage criteria={criteria} search={search} />
        ) : (
          rows.map((row) => (
            <EventRow item={row.item} nodeNames={nodeNames} key={row.key} />
          ))
        )}
      </div>
    </div>
  );
}

// A filter still being searched, or one whose search failed, has already said so in
// the status line. Saying "no events match" underneath would contradict it.
function EmptyListMessage({
  criteria,
  search,
}: {
  criteria: ReturnType<typeof toTapeSearchCriteria>;
  search: ReturnType<typeof useTapeSearch>;
}) {
  if (criteria === null) return <div className="events-pane-empty">No events yet</div>;
  if (search.isLoading || search.failed) return null;

  return <div className="events-pane-empty">No events match the filter</div>;
}

// What the query is doing, when it has something to say. Nothing renders for an
// unfiltered pane or for a search that answered in full.
function SearchStatus({
  criteria,
  search,
}: {
  criteria: ReturnType<typeof toTapeSearchCriteria>;
  search: ReturnType<typeof useTapeSearch>;
}) {
  if (criteria === null) return null;

  if (search.failed) {
    return (
      <div className="events-pane-note events-pane-note--failed">
        The tape could not be searched. Showing the last results.
        <button type="button" className="events-pane-note-action" onClick={search.retry}>
          Try again
        </button>
      </div>
    );
  }

  if (search.isLoading) return <div className="events-pane-note">Searching the tape…</div>;

  if (!search.truncated) return null;

  return (
    <div className="events-pane-note">
      Showing the newest {search.matches.length} matches. Older events were not searched.
    </div>
  );
}

// The column labels share the row's grid, so a heading sits over its column.
function EventTableHeader() {
  return (
    <div className="event-table-header">
      <span />
      <span>Event</span>
      <span>Node Name</span>
      <span>Node Type</span>
      <span>Content</span>
      <span>Time</span>
      <span>Seq</span>
    </div>
  );
}

// The seq is the stream's own identity; the index covers an event the stream has not
// numbered yet and does not move when the pane reverses the tape for display.
function readEventKey(item: CollectionItem, index: number): string {
  const seq = readStringField(item, "seq");
  return seq ? seq : `index-${index}`;
}
