import type { Edge, Node } from "@xyflow/react";
import type {
  GraphEdge,
  GraphNode,
  NodeConfig,
  NodeDescriptorDto,
  ValidationIssueDto,
} from "../types/wire";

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

// Shared empty issue list. Every derive builds a fresh node payload, so a node
// with no issues must not get a fresh array here - it would read as a content
// change on every derive and defeat the identity reuse in reconcileNodes.
const NO_ISSUES: ValidationIssueDto[] = [];

// Spondere graph -> React Flow. Nodes carry position from the graph; edges map
// ports to RF handles so React Flow can route and validate connections.
// selectedNodeId drives RF selection styling from the viewport, so programmatic
// selection (context menu, inspector) stays consistent with canvas clicks.
export function toReactFlow(
  nodes: GraphNode[],
  edges: GraphEdge[],
  descriptors: Map<string, NodeDescriptorDto>,
  selectedNodeId?: string | null,
  issuesByNodeId?: Map<string, ValidationIssueDto[]>,
): { rfNodes: Node<SpondereNodeData>[]; rfEdges: Edge[] } {
  const rfNodes: Node<SpondereNodeData>[] = nodes.map((node) => ({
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
  }));

  const rfEdges: Edge[] = edges.map((edge) => ({
    id: edgeKey(edge),
    source: edge.sourceNodeId,
    sourceHandle: edge.sourcePort,
    target: edge.targetNodeId,
    targetHandle: edge.targetPort,
  }));

  return { rfNodes, rfEdges };
}

// Whether two derived nodes carry the same content. A node whose content did not
// change can keep its previous object, so React Flow's identity check keeps the
// internals it measured. Compared by value where the derive always builds a
// fresh value (position, data), by reference where the source is already stable
// (descriptor, config, issues).
function sameNodeContent(
  a: Node<SpondereNodeData>,
  b: Node<SpondereNodeData>,
): boolean {
  return (
    a.type === b.type &&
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

// Reconcile a freshly derived node list against the rendered one. React Flow
// stores each node's measured size on the node object itself and only keeps its
// internals when the object identity is unchanged; a wholesale replacement
// therefore drops every measurement, and a node without a measurement renders
// hidden (its edges cannot be positioned either). Reusing the previous object
// when the content is unchanged keeps the measurements, and carrying `measured`
// onto a changed node keeps the node visible until it is re-measured. Order
// follows the derived list; a node it no longer names drops out.
export function reconcileNodes(
  previous: Node<SpondereNodeData>[],
  derived: Node<SpondereNodeData>[],
): Node<SpondereNodeData>[] {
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
// as the edit store's edge key.
export function edgeKey(edge: GraphEdge): string {
  return `${edge.sourceNodeId}.${edge.sourcePort}->${edge.targetNodeId}.${edge.targetPort}`;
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
// before its values reach the config surface. A type that surfaces itself or
// never surfaces contributes nothing, so a node with no author-decided input
// starts with no config at all. Returns null in that case.
export function initialSurfacingOf(descriptor: NodeDescriptorDto | null): NodeConfig | null {
  if (!descriptor) return null;

  const surfacedInputs = descriptor.inputPorts
    .filter(
      (port) =>
        port.typeDefinition != null &&
        !port.typeDefinition.supportsPool &&
        port.typeDefinition.supportsEmbedded,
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
  if (issue.check.startsWith("edge")) return issue.key.split(".")[0];
  return issue.key;
}
