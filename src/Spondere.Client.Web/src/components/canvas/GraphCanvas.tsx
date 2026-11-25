import { useCallback, useEffect, useId, useMemo, useRef, type DragEvent } from "react";
import {
  Background,
  Controls,
  MiniMap,
  ReactFlow,
  ReactFlowProvider,
  useEdgesState,
  useNodesState,
  useReactFlow,
  type Connection,
  type Edge,
  type EdgeTypes,
  type Node,
  type NodeTypes,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import type { ArchetypeGraph, EdgeWaypoint, GraphEdge, GraphNode } from "../../types/graph";
import type { NodeDescriptorDto, ValidationIssueDto } from "../../types/editor";
import type { EdgeView, SpondereNodeData } from "../../lib/graphTranslate";
import {
  canConnect,
  edgeKey,
  groupIssuesByNode,
  initialSurfacingOf,
  newEdge,
  reconcileNodes,
  toReactFlow,
} from "../../lib/graphTranslate";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { useEditorStore } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { editorHistory } from "../../lib/editorHistory";
import { SpondereNode } from "./SpondereNode";
import { EdgeWithWaypoints } from "./EdgeWithWaypoints";

const nodeTypes: NodeTypes = { spondere: SpondereNode };
const edgeTypes: EdgeTypes = { spondere: EdgeWithWaypoints };

const EMPTY_NODES: GraphNode[] = [];
const EMPTY_EDGES: GraphEdge[] = [];
const EMPTY_ISSUES: ValidationIssueDto[] = [];
const EMPTY_KEYS: string[] = [];

// Edit mode: the canvas reads from and writes to the edit store (single writer),
// keyed by editorKey. draggedNodeType is the type the palette last
// reported as in flight, used by the drop target.
export interface GraphCanvasEditProps {
  editorKey: string;
  draggedNodeType?: string | null;
  selectedNodeId?: string | null;
  onNodeSelect?: (nodeId: string | null) => void;
  onNodeContextMenu?: (nodeId: string, x: number, y: number) => void;
  readOnly?: false;
}

// Read-only mode: the canvas renders a graph passed in (the live canvas reads
// the archetype's graph). No store, no editing.
export interface GraphCanvasReadOnlyProps {
  graph: ArchetypeGraph;
  readOnly: true;
}

export type GraphCanvasProps = GraphCanvasEditProps | GraphCanvasReadOnlyProps;

// The one canvas component. Both modes share rendering, port
// descriptors, and the React Flow surface; they differ only in their data source
// and whether interactions write back. React Flow's internal state is a
// projection of the source, not a second source of truth.
//
// Wrapped in ReactFlowProvider so the drop target can convert screen coordinates
// to flow coordinates (useReactFlow requires a provider above it).
export function GraphCanvas(props: GraphCanvasProps) {
  return (
    <ReactFlowProvider>
      <GraphCanvasInner {...props} />
    </ReactFlowProvider>
  );
}

function GraphCanvasInner(props: GraphCanvasProps) {
  const readOnly = props.readOnly === true;
  const editorKey = props.readOnly === true ? undefined : props.editorKey;
  const draggedNodeType = props.readOnly === true ? null : (props.draggedNodeType ?? null);
  const selectedNodeId = props.readOnly === true ? null : (props.selectedNodeId ?? null);
  const onNodeSelect = props.readOnly === true ? undefined : props.onNodeSelect;
  const onNodeContextMenu = props.readOnly === true ? undefined : props.onNodeContextMenu;

  // React Flow derives its SVG defs ids (background pattern, edge markers) from
  // this id, defaulting to "1". Two canvases without distinct ids both emit
  // "pattern-1"; url(#pattern-1) then always resolves to the first in document
  // order, so the second canvas loses its grid when the first is hidden. A
  // stable per-instance id keeps each canvas's defs distinct. Colons (from
  // useId) are stripped - they are valid HTML but not valid in an SVG id.
  const canvasId = `rf-${useId().replace(/:/g, "")}`;

  const { data: descriptors, isPending: descriptorsPending } = useNodeDescriptors();
  const { screenToFlowPosition } = useReactFlow();

  const descriptorMap = useMemo(() => {
    const map = new Map<string, NodeDescriptorDto>();
    for (const descriptor of descriptors ?? []) map.set(descriptor.nodeType, descriptor);
    return map;
  }, [descriptors]);

  // Descriptors resolve asynchronously. A node mounts with its port handles only
  // once its descriptor is known; rendering before that mounts handle-less
  // nodes, and an edge whose endpoints have no handles fails to attach (React
  // Flow needs the handle DOM to route the edge). Hold the canvas until the
  // descriptor query settles, so nodes and edges render together. On an error
  // the query is no longer pending, so the canvas still renders (handle-less).
  const descriptorsReady = !descriptorsPending;

  // Source of truth: the edit store (edit mode) or the passed graph (read-only).
  const editorDocument = useEditorStore((s) =>
    props.readOnly === true ? undefined : s.editors[props.editorKey],
  );

  const sourceNodes =
    props.readOnly === true ? props.graph.nodes : (editorDocument?.nodes ?? EMPTY_NODES);
  const sourceEdges =
    props.readOnly === true ? props.graph.edges : (editorDocument?.edges ?? EMPTY_EDGES);

  // In edit mode the document is seeded from the fetched archetype after mount.
  // Mounting the canvas before it exists makes React Flow fit to an empty graph
  // (fitView runs once, on init), so the real nodes can land off-screen. Hold
  // the canvas until both the document and the descriptors are ready.
  const documentReady = props.readOnly === true || editorDocument !== undefined;

  // Validation issues for this editor, grouped by node, for the canvas markers
  // (read-only mode has no editor, so no issues).
  const issues = useValidationStore((s) =>
    props.readOnly === true ? EMPTY_ISSUES : (s.issues[props.editorKey] ?? EMPTY_ISSUES),
  );
  const issuesByNodeId = useMemo(() => groupIssuesByNode(issues), [issues]);

  // The edges that close a loop, as the last validation pass named them. Read-only
  // surfaces have no editor and so no pass, which leaves their edges unmarked.
  const backEdgeKeys = useValidationStore((s) =>
    props.readOnly === true ? EMPTY_KEYS : (s.backEdgeKeys[props.editorKey] ?? EMPTY_KEYS),
  );
  const backEdgeKeySet = useMemo(() => new Set(backEdgeKeys), [backEdgeKeys]);

  // The route writer an edge calls. One transaction per route edit, so a bend is
  // one undo unit.
  const writeEdgeRoute = useCallback(
    (edgeId: string, waypoints: EdgeWaypoint[]) => {
      if (!editorKey) return;
      editorHistory.beginTransaction(editorKey);
      editorHistory.setEdgeWaypoints(editorKey, edgeId, waypoints);
      editorHistory.commitTransaction(editorKey);
    },
    [editorKey],
  );

  const writeEdgeOrder = useCallback(
    (edgeId: string, order: number | null) => {
      if (!editorKey) return;
      editorHistory.beginTransaction(editorKey);
      editorHistory.setEdgeOrder(editorKey, edgeId, order);
      editorHistory.commitTransaction(editorKey);
    },
    [editorKey],
  );

  const edgeView = useMemo<EdgeView>(
    () => ({
      editable: !readOnly,
      backEdgeKeys: backEdgeKeySet,
      onRouteChange: readOnly ? null : writeEdgeRoute,
      onOrderChange: readOnly ? null : writeEdgeOrder,
    }),
    [readOnly, backEdgeKeySet, writeEdgeRoute, writeEdgeOrder],
  );

  // Visual layer. React Flow renders these; during a drag they lead so the node
  // follows the cursor smoothly. The store is synced on drag stop.
  const [rfNodes, setRfNodes, onNodesChange] = useNodesState<Node<SpondereNodeData>>([]);
  const [rfEdges, setRfEdges, onEdgesChange] = useEdgesState<Edge>([]);
  const draggingRef = useRef(false);

  // Source -> React Flow. Re-derive whenever the source changes for reasons
  // other than a drag (add/remove/connect). Skipped mid-drag so the local
  // visual state is not overwritten by the store's pre-drag position.
  //
  // Reconciled, not replaced: React Flow keeps a node's measured size on the
  // node object and only preserves its internals while that object is the same
  // reference. Handing it a fresh list every derive would drop every
  // measurement, and an unmeasured node renders hidden - the whole canvas
  // blanks until something resizes it. reconcileNodes reuses the previous
  // object where the content did not change.
  useEffect(() => {
    if (draggingRef.current) return;
    const { rfNodes: nextNodes, rfEdges: nextEdges } = toReactFlow(
      sourceNodes,
      sourceEdges,
      descriptorMap,
      selectedNodeId,
      issuesByNodeId,
      edgeView,
    );
    setRfNodes((previous) => reconcileNodes(previous, nextNodes));
    setRfEdges(nextEdges);
  }, [
    sourceNodes,
    sourceEdges,
    descriptorMap,
    selectedNodeId,
    issuesByNodeId,
    edgeView,
    setRfNodes,
    setRfEdges,
  ]);

  const onNodeDragStart = useCallback(() => {
    draggingRef.current = true;
    if (editorKey) editorHistory.beginTransaction(editorKey);
  }, [editorKey]);

  // Drag stop is the only place position is written to the store - one write per
  // node per gesture, not one per frame. React Flow passes every dragged node
  // (a multi-selection moves as a group), so all of them are synced; syncing
  // only the grabbed node would let the rest snap back when the store re-derives.
  const onNodeDragStop = useCallback(
    (_event: unknown, _node: Node<SpondereNodeData>, nodes: Node<SpondereNodeData>[]) => {
      draggingRef.current = false;
      if (!editorKey) return;
      for (const dragged of nodes) {
        editorHistory.moveNode(editorKey, dragged.id, dragged.position.x, dragged.position.y);
      }
      editorHistory.commitTransaction(editorKey);
    },
    [editorKey],
  );

  // Validate the connection at drag time (name-based), then commit.
  // A second edge into a non-convergent input replaces the existing one (the
  // store does the swap atomically).
  const onConnect = useCallback(
    (connection: Connection) => {
      if (!editorKey) return;

      const { source, target, sourceHandle, targetHandle } = connection;
      if (!source || !target || !sourceHandle || !targetHandle) return;
      if (source === target) return; // no self-connection

      const sourceNode = sourceNodes.find((n) => n.nodeId === source);
      const targetNode = sourceNodes.find((n) => n.nodeId === target);
      if (!sourceNode || !targetNode) return;

      const sourceDescriptor = descriptorMap.get(sourceNode.nodeType);
      const targetDescriptor = descriptorMap.get(targetNode.nodeType);
      if (!sourceDescriptor || !targetDescriptor) return;

      if (!canConnect(sourceDescriptor, sourceHandle, targetDescriptor, targetHandle)) return;

      const targetPort = targetDescriptor.inputPorts.find((p) => p.name === targetHandle);
      const existing = sourceEdges.find(
        (e) => e.targetNodeId === target && e.targetPort === targetHandle,
      );
      const replaceEdgeKey =
        targetPort?.convergence === "And" && existing ? edgeKey(existing) : undefined;

      editorHistory.connectPorts(
        editorKey,
        newEdge(source, sourceHandle, target, targetHandle),
        replaceEdgeKey,
      );
    },
    [editorKey, sourceNodes, sourceEdges, descriptorMap],
  );

  const onNodesDelete = useCallback(
    (deleted: Node<SpondereNodeData>[]) => {
      if (!editorKey) return;
      for (const node of deleted) editorHistory.removeNode(editorKey, node.id);
    },
    [editorKey],
  );

  const onEdgesDelete = useCallback(
    (deleted: Edge[]) => {
      if (!editorKey) return;
      for (const edge of deleted) editorHistory.disconnectPorts(editorKey, edge.id);
    },
    [editorKey],
  );

  // Drop from the palette: create a node at the cursor. The payload rides the
  // palette's own MIME type; the reported draggedNodeType is a fallback.
  const onDragOver = useCallback((event: DragEvent) => {
    event.preventDefault();
    event.dataTransfer.dropEffect = "move";
  }, []);

  const onDrop = useCallback(
    (event: DragEvent) => {
      event.preventDefault();
      if (!editorKey) return;

      const nodeType =
        event.dataTransfer.getData("application/spondere") || draggedNodeType;
      if (!nodeType) return;

      const position = screenToFlowPosition({ x: event.clientX, y: event.clientY });
      editorHistory.beginTransaction(editorKey);
      const nodeId = editorHistory.addNode(editorKey, nodeType, position.x, position.y);
      const initialConfig = initialSurfacingOf(descriptorMap.get(nodeType) ?? null);
      if (initialConfig) {
        editorHistory.updateNodeConfig(editorKey, nodeId, initialConfig);
      }
      editorHistory.commitTransaction(editorKey);
    },
    [editorKey, draggedNodeType, screenToFlowPosition, descriptorMap],
  );

  if (!descriptorsReady || !documentReady) {
    return <div className="graph-canvas" />;
  }

  return (
    <div className="graph-canvas">
      <ReactFlow
        id={canvasId}
        nodes={rfNodes}
        edges={rfEdges}
        nodeTypes={nodeTypes}
        edgeTypes={edgeTypes}
        onNodesChange={onNodesChange}
        onEdgesChange={onEdgesChange}
        onConnect={onConnect}
        onNodeClick={readOnly ? undefined : (_event, node) => onNodeSelect?.(node.id)}
        onPaneClick={readOnly ? undefined : () => onNodeSelect?.(null)}
        onNodeContextMenu={
          readOnly
            ? undefined
            : (event, node) => {
                event.preventDefault();
                onNodeContextMenu?.(node.id, event.clientX, event.clientY);
              }
        }
        onNodeDragStart={onNodeDragStart}
        onNodeDragStop={onNodeDragStop}
        onNodesDelete={onNodesDelete}
        onEdgesDelete={onEdgesDelete}
        onDragOver={readOnly ? undefined : onDragOver}
        onDrop={readOnly ? undefined : onDrop}
        nodesDraggable={!readOnly}
        nodesConnectable={!readOnly}
        deleteKeyCode={readOnly ? null : ["Delete", "Backspace"]}
        // Pan on middle/right button drag; left drag draws a marquee. React Flow
        // reads a panOnDrag array as the set of mouse buttons that pan (1 =
        // middle, 2 = right), and enables selectionOnDrag only when panOnDrag is
        // not `true`.
        panOnDrag={[1, 2]}
        selectionOnDrag
        proOptions={{ hideAttribution: true }}
        fitView
      >
        <Background />
        <Controls showInteractive={false} />
        <MiniMap />
      </ReactFlow>
    </div>
  );
}
