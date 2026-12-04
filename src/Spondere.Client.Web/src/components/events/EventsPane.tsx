import { useMemo } from "react";
import { useEventTape } from "../../queries/useEventTape";
import { useArchetype } from "../../queries/useArchetype";
import { EventRow } from "./EventRow";
import { readStringField } from "../../types/fieldAccess";
import { humanizeTypeName } from "../../lib/humanize";
import type { CollectionItem } from "../../types/projections";

interface EventsPaneProps {
  streamId: string;
  projectionId: string;
  // Undefined while the viewport's instance fetch still runs; the archetype
  // fetch below idles until it lands.
  archetypeId: string | undefined;
}

// The event stream pane: one row per event on the tape, in tape order, live.
// Reads the projection cache the viewport's subscription fills, so the pane holds
// no state of its own and adds no fetch path.
//
// The archetype is read for one thing: a node's name. An event carries the node's
// id and type, never its name, because the name is the author's label and can
// change after the event was written. The name shown is therefore the graph's
// current one, and a node the author never renamed reads as its type humanized -
// "LlmNode" as "Llm Node" - rather than as a raw machine name.
//
// No auto-scroll: a run appends faster than a reader reads, and a list that
// follows the newest event would pull the page out from under anyone looking at
// an older one.
export function EventsPane({ streamId, projectionId, archetypeId }: EventsPaneProps) {
  const events = useEventTape(streamId, projectionId);
  const { data: archetype } = useArchetype(archetypeId);

  const nodeNames = useMemo(() => {
    const names = new Map<string, string>();
    for (const node of archetype?.graph.nodes ?? []) {
      names.set(node.nodeId, node.displayName ?? humanizeTypeName(node.nodeType));
    }
    return names;
  }, [archetype]);

  return (
    <div className="events-pane">
      <EventTableHeader />
      <div className="events-list">
        {events.length === 0 ? (
          <div className="events-pane-empty">No events yet</div>
        ) : (
          events.map((item, index) => (
            // The projection appends one item per event and never reorders, and its
            // window drops the oldest items from the front. The seq is the item's
            // identity, so a row keeps it as the window moves.
            <EventRow item={item} nodeNames={nodeNames} key={readEventKey(item, index)} />
          ))
        )}
      </div>
    </div>
  );
}

// The column labels. They share the row's grid, so a heading sits over the column
// it names without a second set of widths to keep in step.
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

// An event's key within the list. The seq is the stream's own identity for the
// event, so it survives a rebuild; the index covers an event the stream has not
// numbered yet.
function readEventKey(item: CollectionItem, index: number): string {
  const seq = readStringField(item, "seq");
  return seq ? seq : `index-${index}`;
}
