import type { Node, NodeProps } from "@xyflow/react";
import type { WaypointNodeData } from "../../lib/graphTranslate";

// The dot on an edge's route, rendered as a React Flow node so the marquee,
// Ctrl+click and group drag can select and move it like any other canvas
// item. The node's position is the waypoint minus half the dot size; RF
// transforms handle placement. Dragging is RF's own - the canvas derives the
// route from the dragged positions - so this component only renders and
// handles double-click to remove the waypoint.
export function WaypointNode({ data, selected }: NodeProps<Node<WaypointNodeData>>) {
  return (
    <div
      className={selected ? "spondere-waypoint spondere-waypoint--selected" : "spondere-waypoint"}
      title="Waypoint - double-click to remove, Delete key to remove when selected"
      onDoubleClick={(event) => {
        event.stopPropagation();
        data.onRemove?.(data.edgeId, data.index);
      }}
    />
  );
}
