import type { Edge, Node } from "@xyflow/react";
import type { EdgeWaypoint, GraphEdge, GraphNode, NodeConfig } from "../types/graph";
import type { ArchetypeNote } from "../types/entities";
import type { NodeDescriptorDto, ValidationIssueDto } from "../types/editor";
import { isAuthorSurfaced } from "./typeDefinitions";

// The seam between Spondere's graph model (GraphNode, GraphEdge) and React
// Flow's node/edge types. Pure functions: no React, no state, no side effects -
// testable on their own. Views translate through here and never reshape graph
// data by hand.

// React Flow node data payload - what the custom node component receives.
export interface SpondereNodeData {
  nodeType: string;
  displayName: string | null; // null = use nodeType as label
  descriptor: NodeDescriptorDto | null; // null if the type is not registered
  config: NodeConfig | null;
  issues: ValidationIssueDto[]; // validation issues anchored to this node
  // Ports referenced by edges whose type does not declare them (or is not
  // registered). Rendered as dashed ghost rows so the edge stays visible and
  // deletable.
  missingInputPorts: string[];
  missingOutputPorts: string[];
  [key: string]: unknown; // RF requires an index signature
}

// A stand-in for a node the graph references but does not contain. Edges need
// an endpoint node to render, so a missing node materializes as a ghost with
// one handle per referenced port; the edges stay visible and deletable. Ghosts
// are derived from the edge list, so deleting the last edge into one removes
// it.
export interface GhostNodeData {
  nodeId: string; // the missing node's id
  sourcePorts: string[]; // referenced as an edge source
  targetPorts: string[]; // referenced as an edge target
  [key: string]: unknown; // RF requires an index signature
}

// A waypoint rendered as a React Flow node so the marquee, multi-select and
// group drag see it. Position on the RF node is the waypoint minus half the
// dot size; the dot itself renders centered inside the node. edgeId is the
// edge's canvas key; index is the waypoint's place in the edge's list.
export interface WaypointNodeData {
  edgeId: string;
  index: number;
  // Removes this waypoint from its edge (double-click). Provided by the canvas.
  onRemove: ((edgeId: string, index: number) => void) | null;
  [key: string]: unknown; // RF requires an index signature
}

// The RF node id for a waypoint: edge key plus the index, namespaced so it can
// never collide with a node uuid (which contains no '#').
export function waypointNodeId(edgeId: string, index: number): string {
  return `${edgeId}#wp${index}`;
}

// The dot is 16px; the RF node is placed so the dot centers on the waypoint.
export const WAYPOINT_NODE_SIZE = 16;
export const WAYPOINT_NODE_OFFSET = WAYPOINT_NODE_SIZE / 2;

// React Flow node data payload for a note node. Notes carry no descriptor,
// config, or issues - just the markdown to render and the size to render it at.
// Width/height ride on the node itself (RF width/height), not in the payload.
export interface NoteNodeData {
  text: string;
  [key: string]: unknown; // RF requires an index signature
}

// The node kinds the canvas renders. Graph nodes carry SpondereNodeData; notes
// carry NoteNodeData; ghosts stand in for nodes the graph references but does
// not contain; waypoints carry WaypointNodeData.
export type CanvasNode =
  | Node<SpondereNodeData>
  | Node<NoteNodeData>
  | Node<GhostNodeData>
  | Node<WaypointNodeData>;

// Shared empty issue list. Every derive builds a fresh node payload, so a node
// with no issues must not get a fresh array here - it would read as a content
// change on every derive and defeat the identity reuse in reconcileNodes.
const NO_ISSUES: ValidationIssueDto[] = [];
const NO_PORTS: string[] = [];

// What an edge's rendering needs beyond its own data: whether the author may move
// its route, which edges close a loop, and the writer a route change goes through.
// Read-only surfaces pass no view, so their edges are unrouted-but-drawn and
// never editable. onWaypointRemove is how a waypoint node removes itself; null
// leaves double-click a no-op.
export interface EdgeView {
  editable: boolean;
  backEdgeKeys: ReadonlySet<string>;
  onRouteChange: ((edgeId: string, waypoints: EdgeWaypoint[]) => void) | null;
  onOrderChange: ((edgeId: string, order: number | null) => void) | null;
  onWaypointRemove: ((edgeId: string, index: number) => void) | null;
}

// The selection to render. The editor viewport owns the selection state; the
// read-only canvas passes none. waypointNodeIds are the RF node ids of the
// selected waypoints (see waypointNodeId).
export interface CanvasSelection {
  nodeIds: ReadonlySet<string>;
  noteIds: ReadonlySet<string>;
  waypointNodeIds: ReadonlySet<string>;
}

const NO_SELECTION: CanvasSelection = {
  nodeIds: new Set(),
  noteIds: new Set(),
  waypointNodeIds: new Set(),
};

// Spondere graph -> React Flow. Nodes carry position from the graph; edges map
// ports to RF handles so React Flow can route and validate connections. The
// selection drives RF selection styling - it is the single source of truth,
// so marquee multi-select and Ctrl/Cmd+click survive re-derivation. Notes,
// when given, are emitted as note RF nodes in the same array - one derive
// pass, no parallel note path. Notes carry zIndex -1 so graph nodes always
// render above them.
export function toReactFlow(
  nodes: GraphNode[],
  edges: GraphEdge[],
  descriptors: Map<string, NodeDescriptorDto>,
  selection?: CanvasSelection,
  issuesByNodeId?: Map<string, ValidationIssueDto[]>,
  edgeView?: EdgeView,
  notes?: ArchetypeNote[],
): { rfNodes: CanvasNode[]; rfEdges: Edge[] } {
  const selectedNodes = selection?.nodeIds ?? NO_SELECTION.nodeIds;
  const selectedNotes = selection?.noteIds ?? NO_SELECTION.noteIds;
  const selectedWaypoints = selection?.waypointNodeIds ?? NO_SELECTION.waypointNodeIds;
  const noteNodes: Node<NoteNodeData>[] = (notes ?? []).map((note) => ({
    id: note.id,
    type: "note",
    position: { x: note.x, y: note.y },
    width: note.width,
    height: note.height,
    zIndex: -1,
    connectable: false,
    selected: selectedNotes.has(note.id),
    data: { text: note.text },
  }));

  const nodesById = new Map(nodes.map((node) => [node.nodeId, node]));

  // An edge whose source or target cannot be resolved to a declared port can
  // never connect, so React Flow would drop it silently. Such edges are marked
  // dead and rendered dashed in the danger color, anchored to ghost ports on
  // the node (or to a ghost node standing in for the missing one), so the
  // author can see and delete them.
  const { deadEdgeKeys, missingInputPorts, missingOutputPorts, ghosts } = analyzeDeadEdges(
    edges,
    nodesById,
    descriptors,
  );

  const ghostNodes: Node<GhostNodeData>[] = ghosts.map((ghost) => ({
    id: ghost.nodeId,
    type: "ghost",
    position: ghost.position,
    draggable: false,
    selectable: false,
    deletable: false,
    connectable: false,
    data: {
      nodeId: ghost.nodeId,
      sourcePorts: ghost.sourcePorts,
      targetPorts: ghost.targetPorts,
    },
  }));

  // Waypoints render as RF nodes so the marquee, Ctrl+click and group drag
  // treat them like any other draggable dot on the canvas. Only the editing
  // canvas emits them (the read view passes no editable edge view). Keyed by
  // edge + index; a route edit re-creates them, which is why the selection
  // drops waypoint refs on any route change.
  const waypointNodes: Node<WaypointNodeData>[] = [];
  if (edgeView?.editable === true) {
    for (const edge of edges) {
      const key = edgeKey(edge);
      edge.waypoints.forEach((waypoint, index) => {
        const id = waypointNodeId(key, index);
        waypointNodes.push({
          id,
          type: "waypoint",
          position: { x: waypoint.x - WAYPOINT_NODE_OFFSET, y: waypoint.y - WAYPOINT_NODE_OFFSET },
          width: WAYPOINT_NODE_SIZE,
          height: WAYPOINT_NODE_SIZE,
          zIndex: 1,
          connectable: false,
          selected: selectedWaypoints.has(id),
          data: { edgeId: key, index, onRemove: edgeView.onWaypointRemove },
        });
      });
    }
  }

  const rfNodes: CanvasNode[] = [
    ...noteNodes,
    ...nodes.map((node): Node<SpondereNodeData> => ({
      id: node.nodeId,
      type: "spondere",
      position: { x: node.x, y: node.y },
      selected: selectedNodes.has(node.nodeId),
      data: {
        nodeType: node.nodeType,
        displayName: node.displayName ?? null,
        descriptor: descriptors.get(node.nodeType) ?? null,
        config: node.config,
        issues: issuesByNodeId?.get(node.nodeId) ?? NO_ISSUES,
        missingInputPorts: missingInputPorts.get(node.nodeId) ?? NO_PORTS,
        missingOutputPorts: missingOutputPorts.get(node.nodeId) ?? NO_PORTS,
      },
    })),
    ...ghostNodes,
    ...waypointNodes,
  ];

  // An order badge is meaningful only where the buffer has a delivery order to
  // state: an AND-convergent input port fed by more than one edge. Count edges
  // per (targetNodeId, targetPort) and keep the ones whose target port is
  // AND-convergent, so single-edge and OR inputs stay unbadged.
  // Dead edges deliver nothing, so they count neither toward the edge tally nor
  // as badge candidates.
  const targetCounts = new Map<string, number>();
  for (const edge of edges) {
    if (deadEdgeKeys.has(edgeKey(edge))) continue;
    const targetKey = `${edge.targetNodeId} ${edge.targetPort}`;
    targetCounts.set(targetKey, (targetCounts.get(targetKey) ?? 0) + 1);
  }
  const badgeEdgeKeys = new Set<string>();
  for (const edge of edges) {
    if (deadEdgeKeys.has(edgeKey(edge))) continue;
    const targetKey = `${edge.targetNodeId} ${edge.targetPort}`;
    if ((targetCounts.get(targetKey) ?? 0) < 2) continue;
    const targetNode = nodesById.get(edge.targetNodeId);
    const descriptor = targetNode ? descriptors.get(targetNode.nodeType) : undefined;
    const port = descriptor?.inputPorts.find((p) => p.name === edge.targetPort);
    if (port?.convergence === "And") badgeEdgeKeys.add(edgeKey(edge));
  }

  const rfEdges: Edge[] = edges.map((edge) => {
    const key = edgeKey(edge);

    return {
      id: key,
      type: "spondere",
      source: edge.sourceNodeId,
      sourceHandle: edge.sourcePort,
      target: edge.targetNodeId,
      targetHandle: edge.targetPort,
      data: {
        waypoints: edge.waypoints,
        editable: edgeView?.editable === true,
        isBackEdge: edgeView?.backEdgeKeys.has(key) === true,
        deadEdge: deadEdgeKeys.has(key),
        onRouteChange: edgeView?.onRouteChange ?? null,
        order: edge.order ?? null,
        showOrderBadge: badgeEdgeKeys.has(key),
        onOrderChange: edgeView?.onOrderChange ?? null,
      },
    };
  });

  return { rfNodes, rfEdges };
}

const isNoteNode = (node: CanvasNode): node is Node<NoteNodeData> => node.type === "note";
const isGraphNode = (node: CanvasNode): node is Node<SpondereNodeData> => node.type === "spondere";
const isGhostNode = (node: CanvasNode): node is Node<GhostNodeData> => node.type === "ghost";
export const isWaypointNode = (node: CanvasNode): node is Node<WaypointNodeData> =>
  node.type === "waypoint";

// Which edges cannot connect: an endpoint node or port that no longer exists.
// React Flow drops such edges without rendering them, so the canvas derives
// them here to anchor ghosts instead. Ghosts for missing nodes are placed by
// the surviving endpoint of one of their edges, or in a fallback grid.
interface DeadEdgeAnalysis {
  deadEdgeKeys: Set<string>;
  missingInputPorts: Map<string, string[]>;
  missingOutputPorts: Map<string, string[]>;
  ghosts: { nodeId: string; sourcePorts: string[]; targetPorts: string[]; position: { x: number; y: number } }[];
}

function analyzeDeadEdges(
  edges: GraphEdge[],
  nodesById: Map<string, GraphNode>,
  descriptors: Map<string, NodeDescriptorDto>,
): DeadEdgeAnalysis {
  const deadEdgeKeys = new Set<string>();
  const missingInputPorts = new Map<string, string[]>();
  const missingOutputPorts = new Map<string, string[]>();
  const ghostPorts = new Map<string, { sourcePorts: Set<string>; targetPorts: Set<string> }>();

  const portExists = (
    nodeId: string,
    portName: string,
    side: "source" | "target",
  ): boolean => {
    const node = nodesById.get(nodeId);
    if (!node) return false;
    const descriptor = descriptors.get(node.nodeType);
    const ports = side === "source" ? descriptor?.outputPorts : descriptor?.inputPorts;
    return ports?.some((port) => port.name === portName) === true;
  };

  const addMissing = (nodeId: string, side: "source" | "target", port: string) => {
    if (!nodesById.has(nodeId)) {
      const ghost = ghostPorts.get(nodeId) ?? { sourcePorts: new Set(), targetPorts: new Set() };
      (side === "source" ? ghost.sourcePorts : ghost.targetPorts).add(port);
      ghostPorts.set(nodeId, ghost);
      return;
    }
    const map = side === "source" ? missingOutputPorts : missingInputPorts;
    const list = map.get(nodeId) ?? [];
    if (!list.includes(port)) list.push(port);
    map.set(nodeId, list);
  };

  for (const edge of edges) {
    const sourceOk = portExists(edge.sourceNodeId, edge.sourcePort, "source");
    const targetOk = portExists(edge.targetNodeId, edge.targetPort, "target");
    if (sourceOk && targetOk) continue;
    deadEdgeKeys.add(edgeKey(edge));
    if (!sourceOk) addMissing(edge.sourceNodeId, "source", edge.sourcePort);
    if (!targetOk) addMissing(edge.targetNodeId, "target", edge.targetPort);
  }

  const ghosts = [...ghostPorts.entries()].map(([nodeId, ports], index) => ({
    nodeId,
    sourcePorts: [...ports.sourcePorts],
    targetPorts: [...ports.targetPorts],
    position: ghostPosition(nodeId, edges, nodesById, index),
  }));

  return { deadEdgeKeys, missingInputPorts, missingOutputPorts, ghosts };
}

// A ghost sits beside the surviving endpoint of one of its edges, offset to
// the side it would have fed. With both endpoints missing it falls back to a
// cascade in the top-left of the canvas.
function ghostPosition(
  nodeId: string,
  edges: GraphEdge[],
  nodesById: Map<string, GraphNode>,
  index: number,
): { x: number; y: number } {
  for (const edge of edges) {
    let ghostIsSource = false;
    let otherId: string | null = null;
    if (edge.sourceNodeId === nodeId) {
      ghostIsSource = true;
      otherId = edge.targetNodeId;
    } else if (edge.targetNodeId === nodeId) {
      otherId = edge.sourceNodeId;
    }
    if (otherId === null) continue;
    const other = nodesById.get(otherId);
    if (!other) continue;
    return {
      x: other.x + (ghostIsSource ? -320 : 320),
      y: other.y + (index % 3) * 72,
    };
  }

  return { x: index * 96, y: index * 96 };
}

// Whether two derived nodes carry the same content. A node whose content did not
// change can keep its previous object, so React Flow's identity check keeps the
// internals it measured. Compared by value where the derive always builds a
// fresh value (position, data), by reference where the source is already stable
// (descriptor, config, issues). Notes carry no reference-stable fields, so
// every field is compared by value.
function sameNodeContent(a: CanvasNode, b: CanvasNode): boolean {
  if (isNoteNode(a) && isNoteNode(b)) return sameNoteContent(a, b);
  if (isGraphNode(a) && isGraphNode(b)) {
    return (
      a.selected === b.selected &&
      a.position.x === b.position.x &&
      a.position.y === b.position.y &&
      a.data.nodeType === b.data.nodeType &&
      a.data.displayName === b.data.displayName &&
      a.data.descriptor === b.data.descriptor &&
      a.data.config === b.data.config &&
      a.data.issues === b.data.issues &&
      a.data.missingInputPorts.join(",") === b.data.missingInputPorts.join(",") &&
      a.data.missingOutputPorts.join(",") === b.data.missingOutputPorts.join(",")
    );
  }
  if (isGhostNode(a) && isGhostNode(b)) {
    return (
      a.position.x === b.position.x &&
      a.position.y === b.position.y &&
      a.data.nodeId === b.data.nodeId &&
      a.data.sourcePorts.join(",") === b.data.sourcePorts.join(",") &&
      a.data.targetPorts.join(",") === b.data.targetPorts.join(",")
    );
  }
  // onRemove is a fresh closure per derive, so identity is compared on the
  // coordinates that place the dot, not the callback.
  if (isWaypointNode(a) && isWaypointNode(b)) {
    return (
      a.selected === b.selected &&
      a.position.x === b.position.x &&
      a.position.y === b.position.y &&
      a.data.edgeId === b.data.edgeId &&
      a.data.index === b.data.index
    );
  }
  return false;
}

function sameNoteContent(a: Node<NoteNodeData>, b: Node<NoteNodeData>): boolean {
  return (
    a.selected === b.selected &&
    a.position.x === b.position.x &&
    a.position.y === b.position.y &&
    a.width === b.width &&
    a.height === b.height &&
    a.data.text === b.data.text
  );
}

// Reconcile a freshly derived node list against the rendered one. React Flow
// stores each node's measured size on the node object itself and only keeps its
// internals when the object identity is unchanged; a wholesale replacement
// therefore drops every measurement, and a node without a measurement renders
// hidden (its edges cannot be positioned either). Reusing the previous object
// when the content is unchanged keeps the measurements, and carrying `measured`
// onto a changed node keeps the node visible until it is re-measured. Order
// follows the derived list; a node it no longer names drops out.
export function reconcileNodes(
  previous: CanvasNode[],
  derived: CanvasNode[],
): CanvasNode[] {
  const previousById = new Map(previous.map((node) => [node.id, node]));

  return derived.map((next) => {
    const current = previousById.get(next.id);
    if (!current) return next;
    if (sameNodeContent(current, next)) return current;

    // Copied, not aliased: React Flow mutates the measured size on the node it
    // is handed, so a shared object would leak across nodes.
    return current.measured ? { ...next, measured: { ...current.measured } } : next;
  });
}

// Whether reconciling would keep every previous node object as-is (same length,
// same reference at every index - reconcile reuses the previous object when the
// content matches). Callers use this to leave React Flow's `nodes` prop
// untouched when a re-derive produced nothing new.
export function sameNodeArray(previous: CanvasNode[], reconciled: CanvasNode[]): boolean {
  return previous.length === reconciled.length && reconciled.every((node, i) => node === previous[i]);
}

// Stable edge identity: one string per connection, used as the RF edge id and
// as the edit store's edge key. The server builds the same string for the keys it
// sends back, so the two sides agree on what names an edge.
export function edgeKey(edge: GraphEdge): string {
  return `${edge.sourceNodeId}.${edge.sourcePort}->${edge.targetNodeId}.${edge.targetPort}`;
}

// A new connection between two ports, routed straight. Every edge carries its
// waypoints, so this is the one place a freshly drawn edge states that it has
// none.
export function newEdge(
  sourceNodeId: string,
  sourcePort: string,
  targetNodeId: string,
  targetPort: string,
): GraphEdge {
  return { sourceNodeId, sourcePort, targetNodeId, targetPort, order: null, waypoints: [] };
}

// The reserved accept-any type name. A port declaring it is a type
// variable with no inference: an input activation port accepts any type. Defined
// once here so the drag-time check and the node renderer's highlight share it.
export const ACTIVATION_SIGNAL_TYPE = "ActivationSignal";

// Drag-time connection validation (name-based).
// The source port must be an output on the source descriptor, the target port an
// input on the target descriptor, and the types must match: either the target is
// the ActivationSignal placeholder (accepts any type), or the two type names are
// equal. General type-variable inference is still validation's job.
export function canConnect(
  source: NodeDescriptorDto,
  sourcePortName: string,
  target: NodeDescriptorDto,
  targetPortName: string,
): boolean {
  const sourcePort = source.outputPorts.find((p) => p.name === sourcePortName);
  const targetPort = target.inputPorts.find((p) => p.name === targetPortName);

  if (!sourcePort || !targetPort) return false;

  return (
    targetPort.typeName === ACTIVATION_SIGNAL_TYPE ||
    sourcePort.typeName === targetPort.typeName
  );
}

// A new node's identity, generated at creation and immutable thereafter.
// Config keys (`<node-id>.<input-name>`) survive future renames.
export function generateNodeId(): string {
  return crypto.randomUUID();
}

// The config a freshly placed node starts with: every input and value field whose
// type leaves surfacing to the author starts surfaced, so a new node needs no
// authoring before its values reach the config surface. A type that surfaces
// itself, never surfaces, or is graph-only contributes nothing, so a node with no
// author-decided input or field starts with no config at all. Returns null in
// that case.
export function initialSurfacingOf(descriptor: NodeDescriptorDto | null): NodeConfig | null {
  if (!descriptor) return null;

  const surfacedInputs = [
    ...descriptor.inputPorts.filter((port) => isAuthorSurfaced(port.typeDefinition)).map((port) => port.name),
    ...descriptor.valueFields.filter((field) => isAuthorSurfaced(field.typeDefinition)).map((field) => field.name),
  ];

  return surfacedInputs.length === 0 ? null : { surfacedInputs, values: {} };
}

// Group validation issues by the node they point at, for canvas markers and the
// inspector. Node checks key on the node id; edge checks key on the edge
// ("source.port->target.port"), so the source node is the id before the first
// dot. Graph-wide issues (null key) belong to no node and are skipped.
export function groupIssuesByNode(issues: ValidationIssueDto[]): Map<string, ValidationIssueDto[]> {
  const byNode = new Map<string, ValidationIssueDto[]>();
  for (const issue of issues) {
    const nodeId = issueNodeId(issue);
    if (nodeId === null) continue;
    const group = byNode.get(nodeId);
    if (group) group.push(issue);
    else byNode.set(nodeId, [issue]);
  }
  return byNode;
}

export function issueNodeId(issue: ValidationIssueDto): string | null {
  if (issue.key === null) return null;
  // Edge-keyed issues carry "source.port->target.port", so the source node id is the
  // text before the first dot. Node-keyed issues carry the node id alone.
  if (issue.key.includes("->")) return issue.key.split(".")[0];
  return issue.key;
}
