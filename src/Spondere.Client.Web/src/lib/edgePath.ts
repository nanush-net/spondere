import type { EdgeWaypoint } from "../types/graph";

// The seam between an edge's route and the SVG it becomes. Pure functions: no
// React, no state, no side effects - testable on their own. The edge component
// calls these and renders the string; it never builds a path by hand.

// The corner radius a bend is drawn with, in flow units. A polyline through
// waypoints would otherwise meet at hard angles, which reads as a different kind
// of line from the rounded edges drawn without waypoints.
const CORNER_RADIUS = 12;

export interface EdgeRoute {
  sourceX: number;
  sourceY: number;
  targetX: number;
  targetY: number;
  waypoints: EdgeWaypoint[];
}

// The route's points in order: the source port, every waypoint, the target port.
// An edge with no waypoints has two points, which is a straight line between its
// ports.
export function routePoints(route: EdgeRoute): EdgeWaypoint[] {
  return [
    { x: route.sourceX, y: route.sourceY },
    ...route.waypoints,
    { x: route.targetX, y: route.targetY },
  ];
}

// Builds the SVG path through the route's points, rounding each bend.
//
// A segment shorter than twice the corner radius would need the corner to eat
// past the segment's midpoint, so the radius is clamped to half the shorter of
// the two segments meeting at the bend. Without the clamp, two waypoints dropped
// close together draw a corner that overshoots and folds the path back on itself.
export function buildEdgePath(route: EdgeRoute): string {
  const points = routePoints(route);
  if (points.length < 2) return "";

  let path = `M ${points[0].x} ${points[0].y}`;

  for (let index = 1; index < points.length - 1; index += 1) {
    const previous = points[index - 1];
    const corner = points[index];
    const next = points[index + 1];

    const radius = Math.min(
      CORNER_RADIUS,
      distance(previous, corner) / 2,
      distance(corner, next) / 2,
    );

    const entry = pointTowards(corner, previous, radius);
    const exit = pointTowards(corner, next, radius);

    path += ` L ${entry.x} ${entry.y} Q ${corner.x} ${corner.y} ${exit.x} ${exit.y}`;
  }

  const last = points[points.length - 1];
  return `${path} L ${last.x} ${last.y}`;
}

// The point at a distance from `from` along the line to `towards`. A zero-length
// segment has no direction, so the point is `from` itself and the corner
// degenerates to a straight join.
function pointTowards(from: EdgeWaypoint, towards: EdgeWaypoint, distanceAway: number): EdgeWaypoint {
  const length = distance(from, towards);
  if (length === 0) return { x: from.x, y: from.y };

  const ratio = distanceAway / length;
  return {
    x: from.x + (towards.x - from.x) * ratio,
    y: from.y + (towards.y - from.y) * ratio,
  };
}

function distance(a: EdgeWaypoint, b: EdgeWaypoint): number {
  return Math.hypot(b.x - a.x, b.y - a.y);
}

// Where a new waypoint belongs on a route: the index of the waypoint list the
// click should be spliced at, so a point dropped on a segment joins that segment
// rather than being appended at the end.
//
// The segment is the one the click is nearest to, measured against the route as
// drawn - the straight line when there are no waypoints, and the bent route once
// there are. Measuring against the ports alone would put a click on a bent route
// into the wrong segment as soon as one waypoint exists.
export function insertionIndex(route: EdgeRoute, click: EdgeWaypoint): number {
  const points = routePoints(route);

  let bestIndex = 0;
  let bestDistance = Number.POSITIVE_INFINITY;

  for (let index = 0; index < points.length - 1; index += 1) {
    const distanceToSegment = distanceToSegmentOf(points[index], points[index + 1], click);
    if (distanceToSegment < bestDistance) {
      bestDistance = distanceToSegment;
      bestIndex = index;
    }
  }

  // The click lands in the segment starting at bestIndex, which is the gap
  // between route point bestIndex and bestIndex + 1. Waypoints are the points
  // after the source, so a click in the first segment inserts at waypoint 0.
  return bestIndex;
}

// The distance from a point to a line segment.
function distanceToSegmentOf(a: EdgeWaypoint, b: EdgeWaypoint, point: EdgeWaypoint): number {
  const lengthSquared = (b.x - a.x) ** 2 + (b.y - a.y) ** 2;
  if (lengthSquared === 0) return Math.hypot(point.x - a.x, point.y - a.y);

  const projection = ((point.x - a.x) * (b.x - a.x) + (point.y - a.y) * (b.y - a.y)) / lengthSquared;
  const clamped = Math.max(0, Math.min(1, projection));

  const nearestX = a.x + clamped * (b.x - a.x);
  const nearestY = a.y + clamped * (b.y - a.y);
  return Math.hypot(point.x - nearestX, point.y - nearestY);
}
