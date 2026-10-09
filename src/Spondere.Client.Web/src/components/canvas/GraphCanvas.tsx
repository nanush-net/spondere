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
  type Node,
  type NodeTypes,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import type { ArchetypeGraph, GraphEdge, GraphNode, NodeDescriptorDto } from "../../types/wire";
import type { SpondereNodeData } from "../../lib/graphTranslate";
import { canConnect, edgeKey, toReactFlow } from "../../lib/graphTranslate";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { useEditorStore } from "../../store/editorStore";
import { SpondereNode } from "./SpondereNode";

const nodeTypes: NodeTypes = { spondere: SpondereNode };

const EMPTY_NODES: GraphNode[] = [];
const EMPTY_EDGES: GraphEdge[] = [];

// Edit mode: the canvas reads from and writes to the edit store (single writer,
// D-UI-026), keyed by editorKey. draggedNodeType is the type the palette last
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
// the archetype's graph). No store, no editing. (D-UI-004, D-UI-015.)
export interface GraphCanvasReadOnlyProps {
  graph: ArchetypeGraph;
  readOnly: true;
}

export type GraphCanvasProps = GraphCanvasEditProps | GraphCanvasReadOnlyProps;

// The one canvas component (D-UI-004). Both modes share rendering, port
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

  const { data: descriptors } = useNodeDescriptors();
  const { screenToFlowPosition } = useReactFlow();

  const descriptorMap = useMemo(() => {
    const map = new Map<string, NodeDescriptorDto>();
    for (const descriptor of descriptors ?? []) map.set(descriptor.nodeType, descriptor);
    return map;
  }, [descriptors]);

  // Source of truth: the edit store (edit mode) or the passed graph (read-only).
  const editorDocument = useEditorStore((s) =>
    props.readOnly === true ? undefined : s.editors[props.editorKey],
  );

  const sourceNodes =
    props.readOnly === true ? props.graph.nodes : (editorDocument?.nodes ?? EMPTY_NODES);
  const sourceEdges =
    props.readOnly === true ? props.graph.edges : (editorDocument?.edges ?? EMPTY_EDGES);

  const moveNode = useEditorStore((s) => s.moveNode);
  const removeNode = useEditorStore((s) => s.removeNode);
  const addNode = useEditorStore((s) => s.addNode);
  const connectPorts = useEditorStore((s) => s.connectPorts);
  const disconnectPorts = useEditorStore((s) => s.disconnectPorts);

  // Visual layer. React Flow renders these; during a drag they lead so the node
  // follows the cursor smoothly. The store is synced on drag stop.
  const [rfNodes, setRfNodes, onNodesChange] = useNodesState<Node<SpondereNodeData>>([]);
  const [rfEdges, setRfEdges, onEdgesChange] = useEdgesState<Edge>([]);
  const draggingRef = useRef(false);

  // Source -> React Flow. Re-derive whenever the source changes for reasons
  // other than a drag (add/remove/connect). Skipped mid-drag so the local
  // visual state is not overwritten by the store's pre-drag position.
  useEffect(() => {
    if (draggingRef.current) return;
    const { rfNodes: nextNodes, rfEdges: nextEdges } = toReactFlow(
      sourceNodes,
      sourceEdges,
      descriptorMap,
      selectedNodeId,
    );
    setRfNodes(nextNodes);
    setRfEdges(nextEdges);
  }, [sourceNodes, sourceEdges, descriptorMap, selectedNodeId, setRfNodes, setRfEdges]);

  const onNodeDragStart = useCallback(() => {
    draggingRef.current = true;
  }, []);

  // Drag stop is the only place position is written to the store - one write per
  // node per gesture, not one per frame. React Flow passes every dragged node
  // (a multi-selection moves as a group), so all of them are synced; syncing
  // only the grabbed node would let the rest snap back when the store re-derives.
  const onNodeDragStop = useCallback(
    (_event: unknown, _node: Node<SpondereNodeData>, nodes: Node<SpondereNodeData>[]) => {
      draggingRef.current = false;
      if (!editorKey) return;
      for (const dragged of nodes) {
        moveNode(editorKey, dragged.id, dragged.position.x, dragged.position.y);
      }
    },
    [editorKey, moveNode],
  );

  // Validate the connection at drag time (name-based, D-GE-013), then commit.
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

      connectPorts(
        editorKey,
        {
          sourceNodeId: source,
          sourcePort: sourceHandle,
          targetNodeId: target,
          targetPort: targetHandle,
        },
        replaceEdgeKey,
      );
    },
    [editorKey, sourceNodes, sourceEdges, descriptorMap, connectPorts],
  );

  const onNodesDelete = useCallback(
    (deleted: Node<SpondereNodeData>[]) => {
      if (!editorKey) return;
      for (const node of deleted) removeNode(editorKey, node.id);
    },
    [editorKey, removeNode],
  );

  const onEdgesDelete = useCallback(
    (deleted: Edge[]) => {
      if (!editorKey) return;
      for (const edge of deleted) disconnectPorts(editorKey, edge.id);
    },
    [editorKey, disconnectPorts],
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
      addNode(editorKey, nodeType, position.x, position.y);
    },
    [editorKey, draggedNodeType, screenToFlowPosition, addNode],
  );

  return (
    <div className="graph-canvas">
      <ReactFlow
        id={canvasId}
        nodes={rfNodes}
        edges={rfEdges}
        nodeTypes={nodeTypes}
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
