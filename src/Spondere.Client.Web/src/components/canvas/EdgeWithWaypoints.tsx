import { useState, type MouseEvent, type PointerEvent } from "react";
import {
  BaseEdge,
  EdgeLabelRenderer,
  getBezierPath,
  useReactFlow,
  type EdgeProps,
} from "@xyflow/react";
import { buildEdgePath, insertionIndex, routePoints } from "../../lib/edgePath";
import type { EdgeWaypoint } from "../../types/graph";

// What an edge carries on the React Flow side: its route, whether the author can
// move that route, whether it closes a loop, and the writer the route changes go
// through. The writer arrives on the edge data rather than from a module-level
// hook, so the canvas stays the only owner of the graph.
export interface SpondereEdgeData {
  waypoints: EdgeWaypoint[];
  editable: boolean;
  isBackEdge: boolean;
  // The edge's endpoint does not resolve (missing node or port). Drawn dashed
  // in the danger color; deletable like any other edge.
  deadEdge: boolean;
  onRouteChange: ((edgeId: string, waypoints: EdgeWaypoint[]) => void) | null;
  order: number | null;
  showOrderBadge: boolean;
  onOrderChange: ((edgeId: string, order: number | null) => void) | null;
  [key: string]: unknown;
}

// The width of the band around the line that accepts a double-click. The line
// itself is one pixel wide, so a precise hit on it would be a precision task.
const HIT_WIDTH = 20;

// The canvas edge. Without waypoints it draws the bezier React Flow draws by
// default, so an unrouted graph looks exactly as it did. With waypoints it draws a
// rounded polyline through them, so an edge can be bent around nodes it would
// cross - the route hugs the points the author placed.
//
// Editing: double-clicking the line adds a point where it was clicked, and
// double-clicking a point removes it. A point is dragged to move it. The gesture
// lives here because the points are drawn here; the canvas owns the store write,
// so this component reports the route it wants and never writes the graph.
//
// The hit band is this component's own path rather than BaseEdge's, because
// BaseEdge draws its band under the line and cannot carry a handler. A click on
// the band still bubbles to the edge's group, so selecting and deleting an edge
// work as they did.
//
// The points render through EdgeLabelRenderer rather than as SVG, because they are
// HTML-sized dots that must not scale with the viewport zoom.
export function EdgeWithWaypoints(props: EdgeProps) {
  const {
    id,
    sourceX,
    sourceY,
    targetX,
    targetY,
    sourcePosition,
    targetPosition,
    data,
  } = props;

  const edgeData = data as SpondereEdgeData | undefined;
  const waypoints = edgeData?.waypoints ?? [];
  const editable = edgeData?.editable === true;
  const deadEdge = edgeData?.deadEdge === true;
  const onRouteChange = edgeData?.onRouteChange ?? null;
  const order = edgeData?.order ?? null;
  const showOrderBadge = edgeData?.showOrderBadge === true;
  const onOrderChange = edgeData?.onOrderChange ?? null;

  const { screenToFlowPosition } = useReactFlow();
  const [dragging, setDragging] = useState<{ index: number; point: EdgeWaypoint } | null>(null);
  const [editingOrder, setEditingOrder] = useState(false);
  const [orderDraft, setOrderDraft] = useState("");

  // The route as drawn: the dragged point replaces its stored position while the
  // gesture runs, so the line follows the cursor without a store write per frame.
  const drawnWaypoints = waypoints.map((waypoint, index) =>
    dragging?.index === index ? dragging.point : waypoint,
  );

  // An unrouted edge is the curve React Flow draws by default, so a graph with no
  // waypoints looks exactly as it did before routing existed. A routed edge follows
  // the points the author placed, which is the whole reason for placing them.
  const path =
    drawnWaypoints.length === 0
      ? getBezierPath({ sourceX, sourceY, targetX, targetY, sourcePosition, targetPosition })[0]
      : buildEdgePath({ sourceX, sourceY, targetX, targetY, waypoints: drawnWaypoints });

  // A double-click on the line adds a point where it landed. The point is spliced
  // into the segment it was clicked on, so a route bent twice keeps its bends in
  // the order the author drew them.
  const addPoint = (event: MouseEvent<SVGPathElement>) => {
    if (!editable || !onRouteChange) return;
    event.stopPropagation();

    const click = screenToFlowPosition({ x: event.clientX, y: event.clientY });
    const at = insertionIndex({ sourceX, sourceY, targetX, targetY, waypoints }, click);
    onRouteChange(id, [...waypoints.slice(0, at), click, ...waypoints.slice(at)]);
  };

  // A double-click on a point removes it.
  const removePoint = (index: number) => {
    if (!editable || !onRouteChange) return;
    onRouteChange(
      id,
      waypoints.filter((_, at) => at !== index),
    );
  };

  const startDrag = (event: PointerEvent<HTMLDivElement>, index: number) => {
    if (!editable) return;
    event.stopPropagation();
    event.currentTarget.setPointerCapture(event.pointerId);
    setDragging({ index, point: waypoints[index] });
  };

  const moveDrag = (event: PointerEvent<HTMLDivElement>, index: number) => {
    if (dragging?.index !== index) return;
    setDragging({
      index,
      point: screenToFlowPosition({ x: event.clientX, y: event.clientY }),
    });
  };

  // Where the badge sits: the canvas center for a straight edge, the middle
  // route pin for a routed one (source, waypoints and target in order).
  const routePointsForBadge =
    drawnWaypoints.length === 0
      ? null
      : routePoints({ sourceX, sourceY, targetX, targetY, waypoints: drawnWaypoints });
  const badgePoint = routePointsForBadge
    ? routePointsForBadge[Math.floor(routePointsForBadge.length / 2)]
    : { x: (sourceX + targetX) / 2, y: (sourceY + targetY) / 2 };

  const beginOrderEdit = () => {
    if (!onOrderChange) return;
    setOrderDraft(order === null ? "" : String(order));
    setEditingOrder(true);
  };

  // Enter and blur commit, Escape cancels. The draft parses to a non-negative
  // integer; an empty draft clears the order; anything else closes the edit
  // without writing, so an invalid value never reaches the graph.
  const commitOrderEdit = () => {
    const trimmed = orderDraft.trim();
    setEditingOrder(false);
    if (trimmed === "") {
      onOrderChange?.(id, null);
      return;
    }
    const parsed = Number(trimmed);
    if (!Number.isInteger(parsed) || parsed < 0) return;
    onOrderChange?.(id, parsed);
  };

  const cancelOrderEdit = () => {
    setEditingOrder(false);
    setOrderDraft("");
  };

  // The release is the one write per gesture: the store sees the final position
  // once, so undo takes back the whole move rather than every frame of it.
  const endDrag = (event: PointerEvent<HTMLDivElement>, index: number) => {
    if (dragging?.index !== index) return;
    event.currentTarget.releasePointerCapture(event.pointerId);

    const point = dragging.point;
    setDragging(null);
    onRouteChange?.(
      id,
      waypoints.map((waypoint, at) => (at === index ? point : waypoint)),
    );
  };

  return (
    <>
      <BaseEdge
        id={id}
        path={path}
        interactionWidth={0}
        className={
          deadEdge
            ? "spondere-edge spondere-edge--dead"
            : edgeData?.isBackEdge
              ? "spondere-edge spondere-edge--back"
              : "spondere-edge"
        }
      />

      {/* The hit band is drawn with zero opacity rather than a transparent stroke:
          React Flow's edge group hit-tests on the painted stroke, so a band with no
          opacity stays hittable while showing nothing. */}
      {editable && (
        <path
          d={path}
          fill="none"
          strokeOpacity={0}
          strokeWidth={HIT_WIDTH}
          onDoubleClick={addPoint}
        />
      )}

      {editable && (
        <EdgeLabelRenderer>
          {routePoints({ sourceX, sourceY, targetX, targetY, waypoints: drawnWaypoints })
            .slice(1, -1)
            .map((point, index) => (
              <div
                key={index}
                className="spondere-edge__waypoint nodrag nopan"
                style={{
                  transform: `translate(-50%, -50%) translate(${point.x}px, ${point.y}px)`,
                }}
                onDoubleClick={(event) => {
                  event.stopPropagation();
                  removePoint(index);
                }}
                onPointerDown={(event) => startDrag(event, index)}
                onPointerMove={(event) => moveDrag(event, index)}
                onPointerUp={(event) => endDrag(event, index)}
              />
            ))}
        </EdgeLabelRenderer>
      )}

      {showOrderBadge && (
        <EdgeLabelRenderer>
          {editingOrder ? (
            <input
              type="number"
              min={0}
              autoFocus
              className="spondere-edge__order-badge-input nodrag"
              style={{
                transform: `translate(-50%, -50%) translate(${badgePoint.x}px, ${badgePoint.y}px)`,
              }}
              value={orderDraft}
              onChange={(event) => setOrderDraft(event.target.value)}
              onBlur={commitOrderEdit}
              onKeyDown={(event) => {
                if (event.key === "Enter") commitOrderEdit();
                else if (event.key === "Escape") cancelOrderEdit();
              }}
            />
          ) : (
            <div
              className={
                order === null
                  ? "spondere-edge__order-badge spondere-edge__order-badge--unset nodrag nopan"
                  : "spondere-edge__order-badge nodrag nopan"
              }
              style={{
                transform: `translate(-50%, -50%) translate(${badgePoint.x}px, ${badgePoint.y}px)`,
              }}
              onDoubleClick={(event) => {
                event.stopPropagation();
                beginOrderEdit();
              }}
            >
              {order === null ? "" : order}
            </div>
          )}
        </EdgeLabelRenderer>
      )}
    </>
  );
}
