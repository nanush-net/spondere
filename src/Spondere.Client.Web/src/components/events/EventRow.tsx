import { CollapsibleChip } from "../ui/CollapsibleChip";
import { Tooltip } from "../ui/Tooltip";
import { EventDataView } from "./EventDataView";
import { ContentRefValue } from "./ContentRefValue";
import { formatMessageTime } from "../chat/formatTime";
import { readStringField, readContentParts } from "../../types/fieldAccess";
import { truncateId } from "../../lib/truncateId";
import type { CollectionItem } from "../../types/projections";

// Where an event reports an outcome, and which one. Null for the events that
// report none, which is most of them.
type EventOutcome = "success" | "danger" | null;

interface EventRowProps {
  item: CollectionItem;
  // Node id -> the name the graph author gave the node. Empty when the stream's
  // archetype has not resolved yet, which shows the node type alone.
  nodeNames: ReadonlyMap<string, string>;
}

// One event. Collapsed, the line is a row of fixed columns - outcome, type, node
// type, node name, time, seq - so the events read down the pane as a table rather
// than as one ragged sentence per event. The type is colored by who emits it, so
// a structural event reads apart from a semantic one without a separate column.
// Expanded, the body carries the payload and the rest of the envelope identity.
// Ids are shown by their tail: an id is a key, not something a reader reads out.
export function EventRow({ item, nodeNames }: EventRowProps) {
  const type = readStringField(item, "type") ?? "";
  const kind = readStringField(item, "kind") ?? "semantic";
  const timestamp = readStringField(item, "timestamp") ?? null;
  const seq = readStringField(item, "seq") ?? "";
  const nodeId = readStringField(item, "node_id");
  const nodeType = readStringField(item, "node_type");
  const runId = readStringField(item, "run_id");
  const loopContext = readStringField(item, "loop_context");
  const data = readStringField(item, "data") ?? null;
  const contentParts = readContentParts(item, "content_infos");

  const outcome = readOutcome(type, data);
  const nodeName = nodeId ? nodeNames.get(nodeId) : undefined;

  const header = (
    <>
      <OutcomeMark outcome={outcome} />
      <span className={`event-row-type event-row-type--${kind}`}>{type}</span>
      <span className="event-row-node-name">{nodeName}</span>
      <span className="event-row-node-type">{nodeType}</span>
      <span className="event-row-content">
        {contentParts.map((part, index) => (
          <ContentRefValue key={`${part.contentRef}-${index}`} part={part} />
        ))}
      </span>
      <span className="event-row-time">{formatMessageTime(timestamp)}</span>
      <span className="event-row-seq">#{seq}</span>
    </>
  );

  return (
    <CollapsibleChip header={header} className="event-row">
      <div className="event-row-body">
        <EventDataView dataJson={data} />
        {contentParts.length > 0 && (
          <dl className="event-data-list">
            {contentParts.map((part, index) => (
              <div key={`${part.contentRef}-${index}`} className="event-data-row">
                <dt className="event-data-key">{part.fileName ?? part.mediaType.toLowerCase()}</dt>
                <dd className="event-data-value">
                  <ContentRefValue part={part} />
                </dd>
              </div>
            ))}
          </dl>
        )}
        <dl className="event-data-list event-row-identity">
          <IdentityRow label="node" value={nodeId} />
          <IdentityRow label="run" value={runId} />
          {loopContext && (
            <IdentityRow
              label="loop"
              value={formatLoopContext(loopContext)}
              tooltip={loopContext}
              truncated={false}
            />
          )}
        </dl>
      </div>
    </CollapsibleChip>
  );
}

// The outcome an event reports, drawn as a solid square: green for a success, red
// for a failure, and a muted fill for an event that reports neither. The square is
// always present so the column holds its width and the table stays aligned.
function OutcomeMark({ outcome }: { outcome: EventOutcome }) {
  const modifier = outcome ? ` event-row-outcome--${outcome}` : "";
  return <span className={`event-row-outcome${modifier}`} />;
}

// One envelope identity field. Omitted when the event carries no value for it,
// which is the normal case for a stream-level event. The full value opens in the
// shared tooltip, because the row shows only the tail of an id.
function IdentityRow({
  label,
  value,
  tooltip,
  truncated = true,
}: {
  label: string;
  value: string | null | undefined;
  tooltip?: string;
  truncated?: boolean;
}) {
  if (!value) return null;

  return (
    <div className="event-data-row">
      <dt className="event-data-key">{label}</dt>
      <Tooltip content={tooltip ?? value} side="bottom">
        <dd className="event-data-value">{truncated ? truncateId(value) : value}</dd>
      </Tooltip>
    </div>
  );
}

// The outcome an event reports, or null when it reports none. The status is read
// from the payload, which is where a node and a run record their terminal state;
// the aborted types carry no payload, so their own name is the signal. Both are
// the event contract, not a list of event types this pane happens to know.
function readOutcome(type: string, dataJson: string | null): EventOutcome {
  const status = readPayloadStatus(dataJson);
  if (status === "failed") return "danger";
  if (status === "completed" || status === "success") return "success";
  if (type.endsWith("Aborted")) return "danger";
  return null;
}

function readPayloadStatus(dataJson: string | null): string | null {
  if (!dataJson) return null;

  let parsed: unknown;
  try {
    parsed = JSON.parse(dataJson);
  } catch {
    return null;
  }

  if (typeof parsed !== "object" || parsed === null) return null;

  const status = (parsed as { status?: unknown }).status;
  return typeof status === "string" ? status : null;
}

// The loop context as text: one entry per enclosing loop, outermost first, each
// showing the loop node's tail and its iteration. Falls back to the raw text when
// the value is not the array the envelope describes.
function formatLoopContext(loopContextJson: string): string {
  let parsed: unknown;
  try {
    parsed = JSON.parse(loopContextJson);
  } catch {
    return loopContextJson;
  }

  if (!Array.isArray(parsed)) return loopContextJson;

  const parts: string[] = [];
  for (const entry of parsed) {
    if (typeof entry !== "object" || entry === null) continue;
    const loopNodeId = (entry as { loop_node_id?: unknown }).loop_node_id;
    const iteration = (entry as { iteration?: unknown }).iteration;
    if (typeof loopNodeId !== "string") continue;
    parts.push(`${truncateId(loopNodeId)} @ ${String(iteration)}`);
  }

  return parts.length > 0 ? parts.join(" → ") : loopContextJson;
}
