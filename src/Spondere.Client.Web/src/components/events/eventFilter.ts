import type { TapeSearchCriteria } from "../../types/tape";

// The events pane's filter, and the conversion from what the reader chose to
// what a tape query can be asked. The two conversions that happen here and
// nowhere else: local dates and hours become absolute instants, and a typed node
// name becomes the node ids that carry it.

// A local calendar day, "YYYY-MM-DD".
export type IsoDate = string;

// A range with no `to` is a single day, which is what makes the hour range apply.
export interface EventDateRange {
  from: IsoDate;
  to: IsoDate | null;
}

// Minutes since local midnight, inclusive at both ends.
export interface EventHourRange {
  fromMinutes: number;
  toMinutes: number;
}

export interface EventFilter {
  eventName: string;
  nodeName: string;
  nodeType: string;
  dateRange: EventDateRange | null;
  hourRange: EventHourRange | null;
}

export const EMPTY_EVENT_FILTER: EventFilter = {
  eventName: "",
  nodeName: "",
  nodeType: "",
  dateRange: null,
  hourRange: null,
};

export function isEventFilterEmpty(filter: EventFilter): boolean {
  return (
    filter.eventName.trim().length === 0 &&
    filter.nodeName.trim().length === 0 &&
    filter.nodeType.trim().length === 0 &&
    filter.dateRange === null &&
    filter.hourRange === null
  );
}

// Null when the filter constrains nothing. A node name the archetype does not
// know resolves to an empty id list, which matches nothing.
export function toTapeSearchCriteria(
  filter: EventFilter,
  nodeNames: ReadonlyMap<string, string>,
): TapeSearchCriteria | null {
  if (isEventFilterEmpty(filter)) return null;

  const nodeName = filter.nodeName.trim();
  const window = timeWindow(filter);

  return {
    eventType: trimmedOrNull(filter.eventName),
    nodeType: trimmedOrNull(filter.nodeType),
    nodeIds: nodeName.length === 0 ? null : resolveNodeIds(nodeName, nodeNames),
    fromUtc: window.fromUtc,
    toUtc: window.toUtc,
  };
}

function resolveNodeIds(
  nodeName: string,
  nodeNames: ReadonlyMap<string, string>,
): string[] {
  const needle = nodeName.toLowerCase();
  const nodeIds: string[] = [];

  for (const [nodeId, name] of nodeNames) {
    if (name.toLowerCase().includes(needle)) nodeIds.push(nodeId);
  }

  return nodeIds;
}

interface TimeWindow {
  fromUtc: string | null;
  toUtc: string | null;
}

// A date range covers whole days. A single date is narrowed by the hour range,
// and covers the whole day without one.
function timeWindow(filter: EventFilter): TimeWindow {
  const range = filter.dateRange;
  if (range === null) return { fromUtc: null, toUtc: null };

  const start = localMidnight(range.from);
  if (start === null) return { fromUtc: null, toUtc: null };

  if (range.to !== null) {
    const lastDay = localMidnight(range.to);
    if (lastDay === null) return { fromUtc: start.toISOString(), toUtc: null };

    return { fromUtc: start.toISOString(), toUtc: dayAfter(lastDay).toISOString() };
  }

  const hours = filter.hourRange;
  if (hours === null)
    return { fromUtc: start.toISOString(), toUtc: dayAfter(start).toISOString() };

  // The upper minute is included whole.
  const from = new Date(start.getTime() + hours.fromMinutes * 60_000);
  const to = new Date(start.getTime() + (hours.toMinutes + 1) * 60_000);

  return { fromUtc: from.toISOString(), toUtc: to.toISOString() };
}

// Built from its parts rather than parsed: "2026-12-03" parses as UTC midnight.
function localMidnight(date: IsoDate): Date | null {
  const parts = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  if (!parts) return null;

  const midnight = new Date(Number(parts[1]), Number(parts[2]) - 1, Number(parts[3]));
  return Number.isNaN(midnight.getTime()) ? null : midnight;
}

// Advanced by the calendar day, so the boundary stays at midnight across a
// daylight-saving change.
function dayAfter(midnight: Date): Date {
  const next = new Date(midnight);
  next.setDate(next.getDate() + 1);

  return next;
}

// The local parts, because toISOString() would carry the UTC day.
export function isoDateOf(date: Date): IsoDate {
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");

  return `${date.getFullYear()}-${month}-${day}`;
}

export function dateOf(date: IsoDate): Date | null {
  return localMidnight(date);
}

// `partial` is the typing state and is not an error; `invalid` is text that can
// no longer become a time.
export type ClockFieldState = "empty" | "partial" | "valid" | "invalid";

export function readClockFieldState(text: string): ClockFieldState {
  const trimmed = text.trim();
  if (trimmed.length === 0) return "empty";
  if (parseClockMinutes(trimmed) !== null) return "valid";

  return isClockPrefix(trimmed) ? "partial" : "invalid";
}

// A 24-hour clock time as minutes since midnight, or null when the text is not one.
export function parseClockMinutes(text: string): number | null {
  const parts = /^(\d{1,2}):(\d{2})$/.exec(text.trim());
  if (!parts) return null;

  const hours = Number(parts[1]);
  const minutes = Number(parts[2]);
  if (hours > 23 || minutes > 59) return null;

  return hours * 60 + minutes;
}

function isClockPrefix(text: string): boolean {
  const hoursOnly = /^(\d{1,2})$/.exec(text);
  if (hoursOnly) return Number(hoursOnly[1]) <= 23;

  if (/^\d{1,2}:$/.test(text)) return true;

  const oneMinuteDigit = /^(\d{1,2}):(\d)$/.exec(text);
  if (oneMinuteDigit) return Number(oneMinuteDigit[1]) <= 23;

  return false;
}

function trimmedOrNull(text: string): string | null {
  const trimmed = text.trim();

  return trimmed.length === 0 ? null : trimmed;
}
