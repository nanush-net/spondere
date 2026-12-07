// The graph model: the topology an archetype carries.

export interface ArchetypeGraph {
  nodes: GraphNode[];
  edges: GraphEdge[];
  graphHash: string;
  // The variables the graph declares. A variable node references one by id, so
  // the name has one owner and a rename leaves every reference intact.
  variables: VariableDeclaration[];
}

export interface VariableDeclaration {
  variableId: string;
  name: string;
  typeName: string; // the graph type the variable holds, e.g. "StringValue"
  // The text a reader finds before the first write. Serialized in the type's
  // own encoding ("true"/"false" for BoolFlag, a decimal string for IntValue).
  defaultValue: string;
}

export interface GraphNode {
  nodeId: string;
  nodeType: string;
  displayName: string | null; // null = use nodeType as label
  x: number;
  y: number;
  config: NodeConfig | null;
}

export interface NodeConfig {
  surfacedInputs: string[];
  values: Record<string, unknown>;
}

export interface GraphEdge {
  sourceNodeId: string;
  sourcePort: string;
  targetNodeId: string;
  targetPort: string;
  // The order the input buffer delivers this edge in, for an AND-convergent
  // input port. Null when unset.
  order: number | null;
  // Points the edge is routed through on the canvas, in order. Presentation
  // only - empty means the edge is drawn straight from its ports.
  waypoints: EdgeWaypoint[];
}

export interface EdgeWaypoint {
  x: number;
  y: number;
}
