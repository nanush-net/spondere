import { useEffect } from "react";
import { useEditorStore } from "../store/editorStore";
import { useHistoryStore, type UndoUnit } from "../store/historyStore";
import { edgeKey } from "./graphTranslate";
import type { ClipboardPayload, PasteResult } from "./editorClipboard";
import type { RemovedNode } from "../store/editorStore";
import type { EdgeWaypoint, GraphEdge, NodeConfig, WaypointRef } from "../types/graph";

// The bridge between the document model and the undo stack: every tracked
// mutation runs through here, which calls the editorStore mutation and records
// its inverse into historyStore. Views call these instead of editorStore
// directly when undo should track. The document model stays ignorant
// of undo; this module is the only place that knows both.
//
// Gesture transactions: while one is open, every mutation's inverse is held
// and folded into a single unit on commit. Undo replays the inverses in
// reverse order, so one gesture (a group drag, a mixed delete) is one step.

const openTransactions = new Set<string>();
const pendingUnits: Record<string, UndoUnit[]> = {};

function record(editorKey: string, unit: UndoUnit): void {
  if (openTransactions.has(editorKey)) {
    (pendingUnits[editorKey] ??= []).push(unit);
    return;
  }
  useHistoryStore.getState().pushUnit(editorKey, unit);
}

function doc(editorKey: string) {
  return useEditorStore.getState().editors[editorKey];
}

export const editorHistory = {
  addNode(editorKey: string, nodeType: string, x: number, y: number): string {
    const nodeId = useEditorStore.getState().addNode(editorKey, nodeType, x, y);
    const node = doc(editorKey)?.nodes.find((n) => n.nodeId === nodeId);
    if (node) {
      record(editorKey, {
        undo: () => useEditorStore.getState().removeNode(editorKey, nodeId),
        redo: () => useEditorStore.getState().addNodeWithId(editorKey, node),
      });
    }
    return nodeId;
  },

  // Remove a mixed selection (nodes and notes) as ONE undo unit. The store
  // captures what each node removal takes with it (incident edges, bindings,
  // the entry pointer) and hands it back; undo replays every capture plus the
  // notes, so multi-selecting and deleting is a single Ctrl+Z.
  removeSelection(editorKey: string, nodeIds: string[], noteIds: string[]): void {
    const current = doc(editorKey);
    const notes = noteIds
      .map((id) => current?.notes.find((n) => n.id === id))
      .filter((n): n is NonNullable<typeof n> => n !== undefined);

    const captures: RemovedNode[] = [];
    for (const nodeId of nodeIds) {
      const captured = useEditorStore.getState().removeNode(editorKey, nodeId);
      if (captured) captures.push(captured);
    }
    for (const note of notes) useEditorStore.getState().removeNote(editorKey, note.id);
    if (captures.length === 0 && notes.length === 0) return;

    record(editorKey, {
      undo: () => {
        const store = useEditorStore.getState();
        for (const note of notes) store.addNoteWithId(editorKey, note);
        for (const c of captures) store.addNodeWithId(editorKey, c.node);
        for (const c of captures) {
          for (const edge of c.edges) store.connectPorts(editorKey, edge);
        }
        for (const c of captures) {
          for (const binding of c.bindings) {
            store.setControlBinding(editorKey, binding.controlId, binding.triggerNodeId);
          }
        }
        const entryNodeId = captures.map((c) => c.entryNodeId).find((id) => id !== null);
        if (entryNodeId) store.setEntryNodeId(editorKey, entryNodeId);
      },
      redo: () => {
        const store = useEditorStore.getState();
        for (const note of notes) store.removeNote(editorKey, note.id);
        for (const c of captures) store.removeNode(editorKey, c.node.nodeId);
      },
    });
  },

  moveNode(editorKey: string, nodeId: string, x: number, y: number): void {
    const node = doc(editorKey)?.nodes.find((n) => n.nodeId === nodeId);
    if (!node) return;

    const oldX = node.x;
    const oldY = node.y;
    useEditorStore.getState().moveNode(editorKey, nodeId, x, y);

    record(editorKey, {
      undo: () => useEditorStore.getState().moveNode(editorKey, nodeId, oldX, oldY),
      redo: () => useEditorStore.getState().moveNode(editorKey, nodeId, x, y),
    });
  },

  // A second edge into a non-convergent input replaces the old one - undo drops
  // the new edge and restores the replaced one.
  connectPorts(editorKey: string, edge: GraphEdge, replaceEdgeKey?: string): void {
    const replaced = replaceEdgeKey
      ? doc(editorKey)?.edges.find((e) => edgeKey(e) === replaceEdgeKey)
      : undefined;

    useEditorStore.getState().connectPorts(editorKey, edge, replaceEdgeKey);

    const newKey = edgeKey(edge);
    record(editorKey, {
      undo: () => {
        const store = useEditorStore.getState();
        store.disconnectPorts(editorKey, newKey);
        if (replaced) store.connectPorts(editorKey, replaced);
      },
      redo: () => useEditorStore.getState().connectPorts(editorKey, edge, replaceEdgeKey),
    });
  },

  disconnectPorts(editorKey: string, edgeKeyStr: string): void {
    const edge = doc(editorKey)?.edges.find((e) => edgeKey(e) === edgeKeyStr);
    useEditorStore.getState().disconnectPorts(editorKey, edgeKeyStr);

    if (edge) {
      record(editorKey, {
        undo: () => useEditorStore.getState().connectPorts(editorKey, edge),
        redo: () => useEditorStore.getState().disconnectPorts(editorKey, edgeKeyStr),
      });
    }
  },

  // An edge's route, tracked so a bend can be taken back. The old list is
  // captured whole: a route edit replaces the list, so the previous one is the
  // exact state to restore.
  setEdgeWaypoints(editorKey: string, edgeKeyStr: string, waypoints: EdgeWaypoint[]): void {
    const edge = doc(editorKey)?.edges.find((e) => edgeKey(e) === edgeKeyStr);
    if (!edge) return;

    const previous = edge.waypoints;
    useEditorStore.getState().setEdgeWaypoints(editorKey, edgeKeyStr, waypoints);

    record(editorKey, {
      undo: () => useEditorStore.getState().setEdgeWaypoints(editorKey, edgeKeyStr, previous),
      redo: () => useEditorStore.getState().setEdgeWaypoints(editorKey, edgeKeyStr, waypoints),
    });
  },

  // Delete waypoints across one or more edges as one undo unit. The waypoint
  // lists are captured whole before the edit, so undo restores them exactly -
  // indices shift on removal, and the captured lists are the only reliable
  // record of where each waypoint sat.
  removeEdgeWaypoints(editorKey: string, refs: WaypointRef[]): void {
    const current = doc(editorKey);
    if (!current || refs.length === 0) return;

    const edgesById = new Map(current.edges.map((edge) => [edgeKey(edge), edge]));
    const targets = new Map<string, { edge: GraphEdge; indices: Set<number> }>();
    for (const ref of refs) {
      const edge = edgesById.get(ref.edgeId);
      if (!edge || ref.index < 0 || ref.index >= edge.waypoints.length) continue;
      const target = targets.get(ref.edgeId) ?? { edge, indices: new Set<number>() };
      target.indices.add(ref.index);
      targets.set(ref.edgeId, target);
    }
    if (targets.size === 0) return;

    const before = new Map<string, EdgeWaypoint[]>();
    const after = new Map<string, EdgeWaypoint[]>();
    for (const [edgeId, { edge, indices }] of targets) {
      before.set(edgeId, edge.waypoints);
      after.set(
        edgeId,
        edge.waypoints.filter((_, index) => !indices.has(index)),
      );
    }
    for (const [edgeId, waypoints] of after) {
      useEditorStore.getState().setEdgeWaypoints(editorKey, edgeId, waypoints);
    }

    record(editorKey, {
      undo: () => {
        for (const [edgeId, waypoints] of before) {
          useEditorStore.getState().setEdgeWaypoints(editorKey, edgeId, waypoints);
        }
      },
      redo: () => {
        for (const [edgeId, waypoints] of after) {
          useEditorStore.getState().setEdgeWaypoints(editorKey, edgeId, waypoints);
        }
      },
    });
  },

  // An edge's delivery order at an AND-convergent input, tracked so an order
  // edit can be taken back.
  setEdgeOrder(editorKey: string, edgeKeyStr: string, order: number | null): void {
    const edge = doc(editorKey)?.edges.find((e) => edgeKey(e) === edgeKeyStr);
    if (!edge) return;

    const previous = edge.order ?? null;
    useEditorStore.getState().setEdgeOrder(editorKey, edgeKeyStr, order);

    record(editorKey, {
      undo: () => useEditorStore.getState().setEdgeOrder(editorKey, edgeKeyStr, previous),
      redo: () => useEditorStore.getState().setEdgeOrder(editorKey, edgeKeyStr, order),
    });
  },

  renameNode(editorKey: string, nodeId: string, displayName: string | null): void {
    const old = doc(editorKey)?.nodes.find((n) => n.nodeId === nodeId)?.displayName ?? null;
    useEditorStore.getState().renameNode(editorKey, nodeId, displayName);

    record(editorKey, {
      undo: () => useEditorStore.getState().renameNode(editorKey, nodeId, old),
      redo: () => useEditorStore.getState().renameNode(editorKey, nodeId, displayName),
    });
  },

  // Paste a clipboard payload as a single undo unit: undo removes exactly the
  // created nodes and notes (edges and bindings cascade through removeNode),
  // redo re-adds the recorded records. Side effects live in the store; this
  // only records the inverse.
  pasteSelection(
    editorKey: string,
    payload: ClipboardPayload,
    dx: number,
    dy: number,
  ): PasteResult {
    const result = useEditorStore.getState().pasteSelection(editorKey, payload, dx, dy);
    if (result.nodes.length === 0 && result.notes.length === 0) return result;

    record(editorKey, {
      undo: () => {
        const store = useEditorStore.getState();
        // removeNode cascades its edges, any control bindings naming the node,
        // and the entry-node pointer when it named it.
        for (const note of result.notes) store.removeNote(editorKey, note.id);
        for (const node of result.nodes) store.removeNode(editorKey, node.nodeId);
      },
      redo: () => {
        const store = useEditorStore.getState();
        for (const node of result.nodes) store.addNodeWithId(editorKey, node);
        for (const note of result.notes) store.addNoteWithId(editorKey, note);
        for (const edge of result.edges) store.connectPorts(editorKey, edge);
      },
    });
    return result;
  },

  updateNodeConfig(editorKey: string, nodeId: string, config: NodeConfig | null): void {
    const old = doc(editorKey)?.nodes.find((n) => n.nodeId === nodeId)?.config ?? null;
    useEditorStore.getState().updateNodeConfig(editorKey, nodeId, config);

    record(editorKey, {
      undo: () => useEditorStore.getState().updateNodeConfig(editorKey, nodeId, old),
      redo: () => useEditorStore.getState().updateNodeConfig(editorKey, nodeId, config),
    });
  },

  renameEditor(editorKey: string, name: string): void {
    const old = doc(editorKey)?.name ?? "";
    useEditorStore.getState().renameEditor(editorKey, name);

    record(editorKey, {
      undo: () => useEditorStore.getState().renameEditor(editorKey, old),
      redo: () => useEditorStore.getState().renameEditor(editorKey, name),
    });
  },

  // Note commands. Same capture-inverse-then-apply shape as the node commands;
  // drag and resize ride the same gesture transactions (begin/commitTransaction).
  addNote(editorKey: string, x: number, y: number): string {
    const noteId = useEditorStore.getState().addNote(editorKey, x, y);
    const note = doc(editorKey)?.notes.find((n) => n.id === noteId);
    if (note) {
      record(editorKey, {
        undo: () => useEditorStore.getState().removeNote(editorKey, noteId),
        redo: () => useEditorStore.getState().addNoteWithId(editorKey, note),
      });
    }
    return noteId;
  },

  // Removing a note restores the full record on undo.
  removeNote(editorKey: string, noteId: string): void {
    const note = doc(editorKey)?.notes.find((n) => n.id === noteId);
    useEditorStore.getState().removeNote(editorKey, noteId);

    if (note) {
      record(editorKey, {
        undo: () => useEditorStore.getState().addNoteWithId(editorKey, note),
        redo: () => useEditorStore.getState().removeNote(editorKey, noteId),
      });
    }
  },

  moveNote(editorKey: string, noteId: string, x: number, y: number): void {
    const note = doc(editorKey)?.notes.find((n) => n.id === noteId);
    if (!note) return;

    const oldX = note.x;
    const oldY = note.y;
    useEditorStore.getState().moveNote(editorKey, noteId, x, y);

    record(editorKey, {
      undo: () => useEditorStore.getState().moveNote(editorKey, noteId, oldX, oldY),
      redo: () => useEditorStore.getState().moveNote(editorKey, noteId, x, y),
    });
  },

  resizeNote(editorKey: string, noteId: string, x: number, y: number, width: number, height: number): void {
    const note = doc(editorKey)?.notes.find((n) => n.id === noteId);
    if (!note) return;

    const oldX = note.x;
    const oldY = note.y;
    const oldWidth = note.width;
    const oldHeight = note.height;
    useEditorStore.getState().resizeNote(editorKey, noteId, x, y, width, height);

    record(editorKey, {
      undo: () => useEditorStore.getState().resizeNote(editorKey, noteId, oldX, oldY, oldWidth, oldHeight),
      redo: () => useEditorStore.getState().resizeNote(editorKey, noteId, x, y, width, height),
    });
  },

  setNoteText(editorKey: string, noteId: string, text: string): void {
    const old = doc(editorKey)?.notes.find((n) => n.id === noteId)?.text;
    // Committing an unchanged note (e.g. blur with no edits) records nothing.
    if (old === undefined || old === text) return;

    useEditorStore.getState().setNoteText(editorKey, noteId, text);

    record(editorKey, {
      undo: () => useEditorStore.getState().setNoteText(editorKey, noteId, old),
      redo: () => useEditorStore.getState().setNoteText(editorKey, noteId, text),
    });
  },

  // Open a gesture: mutations until commit coalesce into one unit.
  beginTransaction(editorKey: string): void {
    openTransactions.add(editorKey);
  },

  commitTransaction(editorKey: string): void {
    openTransactions.delete(editorKey);
    const units = pendingUnits[editorKey];
    delete pendingUnits[editorKey];
    if (!units || units.length === 0) return;
    if (units.length === 1) {
      useHistoryStore.getState().pushUnit(editorKey, units[0]);
      return;
    }
    useHistoryStore.getState().pushUnit(editorKey, {
      undo: () => {
        for (let i = units.length - 1; i >= 0; i -= 1) units[i].undo();
      },
      redo: () => {
        for (const unit of units) unit.redo();
      },
    });
  },
};

// Ctrl+Z / Ctrl+Shift+Z (or Ctrl+Y) drive undo/redo for the editor. Mounted by
// the viewport - the active editor's tab - so the shortcut targets the editor
// on screen. Session-scoped: history lives in the store, not persisted.
export function useEditorHistory(editorKey: string): void {
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey)) return;
      // Leave native text undo alone: inside an editable element, Ctrl/Cmd+Z
      // belongs to the field, not to the graph.
      const target = event.target as HTMLElement | null;
      if (
        target &&
        (target.tagName === "INPUT" ||
          target.tagName === "TEXTAREA" ||
          target.isContentEditable ||
          target.closest("[contenteditable]"))
      ) {
        return;
      }
      const key = event.key.toLowerCase();

      if (key === "z" && !event.shiftKey) {
        event.preventDefault();
        useHistoryStore.getState().undo(editorKey);
      } else if ((key === "z" && event.shiftKey) || key === "y") {
        event.preventDefault();
        useHistoryStore.getState().redo(editorKey);
      }
    };

    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [editorKey]);
}
