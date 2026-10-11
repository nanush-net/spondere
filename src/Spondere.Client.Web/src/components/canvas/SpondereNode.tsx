import {
  Handle,
  Position,
  useConnection,
  type ConnectionState,
  type InternalNode,
  type Node,
  type NodeProps,
} from "@xyflow/react";
import type { SpondereNodeData } from "../../lib/graphTranslate";
import { humanizeName } from "../config/fieldLabels";
import { Tooltip } from "../ui/Tooltip";

// Ports carry no per-type color. Many types are planned, user-authored types
// arrive with them, and the distinguishable-color space is small - a hue per
// type collides and stops meaning anything. Type is carried by the port label.
// Color is spent on the transient, scalable signal instead: during a connection
// drag the ports that can legally receive it light in the primary accent
// (D-UI-017). Compatibility is name-based (D-GE-013): a port matches when its
// type name equals the dragged port's and its direction is opposite.
interface ConnectionHighlight {
  inProgress: boolean;
  sourceType: string | null;
  fromType: "source" | "target" | null;
}

const IDLE_HIGHLIGHT: ConnectionHighlight = {
  inProgress: false,
  sourceType: null,
  fromType: null,
};

// Selects only primitives, so the shallow comparison in useConnection keeps the
// node from re-rendering on every pointer move during a drag.
function selectHighlight(
  connection: ConnectionState<InternalNode<Node<SpondereNodeData>>>,
): ConnectionHighlight {
  if (!connection.inProgress) return IDLE_HIGHLIGHT;

  const fromDescriptor = connection.fromNode.data.descriptor;
  const fromPorts =
    connection.fromHandle.type === "source"
      ? fromDescriptor?.outputPorts
      : fromDescriptor?.inputPorts;
  const fromPort = fromPorts?.find((p) => p.name === connection.fromHandle.id);

  return {
    inProgress: true,
    sourceType: fromPort?.typeName ?? null,
    fromType: connection.fromHandle.type,
  };
}

// Whether this port can receive the dragged connection: same type name, opposite
// direction. The drag origin itself is excluded here - React Flow marks it with
// its own class, styled in the same accent.
function isCompatible(
  typeName: string,
  direction: "source" | "target",
  highlight: ConnectionHighlight,
): boolean {
  if (!highlight.inProgress || !highlight.sourceType) return false;
  return typeName === highlight.sourceType && highlight.fromType !== direction;
}

function handleClassName(compatible: boolean): string {
  return compatible
    ? "spondere-node__handle spondere-node__handle--compatible"
    : "spondere-node__handle";
}

// Custom React Flow node. Renders the display name as the label, falling back
// to the node type name when none is set, and its declared ports as handles -
// inputs on the left (target), outputs on the right (source). An unregistered
// node type renders as a bare label with no ports.
export function SpondereNode({ data }: NodeProps<Node<SpondereNodeData>>) {
  const descriptor = data.descriptor;
  const inputPorts = descriptor?.inputPorts ?? [];
  const outputPorts = descriptor?.outputPorts ?? [];

  const highlight = useConnection<Node<SpondereNodeData>, ConnectionHighlight>(selectHighlight);

  const issues = data.issues ?? [];

  return (
    <div className="spondere-node">
      <div className="spondere-node__header">
        <span className="spondere-node__label">{data.displayName ?? data.nodeType}</span>
        {issues.length > 0 && (
          <Tooltip
            content={issues.map((issue) => (
              <div key={`${issue.check}-${issue.key ?? ""}`} className="spondere-node__issue-line">
                <span className="spondere-node__issue-problem">{issue.problem}</span>
                <span className="spondere-node__issue-resolution">{issue.resolution}</span>
              </div>
            ))}
          >
            <span className="spondere-node__issue-badge" aria-label={`${issues.length} issues`}>
              {issues.length}
            </span>
          </Tooltip>
        )}
      </div>
      {/* Two columns: inputs on the left, outputs on the right, both starting at
          the top of the ports section. */}
      <div className="spondere-node__ports">
        <div className="spondere-node__column spondere-node__column--inputs">
          {inputPorts.map((port) => (
            <div className="spondere-node__port spondere-node__port--input" key={port.name}>
              <Handle
                id={port.name}
                type="target"
                position={Position.Left}
                className={handleClassName(isCompatible(port.typeName, "target", highlight))}
              />
              <span className="spondere-node__port-name">{humanizeName(port.name)}</span>
            </div>
          ))}
        </div>
        <div className="spondere-node__column spondere-node__column--outputs">
          {outputPorts.map((port) => (
            <div className="spondere-node__port spondere-node__port--output" key={port.name}>
              <span className="spondere-node__port-name">{humanizeName(port.name)}</span>
              <Handle
                id={port.name}
                type="source"
                position={Position.Right}
                className={handleClassName(isCompatible(port.typeName, "source", highlight))}
              />
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
