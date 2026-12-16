import { useContext, useEffect, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import {
  Handle,
  Position,
  useConnection,
  useNodeConnections,
  useStore,
  type ConnectionState,
  type InternalNode,
  type Node,
  type NodeConnection,
  type NodeProps,
} from "@xyflow/react";
import { Pencil } from "lucide-react";
import { ACTIVATION_SIGNAL_TYPE, type SpondereNodeData } from "../../lib/graphTranslate";
import { humanizeName, descriptorHint } from "../../lib/humanize";
import type { PortDescriptorDto } from "../../types/editor";
import { editorHistory } from "../../lib/editorHistory";
import { Tooltip } from "../ui/Tooltip";
import { IconButton } from "../ui/IconButton";
import { CanvasEditorContext } from "./CanvasEditorContext";

// Ports carry no per-type color. Many types are planned, user-authored types
// arrive with them, and the distinguishable-color space is small - a hue per
// type collides and stops meaning anything. Type is carried by the port label.
// Two scalable signals are spent instead: a port that carries an edge fills
// solid, and during a connection drag the ports that can legally receive it
// light in the primary accent. Compatibility is name-based:
// a port matches when its direction is opposite and its type name
// equals the dragged port's - or the target is the ActivationSignal placeholder,
// which accepts any type.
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

// Whether this port can receive the dragged connection: opposite direction, and
// the types match by the same rule the validator uses - the target port is
// the ActivationSignal placeholder (an input
// accepts any type), or the two type names are equal. A drag can start from
// either end, so the target of the prospective edge is whichever port is an
// input. The drag origin itself is excluded here - React Flow marks it with its
// own class, styled in the same accent.
function isCompatible(
  typeName: string,
  direction: "source" | "target",
  highlight: ConnectionHighlight,
): boolean {
  if (!highlight.inProgress || !highlight.sourceType) return false;
  if (highlight.fromType === direction) return false;

  const targetType = direction === "target" ? typeName : highlight.sourceType;
  const sourceType = direction === "target" ? highlight.sourceType : typeName;
  return targetType === ACTIVATION_SIGNAL_TYPE || sourceType === targetType;
}

// Handle ids on this node that carry at least one edge. React Flow reports each
// connection's endpoints; a source-side connection names this node's handle in
// sourceHandle, a target-side one in targetHandle. Collected per direction so an
// input and an output that share a name do not collide.
function collectConnected(
  connections: NodeConnection[],
  direction: "source" | "target",
): Set<string> {
  const ids = new Set<string>();
  for (const connection of connections) {
    const handleId = direction === "source" ? connection.sourceHandle : connection.targetHandle;
    if (handleId) ids.add(handleId);
  }
  return ids;
}

// The hover hint for one port: its name and carried type, then what it carries.
// The hint is dropped when the port declares none.
function portTooltip(port: PortDescriptorDto): string {
  return descriptorHint(port.name, port.typeName, port.tooltip);
}

// Connected fills solid; a compatible port takes the drag accent. The accent is
// added last and its rule sits later in the stylesheet, so it wins when a port
// is both.
function handleClassName(compatible: boolean, connected: boolean): string {
  const classes = ["spondere-node__handle"];
  if (connected) classes.push("spondere-node__handle--connected");
  if (compatible) classes.push("spondere-node__handle--compatible");
  return classes.join(" ");
}

// Custom React Flow node. Renders the display name over its namespaced type
// (falling back to the type name when no display name is set), and its declared
// ports as handles - inputs on the left (target), outputs on the right (source).
// An unregistered node type renders as a bare label with no ports.
// Hovering the header reveals a pencil that renames the node in place; the
// inspector rename is unchanged.
export function SpondereNode({ id, data }: NodeProps<Node<SpondereNodeData>>) {
  const descriptor = data.descriptor;
  const inputPorts = descriptor?.inputPorts ?? [];
  const outputPorts = descriptor?.outputPorts ?? [];

  const editorKey = useContext(CanvasEditorContext);
  const editable = useStore((s) => s.nodesDraggable) && editorKey !== null;
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState("");
  const editingRef = useRef(false);
  const inputRef = useRef<HTMLInputElement>(null);

  // Focus with the text selected so typing replaces the name wholesale.
  useEffect(() => {
    if (!editing) return;
    const input = inputRef.current;
    if (input) {
      input.focus();
      input.select();
    }
  }, [editing]);

  const beginRename = () => {
    setDraft(data.displayName ?? "");
    editingRef.current = true;
    setEditing(true);
  };

  const commitRename = () => {
    if (!editingRef.current) return;
    editingRef.current = false;
    const trimmed = draft.trim();
    if (editorKey) {
      // Empty reverts the display name to the node type, same as the inspector.
      editorHistory.renameNode(editorKey, id, trimmed.length === 0 ? null : trimmed);
    }
    setEditing(false);
  };

  const cancelRename = () => {
    editingRef.current = false;
    setEditing(false);
  };

  const onNameKeyDown = (event: ReactKeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Enter") {
      event.preventDefault();
      event.stopPropagation();
      commitRename();
      return;
    }
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      cancelRename();
    }
  };

  const highlight = useConnection<Node<SpondereNodeData>, ConnectionHighlight>(selectHighlight);

  const inputConnections = useNodeConnections({ handleType: "target" });
  const outputConnections = useNodeConnections({ handleType: "source" });
  const connectedInputs = collectConnected(inputConnections, "target");
  const connectedOutputs = collectConnected(outputConnections, "source");

  const issues = data.issues ?? [];

  return (
    <div className="spondere-node">
      <div className="spondere-node__header">
        {editable && !editing && (
          <IconButton
            icon={Pencil}
            tooltip="Rename node"
            tooltipSide="top"
            size={18}
            iconSize={12}
            className="canvas-edit-button nodrag"
            onClick={beginRename}
          />
        )}
        {editing ? (
          <div className="spondere-node__identity">
            <input
              ref={inputRef}
              className="spondere-node__name-input nodrag nopan"
              value={draft}
              aria-label="Node name"
              spellCheck={false}
              onChange={(event) => setDraft(event.target.value)}
              onKeyDown={onNameKeyDown}
              onBlur={commitRename}
            />
            <span className="spondere-node__type">{data.nodeType}</span>
          </div>
        ) : (
          /* The description rides the identity block alone. Wrapping the whole
             header would put this trigger around the issue badge's own, and a
             hover over the badge would answer with two hints at once. */
          <Tooltip
            content={descriptor?.description}
            side="top"
            contentClassName="spondere-node__header-tooltip"
          >
            <div className="spondere-node__identity">
              <span className="spondere-node__label">{data.displayName ?? data.nodeType}</span>
              <span className="spondere-node__type">{data.nodeType}</span>
            </div>
          </Tooltip>
        )}
        {issues.length > 0 && (
          <Tooltip
            content={issues.map((issue, index) => (
              <div key={`${issue.check}-${issue.key ?? ""}-${index}`} className="spondere-node__issue-line">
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
            <Tooltip
              key={port.name}
              content={portTooltip(port)}
              side="left"
              contentClassName="spondere-node__port-tooltip"
              disabled={highlight.inProgress}
            >
              <div className="spondere-node__port spondere-node__port--input">
                <Handle
                  id={port.name}
                  type="target"
                  position={Position.Left}
                  className={handleClassName(
                    isCompatible(port.typeName, "target", highlight),
                    connectedInputs.has(port.name),
                  )}
                />
                <span className="spondere-node__port-name">{humanizeName(port.name)}</span>
              </div>
            </Tooltip>
          ))}
          {/* Ports the type no longer declares: anchor points for edges that
              can no longer connect, so they stay visible and deletable. */}
          {data.missingInputPorts.map((name) => (
            <Tooltip
              key={`missing-${name}`}
              content={`Missing port '${name}' - the node does not declare it. Delete the edge on it.`}
              side="left"
              contentClassName="spondere-node__port-tooltip"
            >
              <div className="spondere-node__port spondere-node__port--input spondere-node__port--missing">
                <Handle
                  id={name}
                  type="target"
                  position={Position.Left}
                  className="spondere-node__handle spondere-node__handle--missing"
                  isConnectable={false}
                />
                <span className="spondere-node__port-name">{humanizeName(name)}</span>
              </div>
            </Tooltip>
          ))}
        </div>
        <div className="spondere-node__column spondere-node__column--outputs">
          {outputPorts.map((port) => (
            <Tooltip
              key={port.name}
              content={portTooltip(port)}
              side="right"
              contentClassName="spondere-node__port-tooltip"
              disabled={highlight.inProgress}
            >
              <div className="spondere-node__port spondere-node__port--output">
                <span className="spondere-node__port-name">{humanizeName(port.name)}</span>
                <Handle
                  id={port.name}
                  type="source"
                  position={Position.Right}
                  className={handleClassName(
                    isCompatible(port.typeName, "source", highlight),
                    connectedOutputs.has(port.name),
                  )}
                />
              </div>
            </Tooltip>
          ))}
          {data.missingOutputPorts.map((name) => (
            <Tooltip
              key={`missing-${name}`}
              content={`Missing port '${name}' - the node does not declare it. Delete the edge on it.`}
              side="right"
              contentClassName="spondere-node__port-tooltip"
            >
              <div className="spondere-node__port spondere-node__port--output spondere-node__port--missing">
                <span className="spondere-node__port-name">{humanizeName(name)}</span>
                <Handle
                  id={name}
                  type="source"
                  position={Position.Right}
                  className="spondere-node__handle spondere-node__handle--missing"
                  isConnectable={false}
                />
              </div>
            </Tooltip>
          ))}
        </div>
      </div>
    </div>
  );
}
