import type { Edge, Node } from "@xyflow/react";
import type { EdgeWaypoint, GraphEdge, GraphNode, NodeConfig } from "../types/graph";
import type { ArchetypeNote } from "../types/entities";
import type { NodeDescriptorDto, ValidationIssueDto } from "../types/editor";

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
  [key: string]: unknown; // RF requires an index signature
}

// React Flow node data payload for a note node. Notes carry no descriptor,
// config, or issues - just the markdown to render and the size to render it at.
// Width/height ride on the node itself (RF width/height), not in the payload.
export interface NoteNodeData {
  text: string;
  [key: string]: unknown; // RF requires an index signature
}

// The two node kinds the canvas renders. Graph nodes carry SpondereNodeData;
// notes carry NoteNodeData.
export type CanvasNode = Node<SpondereNodeData> | Node<NoteNodeData>;

// Shared empty issue list. Every derive builds a fresh node payload, so a node
// with no issues must not get a fresh array here - it would read as a content
// change on every derive and defeat the identity reuse in reconcileNodes.
const NO_ISSUES: ValidationIssueDto[] = [];

// What an edge's rendering needs beyond its own data: whether the author may move
// its route, which edges close a loop, and the writer a route change goes through.
// Read-only surfaces pass no view, so their edges are unrouted-but-drawn and
// never editable.
export interface EdgeView {
  editable: boolean;
  backEdgeKeys: ReadonlySet<string>;
  onRouteChange: ((edgeId: string, waypoints: EdgeWaypoint[]) => void) | null;
  onOrderChange: ((edgeId: string, order: number | null) => void) | null;
}

// Spondere graph -> React Flow. Nodes carry position from the graph; edges map
// ports to RF handles so React Flow can route and validate connections.
// selectedNodeId drives RF selection styling from the viewport, so programmatic
// selection (context menu, inspector) stays consistent with canvas clicks.
// notes, when given, are emitted as note RF nodes in the same array - one
// derive pass, no parallel note path. Notes carry zIndex -1 so graph nodes
// always render above them. selectedNoteId drives note selection styling, the
// note counterpart to selectedNodeId.
export function toReactFlow(
  nodes: GraphNode[],
  edges: GraphEdge[],
  descriptors: Map<string, NodeDescriptorDto>,
  selectedNodeId?: string | null,
  issuesByNodeId?: Map<string, ValidationIssueDto[]>,
  edgeView?: EdgeView,
  notes?: ArchetypeNote[],
  selectedNoteId?: string | null,
): { rfNodes: CanvasNode[]; rfEdges: Edge[] } {
  const noteNodes: Node<NoteNodeData>[] = (notes ?? []).map((note) => ({
    id: note.id,
    type: "note",
    position: { x: note.x, y: note.y },
    width: note.width,
    height: note.height,
    zIndex: -1,
    connectable: false,
    selected: note.id === selectedNoteId,
    data: { text: note.text },
  }));

  const rfNodes: CanvasNode[] = [
    ...noteNodes,
    ...nodes.map((node): Node<SpondereNodeData> => ({
      id: node.nodeId,
      type: "spondere",
      position: { x: node.x, y: node.y },
      selected: node.nodeId === selectedNodeId,
      data: {
        nodeType: node.nodeType,
        displayName: node.displayName ?? null,
        descriptor: descriptors.get(node.nodeType) ?? null,
        config: node.config,
        issues: issuesByNodeId?.get(node.nodeId) ?? NO_ISSUES,
      },
    })),
  ];

  // An order badge is meaningful only where the buffer has a delivery order to
  // state: an AND-convergent input port fed by more than one edge. Count edges
  // per (targetNodeId, targetPort) and keep the ones whose target port is
  // AND-convergent, so single-edge and OR inputs stay unbadged.
  const nodesById = new Map(nodes.map((node) => [node.nodeId, node]));
  const targetCounts = new Map<string, number>();
  for (const edge of edges) {
    const targetKey = `${edge.targetNodeId} ${edge.targetPort}`;
    targetCounts.set(targetKey, (targetCounts.get(targetKey) ?? 0) + 1);
  }
  const badgeEdgeKeys = new Set<string>();
  for (const edge of edges) {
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
      a.data.issues === b.data.issues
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

// The config a freshly placed node starts with: every input whose type leaves
// surfacing to the author starts surfaced, so a new node needs no authoring
// before its values reach the config surface. A type that surfaces itself, never
// surfaces, or is graph-only contributes nothing, so a node with no
// author-decided input starts with no config at all. Returns null in that case.
export function initialSurfacingOf(descriptor: NodeDescriptorDto | null): NodeConfig | null {
  if (!descriptor) return null;

  const surfacedInputs = descriptor.inputPorts
    .filter(
      (port) =>
        port.typeDefinition != null &&
        !port.typeDefinition.supportsPool &&
        port.typeDefinition.supportsEmbedded &&
        !port.typeDefinition.isGraphOnly,
    )
    .map((port) => port.name);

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
