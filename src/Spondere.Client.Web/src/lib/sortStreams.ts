// Ordering for the stream lists inside an instance group. Two modes: by name, or
// by the time of the stream's last event. Pure - the panes read the preference
// from the sort store and hand it here, so the order has one definition and the
// roster and the projects pane cannot disagree.
//
// A stream carrying no last event time - or one the browser cannot parse -
// always sorts last, in both directions. Absence is not an old timestamp: an
// unlabelled row belongs at the bottom whichever way the list points.
import type { EventStream } from "../types/entities";
import type { SortDirection, StreamSortBy } from "../store/streamSortStore";

export function sortStreams(
  streams: EventStream[],
  by: StreamSortBy,
  direction: SortDirection,
): EventStream[] {
  const factor = direction === "asc" ? 1 : -1;

  return [...streams].sort((left, right) => {
    const order =
      by === "name"
        ? left.name.localeCompare(right.name) * factor
        : compareLastEvent(left, right, factor);

    // The tie-break runs ascending whichever way the list points, so equal rows -
    // and the unlabelled rows that trail the list - still read alphabetically.
    return order !== 0 ? order : left.name.localeCompare(right.name);
  });
}

// Compares two streams by the time of their last event. A stream with no parsable
// time sorts last regardless of the direction factor.
function compareLastEvent(
  left: EventStream,
  right: EventStream,
  factor: number,
): number {
  const leftTime = parseLastEvent(left);
  const rightTime = parseLastEvent(right);

  if (leftTime === null && rightTime === null) return 0;
  if (leftTime === null) return 1;
  if (rightTime === null) return -1;

  return (leftTime - rightTime) * factor;
}

// A stream's last event time in milliseconds, or null when it carries none or the
// value does not parse.
function parseLastEvent(stream: EventStream): number | null {
  if (!stream.lastEventDateTime) return null;

  const time = Date.parse(stream.lastEventDateTime);
  return Number.isNaN(time) ? null : time;
}
