import type { Edge, Node } from "@xyflow/react";
import type {
  GraphEdge,
  GraphNode,
  NodeConfig,
  NodeDescriptorDto,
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
  [key: string]: unknown; // RF requires an index signature
}

// Spondere graph -> React Flow. Nodes carry position from the graph; edges map
// ports to RF handles so React Flow can route and validate connections.
// selectedNodeId drives RF selection styling from the viewport, so programmatic
// selection (context menu, inspector) stays consistent with canvas clicks.
export function toReactFlow(
  nodes: GraphNode[],
  edges: GraphEdge[],
  descriptors: Map<string, NodeDescriptorDto>,
  selectedNodeId?: string | null,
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

// React Flow nodes -> Spondere graph nodes. Used to sync the RF visual layer
// back to the edit store (position on drag stop). Reads nodeType/config from
// the data payload and position from the RF node.
export function toSpondereNodes(rfNodes: Node<SpondereNodeData>[]): GraphNode[] {
  return rfNodes.map((rfNode) => ({
    nodeId: rfNode.id,
    nodeType: rfNode.data.nodeType,
    displayName: rfNode.data.displayName ?? null,
    x: rfNode.position.x,
    y: rfNode.position.y,
    config: rfNode.data.config,
  }));
}

// Stable edge identity: one string per connection, used as the RF edge id and
// as the edit store's edge key.
export function edgeKey(edge: GraphEdge): string {
  return `${edge.sourceNodeId}.${edge.sourcePort}->${edge.targetNodeId}.${edge.targetPort}`;
}

// Drag-time connection validation (D-GE-013, name-based). The source port must
// be an output on the source descriptor, the target port an input on the target
// descriptor, and the two type names must match. Type variables (D-GE-033) are
// not resolved here - that is validation's job (step 11).
export function canConnect(
  source: NodeDescriptorDto,
  sourcePortName: string,
  target: NodeDescriptorDto,
  targetPortName: string,
): boolean {
  const sourcePort = source.outputPorts.find((p) => p.name === sourcePortName);
  const targetPort = target.inputPorts.find((p) => p.name === targetPortName);

  if (!sourcePort || !targetPort) return false;

  return sourcePort.typeName === targetPort.typeName;
}

// A new node's identity, generated at creation and immutable thereafter
// (D-GE-028). Config keys (`<node-id>.<input-name>`) survive future renames.
export function generateNodeId(): string {
  return crypto.randomUUID();
}
