import { Handle, Position, type Node, type NodeProps } from "@xyflow/react";
import { TriangleAlert } from "lucide-react";
import type { GhostNodeData } from "../../lib/graphTranslate";
import { humanizeName } from "../../lib/humanize";
import { Tooltip } from "../ui/Tooltip";

// A stand-in for a node the graph references but does not contain. Rendering it
// gives the edges into and out of the missing node somewhere to land, so they
// stay visible, selectable, and deletable. It carries no behavior: it cannot
// be dragged, selected, or connected, and it disappears once the last dead
// edge into it is deleted, because ghosts are derived from the edge list.
export function GhostNode({ data }: NodeProps<Node<GhostNodeData>>) {
  return (
    <div className="spondere-ghost-node">
      <div className="spondere-ghost-node__header">
        <TriangleAlert size={12} aria-hidden="true" />
        <span>Missing node</span>
      </div>
      <div className="spondere-ghost-node__id" title={data.nodeId}>
        {shortId(data.nodeId)}
      </div>
      <div className="spondere-node__ports">
        <div className="spondere-node__column spondere-node__column--inputs">
          {data.targetPorts.map((name) => (
            <Tooltip
              key={`target-${name}`}
              content={`Missing port '${name}' on a node the graph does not contain. Delete the edge on it.`}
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
          {data.sourcePorts.map((name) => (
            <Tooltip
              key={`source-${name}`}
              content={`Missing port '${name}' on a node the graph does not contain. Delete the edge on it.`}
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

// Enough of the id to recognize which missing node this is.
function shortId(nodeId: string): string {
  return nodeId.length > 13 ? `${nodeId.slice(0, 13)}…` : nodeId;
}
