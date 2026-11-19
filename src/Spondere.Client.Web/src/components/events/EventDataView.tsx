import { useMemo } from "react";

// The event's payload, rendered as key and value rows. The payload arrives as
// JSON text, so one parser covers every event type, including a type a node
// defines after this pane was written - the pane never enumerates event types.
//
// A value renders as its text; a nested object or array is shown as JSON, which
// is what a config change's old and new values are.
export function EventDataView({ dataJson }: { dataJson: string | null }) {
  const entries = useMemo(() => parsePayload(dataJson), [dataJson]);

  if (entries === null) {
    return <pre className="event-data-raw">{dataJson}</pre>;
  }

  if (entries.length === 0) {
    return <span className="event-data-empty">No payload</span>;
  }

  return (
    <dl className="event-data-list">
      {entries.map(([key, value]) => (
        <div className="event-data-row" key={key}>
          <dt className="event-data-key">{key}</dt>
          <dd className="event-data-value">{formatValue(value)}</dd>
        </div>
      ))}
    </dl>
  );
}

// Reads the payload into key and value pairs. Returns null when the text is not
// an object, so the caller falls back to showing it as it arrived.
function parsePayload(dataJson: string | null): [string, unknown][] | null {
  if (!dataJson) return [];

  let parsed: unknown;
  try {
    parsed = JSON.parse(dataJson);
  } catch {
    return null;
  }

  if (typeof parsed !== "object" || parsed === null || Array.isArray(parsed)) {
    return null;
  }

  return Object.entries(parsed as Record<string, unknown>);
}

// One value as text. An absent value reads as a dash rather than as an empty
// cell, so a reader can tell "no value" from "empty string".
function formatValue(value: unknown): string {
  if (value === null || value === undefined) return "—";
  if (typeof value === "string") return value.length === 0 ? '""' : value;
  if (typeof value === "object") return JSON.stringify(value);
  return String(value);
}
