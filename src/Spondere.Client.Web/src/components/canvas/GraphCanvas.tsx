import { useCallback, useEffect, useId, useMemo, useRef, useState, type DragEvent, type MouseEvent as ReactMouseEvent } from "react";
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
  type NodeTypes,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import type { ArchetypeGraph, EdgeWaypoint, GraphEdge, GraphNode, WaypointRef } from "../../types/graph";
import type { ArchetypeNote } from "../../types/entities";
import type { NodeDescriptorDto, ValidationIssueDto } from "../../types/editor";
import type { CanvasNode, EdgeView } from "../../lib/graphTranslate";
import {
  canConnect,
  edgeKey,
  groupIssuesByNode,
  initialSurfacingOf,
  isWaypointNode,
  newEdge,
  reconcileNodes,
  sameNodeArray,
  toReactFlow,
  waypointNodeId,
  WAYPOINT_NODE_OFFSET,
} from "../../lib/graphTranslate";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { useEditorStore } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { editorHistory } from "../../lib/editorHistory";
import { SpondereNode } from "./SpondereNode";
import { NoteNode } from "./NoteNode";
import { GhostNode } from "./GhostNode";
import { WaypointNode } from "./WaypointNode";
import { CanvasEditorContext } from "./CanvasEditorContext";
import { EdgeWithWaypoints } from "./EdgeWithWaypoints";

const nodeTypes: NodeTypes = {
  spondere: SpondereNode,
  note: NoteNode,
  ghost: GhostNode,
  waypoint: WaypointNode,
};
const edgeTypes: EdgeTypes = { spondere: EdgeWithWaypoints };

// Whether two derived edge lists are render-identical. Edge identity drives
// React Flow's re-sync, so the canvas keeps the previous array when nothing
// (geometry, order, edge data) actually changed.
function sameEdgeArray(previous: Edge[], next: Edge[]): boolean {
  if (previous.length !== next.length) return false;
  for (let i = 0; i < next.length; i += 1) {
    const a = previous[i];
    const b = next[i];
    if (
      a.id !== b.id ||
      a.source !== b.source ||
      a.target !== b.target ||
      a.sourceHandle !== b.sourceHandle ||
      a.targetHandle !== b.targetHandle ||
      a.selected !== b.selected
    ) {
      return false;
    }
    const aData = a.data as Record<string, unknown> | undefined;
    const bData = b.data as Record<string, unknown> | undefined;
    if (!aData !== !bData) return false;
    if (!aData || !bData) continue;
    const aWp = (aData.waypoints ?? []) as EdgeWaypoint[];
    const bWp = (bData.waypoints ?? []) as EdgeWaypoint[];
    if (
      aWp.length !== bWp.length ||
      aWp.some((w, i) => w.x !== bWp[i].x || w.y !== bWp[i].y)
    ) {
      return false;
    }
    if (
      aData.order !== bData.order ||
      aData.editable !== bData.editable ||
      aData.isBackEdge !== bData.isBackEdge ||
      aData.deadEdge !== bData.deadEdge ||
      aData.showOrderBadge !== bData.showOrderBadge ||
      aData.onRouteChange !== bData.onRouteChange ||
      aData.onOrderChange !== bData.onOrderChange
    ) {
      return false;
    }
  }
  return true;
}

const EMPTY_NODES: GraphNode[] = [];
const EMPTY_EDGES: GraphEdge[] = [];
const EMPTY_NOTES: ArchetypeNote[] = [];
const EMPTY_ISSUES: ValidationIssueDto[] = [];
const EMPTY_KEYS: string[] = [];

// What a pane right-click reports: screen coordinates for placing the context
// menu, flow coordinates for creating the note at the pointer.
export interface PaneContextMenuInfo {
  x: number;
  y: number;
  flowX: number;
  flowY: number;
}

// The canvas selection, owned by the viewport: which nodes, notes and
// waypoints are selected. The canvas renders from it and reports changes
// upward - there is no RF-internal selection state competing with it.
// Waypoint refs point at (edge, index); the canvas drops them on any route
// edit that would shift indices.
export interface CanvasSelection {
  nodeIds: string[];
  noteIds: string[];
  waypoints: WaypointRef[];
}

// Edit mode: the canvas reads from and writes to the edit store (single writer),
// keyed by editorKey. draggedNodeType is the type the palette last
// reported as in flight, used by the drop target. Notes render from the editor
// document; the selection prop drives the selection highlight.
export interface GraphCanvasEditProps {
  editorKey: string;
  draggedNodeType?: string | null;
  selection: CanvasSelection;
  onNodeContextMenu?: (nodeId: string, x: number, y: number) => void;
  onPaneContextMenu?: (info: PaneContextMenuInfo) => void;
  // Reports the current selection (marquee or clicks), split by kind, so the
  // viewport stays the source of truth. Note ids ride along with node ids;
  // the caller tells them apart by member type at paste time via the document.
  onSelectionChange: (selection: CanvasSelection) => void;
  // Right-click on the selection wrapper (the box a marquee selection draws
  // around the nodes). React Flow routes it here instead of onNodeContextMenu,
  // so the caller can open the selection menu at the pointer.
  onSelectionContextMenu?: (info: { x: number; y: number }) => void;
  readOnly?: false;
}

// Read-only mode: the canvas renders a graph passed in (the live canvas reads
// the archetype's graph). No store, no editing. Notes render read-only.
export interface GraphCanvasReadOnlyProps {
  graph: ArchetypeGraph;
  readOnly: true;
  notes?: ArchetypeNote[] | null;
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
  const selection = props.readOnly === true ? null : props.selection;
  const onNodeContextMenu = props.readOnly === true ? undefined : props.onNodeContextMenu;
  const onPaneContextMenu = props.readOnly === true ? undefined : props.onPaneContextMenu;
  const onSelectionContextMenu =
    props.readOnly === true ? undefined : props.onSelectionContextMenu;
  const onSelectionChange = props.readOnly === true ? undefined : props.onSelectionChange;

  // Stable handler identities for React Flow. Fresh closures each render make
  // RF re-subscribe its listeners, which feeds the echo loop the reconcile
  // bail-out in the derive effect is designed to avoid.
  // Maps a waypoint RF node id to its ref. Rebuilt whenever the edge list
  // changes; read by the selection handler, which must stay referentially
  // stable, through a ref.
  const waypointRefByIdRef = useRef(new Map<string, WaypointRef>());
  const handleRfSelectionChange = useCallback(
    ({ nodes }: { nodes: Array<{ id: string; type?: string | null }> }) => {
      const nodeIds: string[] = [];
      const noteIds: string[] = [];
      const waypoints: WaypointRef[] = [];
      for (const node of nodes) {
        if (node.type === "note") {
          noteIds.push(node.id);
        } else if (node.type === "waypoint") {
          const ref = waypointRefByIdRef.current.get(node.id);
          if (ref) waypoints.push(ref);
        } else {
          nodeIds.push(node.id);
        }
      }
      onSelectionChange?.({ nodeIds, noteIds, waypoints });
    },
    [onSelectionChange],
  );
  const handleRfSelectionContextMenu = useCallback(
    (event: ReactMouseEvent) => {
      event.preventDefault();
      onSelectionContextMenu?.({ x: event.clientX, y: event.clientY });
    },
    [onSelectionContextMenu],
  );
  const handlePaneClick = useCallback(
    () => onSelectionChange?.({ nodeIds: [], noteIds: [], waypoints: [] }),
    [onSelectionChange],
  );
  // Latest selection in a ref, so callbacks that must stay referentially
  // stable (and would otherwise force the edge view to re-derive) can read it
  // without depending on it.
  const selectionRef = useRef(selection);
  useEffect(() => {
    selectionRef.current = selection;
  });
  const selectionNodeIds = selection?.nodeIds;
  const selectionNoteIds = selection?.noteIds;
  const selectionWaypointIds = useMemo(
    () => new Set((selection?.waypoints ?? []).map((ref) => waypointNodeId(ref.edgeId, ref.index))),
    [selection?.waypoints],
  );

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
  const sourceNotes =
    props.readOnly === true
      ? (props.notes ?? EMPTY_NOTES)
      : (editorDocument?.notes ?? EMPTY_NOTES);

  // The live positions of the waypoints under an active drag, keyed by edge.
  // Non-null only mid-drag: the edge derive reads through this instead of the
  // store so the route follows the cursor, and it is cleared on drag stop once
  // the store holds the final positions.
  const [liveWaypoints, setLiveWaypoints] = useState<Map<string, EdgeWaypoint[]> | null>(null);

  // Drag-time lookups that must not re-subscribe RF listeners on every render.
  const sourceEdgesRef = useRef(sourceEdges);
  useEffect(() => {
    sourceEdgesRef.current = sourceEdges;
    const byId = new Map<string, WaypointRef>();
    for (const edge of sourceEdges) {
      const key = edgeKey(edge);
      edge.waypoints.forEach((_, index) => {
        byId.set(waypointNodeId(key, index), { edgeId: key, index });
      });
    }
    waypointRefByIdRef.current = byId;
  }, [sourceEdges]);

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

  // Drops the waypoint refs for edges whose routes changed shape. Refs hold
  // list positions, so any insert/remove invalidates them; moves (same indices)
  // keep them. Used after a route edit from the canvas UI.
  const clearWaypointRefsForEdges = useCallback(
    (edgeIds: ReadonlySet<string>) => {
      const current = selectionRef.current;
      if (!current || current.waypoints.length === 0) return;
      const kept = current.waypoints.filter((ref) => !edgeIds.has(ref.edgeId));
      if (kept.length === current.waypoints.length) return;
      onSelectionChange?.({ ...current, waypoints: kept });
    },
    [onSelectionChange],
  );

  // The route writer an edge calls. One transaction per route edit, so a bend is
  // one undo unit. A route edit inserts or removes a waypoint, so indices shift:
  // the waypoint refs for the edge are dropped from the selection.
  const writeEdgeRoute = useCallback(
    (edgeId: string, waypoints: EdgeWaypoint[]) => {
      if (!editorKey) return;
      editorHistory.beginTransaction(editorKey);
      editorHistory.setEdgeWaypoints(editorKey, edgeId, waypoints);
      editorHistory.commitTransaction(editorKey);
      clearWaypointRefsForEdges(new Set([edgeId]));
    },
    [editorKey, clearWaypointRefsForEdges],
  );

  // Removes waypoints (double-click on a dot, or Delete with waypoints
  // selected) as one undo unit, then drops the refs for the affected edges,
  // whose indices shifted.
  const removeWaypoints = useCallback(
    (refs: WaypointRef[]) => {
      if (!editorKey || refs.length === 0) return;
      editorHistory.removeEdgeWaypoints(editorKey, refs);
      clearWaypointRefsForEdges(new Set(refs.map((ref) => ref.edgeId)));
    },
    [editorKey, clearWaypointRefsForEdges],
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
      onWaypointRemove: readOnly
        ? null
        : (edgeId, index) => removeWaypoints([{ edgeId, index }]),
    }),
    [readOnly, backEdgeKeySet, writeEdgeRoute, writeEdgeOrder, removeWaypoints],
  );

  // Visual layer. React Flow renders these; during a drag they lead so the node
  // follows the cursor smoothly. The store is synced on drag stop.
  const [rfNodes, setRfNodes, onNodesChange] = useNodesState<CanvasNode>([]);
  const [rfEdges, setRfEdges, onEdgesChange] = useEdgesState<Edge>([]);
  const draggingRef = useRef(false);

  // Source -> React Flow. Node/note objects are reconciled, not replaced: React
  // Flow keeps a node's measured size on the object and only preserves its
  // internals while that object is the same reference, so a fresh list every
  // derive would drop every measurement and blank the canvas. reconcileNodes
  // reuses the previous object where the content did not change. Waypoint
  // positions are the exception - during a drag they come from liveWaypoints
  // (RF owns the drag), while the store is only written on drag stop.
  const derived = useMemo(() => {
    const effectiveEdges = liveWaypoints
      ? sourceEdges.map((edge) => {
          const live = liveWaypoints.get(edgeKey(edge));
          return live ? { ...edge, waypoints: live } : edge;
        })
      : sourceEdges;
    const selectionSets = selectionNodeIds
      ? {
          nodeIds: new Set(selectionNodeIds),
          noteIds: new Set(selectionNoteIds ?? []),
          waypointNodeIds: selectionWaypointIds,
        }
      : undefined;
    return toReactFlow(
      sourceNodes,
      effectiveEdges,
      descriptorMap,
      selectionSets,
      issuesByNodeId,
      edgeView,
      sourceNotes,
    );
  }, [
    sourceNodes,
    sourceEdges,
    liveWaypoints,
    descriptorMap,
    selectionNodeIds,
    selectionNoteIds,
    selectionWaypointIds,
    issuesByNodeId,
    edgeView,
    sourceNotes,
  ]);

  // Node reconciliation is skipped mid-drag so React Flow keeps leading the
  // nodes; edges always re-derive so the path tracks dragged waypoints. The
  // arrays are re-created only when their content changed, so an unchanged
  // derive is a no-op for RF's store.
  useEffect(() => {
    if (!draggingRef.current) {
      setRfNodes((previous) => {
        const reconciled = reconcileNodes(previous, derived.rfNodes);
        return sameNodeArray(previous, reconciled) ? previous : reconciled;
      });
    }
    setRfEdges((previous) =>
      sameEdgeArray(previous, derived.rfEdges) ? previous : derived.rfEdges,
    );
  }, [derived, setRfNodes, setRfEdges]);

  const onNodeDragStart = useCallback(() => {
    draggingRef.current = true;
    if (editorKey) editorHistory.beginTransaction(editorKey);
  }, [editorKey]);

  // Each frame of a drag that involves waypoints: mirror the dragged waypoint
  // nodes' positions into liveWaypoints so the derived edge paths follow the
  // cursor. Positions are the node origin (top-left); the waypoint is the
  // node's center, so shift by half the dot size.
  const onNodeDrag = useCallback((_event: unknown, _node: CanvasNode, draggedNodes: CanvasNode[]) => {
    const moved = new Map<string, EdgeWaypoint[]>();
    for (const dragged of draggedNodes) {
      if (!isWaypointNode(dragged)) continue;
      const data = dragged.data;
      let list = moved.get(data.edgeId);
      if (!list) {
        const edge = sourceEdgesRef.current.find((e) => edgeKey(e) === data.edgeId);
        if (!edge) continue;
        list = edge.waypoints.map((waypoint) => ({ ...waypoint }));
        moved.set(data.edgeId, list);
      }
      list[data.index] = {
        x: dragged.position.x + WAYPOINT_NODE_OFFSET,
        y: dragged.position.y + WAYPOINT_NODE_OFFSET,
      };
    }
    if (moved.size > 0) setLiveWaypoints(moved);
  }, []);

  // Drag stop is the only place position is written to the store - one write per
  // node per gesture, not one per frame. React Flow passes every dragged node
  // (a multi-selection moves as a group), so all of them are synced; syncing
  // only the grabbed node would let the rest snap back when the store re-derives.
  // Notes route to the note mutations; waypoints group per edge into a single
  // route write each; a mixed selection moves everything.
  const onNodeDragStop = useCallback(
    (_event: unknown, _node: CanvasNode, nodes: CanvasNode[]) => {
      draggingRef.current = false;
      if (!editorKey) {
        setLiveWaypoints(null);
        return;
      }
      const waypointDrops = new Map<string, Map<number, EdgeWaypoint>>();
      for (const dragged of nodes) {
        if (dragged.type === "note") {
          editorHistory.moveNote(editorKey, dragged.id, dragged.position.x, dragged.position.y);
        } else if (isWaypointNode(dragged)) {
          const data = dragged.data;
          let perEdge = waypointDrops.get(data.edgeId);
          if (!perEdge) {
            perEdge = new Map();
            waypointDrops.set(data.edgeId, perEdge);
          }
          perEdge.set(data.index, {
            x: dragged.position.x + WAYPOINT_NODE_OFFSET,
            y: dragged.position.y + WAYPOINT_NODE_OFFSET,
          });
        } else {
          editorHistory.moveNode(editorKey, dragged.id, dragged.position.x, dragged.position.y);
        }
      }
      for (const [edgeId, drops] of waypointDrops) {
        const edge = sourceEdgesRef.current.find((e) => edgeKey(e) === edgeId);
        if (!edge) continue;
        const next = edge.waypoints.map((waypoint, index) => drops.get(index) ?? waypoint);
        editorHistory.setEdgeWaypoints(editorKey, edgeId, next);
      }
      editorHistory.commitTransaction(editorKey);
      setLiveWaypoints(null);
    },
    [editorKey],
  );

  // Validate the connection at drag time (name-based), then commit.
  // All input ports accept multiple edges; convergence (And/Or) determines how
  // the runtime waits for them.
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

      editorHistory.connectPorts(
        editorKey,
        newEdge(source, sourceHandle, target, targetHandle),
      );
    },
    [editorKey, sourceNodes, descriptorMap],
  );

  // Delete applies to graph nodes, notes and waypoints, as one undo unit.
  // The deleted ids are also dropped from the selection so it never points at
  // what no longer exists. Waypoint indices shift when waypoints are removed,
  // so every ref into an affected edge is dropped, not only the deleted ones.
  const onNodesDelete = useCallback(
    (deleted: CanvasNode[]) => {
      if (!editorKey) return;
      const noteIds = deleted.filter((d) => d.type === "note").map((d) => d.id);
      const waypointRefs = deleted.filter(isWaypointNode).map((d) => ({
        edgeId: d.data.edgeId,
        index: d.data.index,
      }));
      const nodeIds = deleted
        .filter((d) => d.type !== "note" && !isWaypointNode(d))
        .map((d) => d.id);
      editorHistory.beginTransaction(editorKey);
      if (nodeIds.length > 0 || noteIds.length > 0) {
        editorHistory.removeSelection(editorKey, nodeIds, noteIds);
      }
      if (waypointRefs.length > 0) {
        editorHistory.removeEdgeWaypoints(editorKey, waypointRefs);
      }
      editorHistory.commitTransaction(editorKey);
      if (selection) {
        const affected = new Set(waypointRefs.map((ref) => ref.edgeId));
        const deletedNodeIds = new Set(nodeIds);
        const deletedNoteIds = new Set(noteIds);
        onSelectionChange?.({
          nodeIds: selection.nodeIds.filter((id) => !deletedNodeIds.has(id)),
          noteIds: selection.noteIds.filter((id) => !deletedNoteIds.has(id)),
          waypoints: selection.waypoints.filter((ref) => !affected.has(ref.edgeId)),
        });
      }
    },
    [editorKey, selection, onSelectionChange],
  );

  const onEdgesDelete = useCallback(
    (deleted: Edge[]) => {
      if (!editorKey) return;
      for (const edge of deleted) editorHistory.disconnectPorts(editorKey, edge.id);
      if (selection && deleted.length > 0) {
        const affected = new Set(deleted.map((edge) => edge.id));
        if (selection.waypoints.some((ref) => affected.has(ref.edgeId))) {
          onSelectionChange?.({
            ...selection,
            waypoints: selection.waypoints.filter((ref) => !affected.has(ref.edgeId)),
          });
        }
      }
    },
    [editorKey, selection, onSelectionChange],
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

  // Right-click on empty canvas: report screen coordinates for the menu and
  // flow coordinates for where the note would land. Node right-clicks keep
  // their own menu; note right-clicks do nothing (notes have no menu yet).
  const onPaneContextMenuHandler = (event: ReactMouseEvent | MouseEvent) => {
    if (readOnly || !onPaneContextMenu) return;
    event.preventDefault();
    const flow = screenToFlowPosition({ x: event.clientX, y: event.clientY });
    onPaneContextMenu({ x: event.clientX, y: event.clientY, flowX: flow.x, flowY: flow.y });
  };

  return (
    <div className="graph-canvas">
      <CanvasEditorContext.Provider value={editorKey ?? null}>
      <ReactFlow
        id={canvasId}
        nodes={rfNodes}
        edges={rfEdges}
        nodeTypes={nodeTypes}
        edgeTypes={edgeTypes}
        onNodesChange={onNodesChange}
        onEdgesChange={onEdgesChange}
        onConnect={onConnect}
        onPaneClick={readOnly ? undefined : handlePaneClick}
        onPaneContextMenu={readOnly ? undefined : onPaneContextMenuHandler}
        onNodeContextMenu={
          readOnly
            ? undefined
            : (event, node) => {
                if (node.type === "note" || node.type === "waypoint") return;
                event.preventDefault();
                onNodeContextMenu?.(node.id, event.clientX, event.clientY);
              }
        }
        onSelectionContextMenu={
          onSelectionContextMenu ? handleRfSelectionContextMenu : undefined
        }
        multiSelectionKeyCode={["Control", "Meta"]}
        onSelectionChange={onSelectionChange ? handleRfSelectionChange : undefined}
        onNodeDragStart={onNodeDragStart}
        onNodeDrag={onNodeDrag}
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
        minZoom={0.1}
        proOptions={{ hideAttribution: true }}
        fitView
      >
        <Background />
        <Controls showInteractive={false} />
        {/* Waypoint dots are invisible in the overview: they are too small to
            read as landmarks and would just clutter it. The minimap fill is a
            mid-gray that stays legible against both themes (it cannot read a
            CSS variable, so it is not derived from the tokens). */}
        <MiniMap nodeColor={(node) => (node.type === "waypoint" ? "transparent" : "#8a8a85")} />
      </ReactFlow>
      </CanvasEditorContext.Provider>
    </div>
  );
}
