import type { EdgeWaypoint } from "../types/graph";

// The seam between an edge's route and the SVG it becomes. Pure functions: no
// React, no state, no side effects - testable on their own. The edge component
// calls these and renders the string; it never builds a path by hand.
//
// A route is a polyline with rounded corners and horizontal stubs at the
// ports: the line leaves the source port horizontally for a short fixed
// distance, then turns toward the first waypoint (or the target); it arrives at
// the target the same way. Between waypoints it is straight, like the original
// polyline, so the pinned points always read as pins.

// The corner radius a bend is drawn with, in flow units. A bend tighter than
// the segments around it clamps to half the shorter segment.
const CORNER_RADIUS = 20;

// How far the route runs horizontally out of/into a port before it turns.
const PORT_LEAD = 20;

// How many points each rounded corner is sampled into.
const ARC_SAMPLES = 8;

export interface EdgeRoute {
  sourceX: number;
  sourceY: number;
  targetX: number;
  targetY: number;
  waypoints: EdgeWaypoint[];
}

// The route's logical points in order: the source port, every waypoint, the
// target port. An edge with no waypoints has two points.
export function routePoints(route: EdgeRoute): EdgeWaypoint[] {
  return [
    { x: route.sourceX, y: route.sourceY },
    ...route.waypoints,
    { x: route.targetX, y: route.targetY },
  ];
}

// The drawn points in order: source, the stub end, the waypoints, the entry
// stub end, the target. The stubs are what let the route leave and enter a
// horizontal port port face-on.
function drawPoints(route: EdgeRoute): EdgeWaypoint[] {
  const points = routePoints(route);
  const source = points[0];
  const target = points[points.length - 1];
  return [
    source,
    { x: source.x + PORT_LEAD, y: source.y },
    ...points.slice(1, -1),
    { x: target.x - PORT_LEAD, y: target.y },
    target,
  ];
}

// Which logical span each drawn segment belongs to: the index into the straight
// segments of the logical route (source-to-waypoint-1 ... waypoint-N-to-target).
// Both segments of a port stub belong to the span next to that port.
function spanOf(segmentIndex: number, waypointCount: number): number {
  return Math.min(Math.max(segmentIndex - 1, 0), waypointCount);
}

// The dense polyline the path is made of, with the span each segment belongs
// to. Straight runs are their endpoints only; rounded corners are sampled.
function sampleRoute(route: EdgeRoute): { points: EdgeWaypoint[]; spans: number[] } {
  const drawn = drawPoints(route);
  const waypointCount = drawn.length - 4;

  const samples: EdgeWaypoint[] = [drawn[0]];
  const spans: number[] = [];
  // The corner loop consumes straight runs up to each bend, so the walk keeps
  // a cursor into `drawn`.
  let cursor = drawn[0];

  for (let index = 1; index < drawn.length; index += 1) {
    const point = drawn[index];
    const isLast = index === drawn.length - 1;

    if (isLast) {
      pushSample(samples, spans, point, spanOf(index - 1, waypointCount));
      break;
    }

    const next = drawn[index + 1];
    const radius = Math.min(
      CORNER_RADIUS,
      distance(cursor, point) / 2,
      distance(point, next) / 2,
    );
    const entry = pointTowards(point, cursor, radius);
    const exit = pointTowards(point, next, radius);

    pushSample(samples, spans, entry, spanOf(index - 1, waypointCount));
    sampleQuadratic(samples, spans, entry, point, exit, spanOf(index - 1, waypointCount));
    cursor = exit;
  }

  return { points: samples, spans };
}

// Builds the SVG path through the route, as described at the top of this file.
export function buildEdgePath(route: EdgeRoute): string {
  const { points } = sampleRoute(route);
  if (points.length < 2) return "";

  const [first, ...rest] = points;
  let path = `M ${format(first.x)} ${format(first.y)}`;
  for (const point of rest) {
    path += ` L ${format(point.x)} ${format(point.y)}`;
  }
  return path;
}

// Quadratic arc through the corner control point, sampled into the polyline.
function sampleQuadratic(
  samples: EdgeWaypoint[],
  spans: number[],
  p0: EdgeWaypoint,
  control: EdgeWaypoint,
  p1: EdgeWaypoint,
  span: number,
): void {
  for (let step = 1; step <= ARC_SAMPLES; step += 1) {
    const t = step / ARC_SAMPLES;
    const mt = 1 - t;
    const point = {
      x: mt * mt * p0.x + 2 * mt * t * control.x + t * t * p1.x,
      y: mt * mt * p0.y + 2 * mt * t * control.y + t * t * p1.y,
    };
    pushSample(samples, spans, point, span);
  }
}

function pushSample(
  samples: EdgeWaypoint[],
  spans: number[],
  point: EdgeWaypoint,
  span: number,
): void {
  const previous = samples[samples.length - 1];
  if (previous && previous.x === point.x && previous.y === point.y) return;
  if (samples.length > 0) spans.push(span);
  samples.push(point);
}

// The point at a distance from `from` along the line to `towards`. A zero-length
// segment has no direction, so the point is `from` itself.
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

function format(value: number): string {
  return String(Math.round(value * 10) / 10);
}

// Where a new waypoint belongs on a route: the index of the waypoint list the
// click should be spliced at, so a point dropped on a span joins that span
// rather than being appended at the end.
//
// The span is the one the click is nearest to, measured against the route as
// drawn - stubs, straight runs and corner arcs included.
export function insertionIndex(route: EdgeRoute, click: EdgeWaypoint): number {
  const { points, spans } = sampleRoute(route);
  if (points.length < 2) return 0;

  let bestIndex = 0;
  let bestDistance = Number.POSITIVE_INFINITY;

  for (let index = 0; index < points.length - 1; index += 1) {
    const distanceToSegment = distanceToSegmentOf(points[index], points[index + 1], click);
    if (distanceToSegment < bestDistance) {
      bestDistance = distanceToSegment;
      bestIndex = spans[index];
    }
  }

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
