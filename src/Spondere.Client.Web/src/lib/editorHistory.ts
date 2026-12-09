import { useEffect } from "react";
import { useEditorStore } from "../store/editorStore";
import { useHistoryStore, type UndoUnit } from "../store/historyStore";
import { edgeKey } from "./graphTranslate";
import type { EdgeWaypoint, GraphEdge, NodeConfig } from "../types/graph";

// The bridge between the document model and the undo stack: every tracked
// mutation runs through here, which calls the editorStore mutation and records
// its inverse into historyStore. Views call these instead of editorStore
// directly when undo should track. The document model stays ignorant
// of undo; this module is the only place that knows both.
//
// Gesture transactions: while one is open, the first mutation's inverse is held
// and pushed as a single unit on commit. The FIRST inverse wins - it restores
// the state at gesture start; keeping a later inverse would only undo the last
// step (the wrong artifact).

const openTransactions = new Set<string>();
const pendingUnits: Record<string, UndoUnit> = {};

function record(editorKey: string, unit: UndoUnit): void {
  if (openTransactions.has(editorKey)) {
    if (!pendingUnits[editorKey]) pendingUnits[editorKey] = unit;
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

  // Removing a node also drops its edges and any control binding naming it, and
  // clears the entry node when it named it - undo restores the node, every edge
  // that touched it, and every binding it held, so undo returns the document to
  // exactly its prior state.
  removeNode(editorKey: string, nodeId: string): void {
    const current = doc(editorKey);
    const node = current?.nodes.find((n) => n.nodeId === nodeId);
    const removedEdges =
      current?.edges.filter((e) => e.sourceNodeId === nodeId || e.targetNodeId === nodeId) ?? [];
    const removedBindings =
      current?.controlTriggerBindings.filter((b) => b.triggerNodeId === nodeId) ?? [];
    const removedEntryNodeId = current?.entryNodeId === nodeId ? current.entryNodeId : null;

    useEditorStore.getState().removeNode(editorKey, nodeId);

    if (node) {
      record(editorKey, {
        undo: () => {
          const store = useEditorStore.getState();
          store.addNodeWithId(editorKey, node);
          for (const edge of removedEdges) store.connectPorts(editorKey, edge);
          for (const binding of removedBindings) {
            store.setControlBinding(editorKey, binding.controlId, binding.triggerNodeId);
          }
          if (removedEntryNodeId !== null) store.setEntryNodeId(editorKey, removedEntryNodeId);
        },
        redo: () => useEditorStore.getState().removeNode(editorKey, nodeId),
      });
    }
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

  duplicateNode(editorKey: string, nodeId: string): string | null {
    const newId = useEditorStore.getState().duplicateNode(editorKey, nodeId);
    if (!newId) return null;

    const node = doc(editorKey)?.nodes.find((n) => n.nodeId === newId);
    if (node) {
      record(editorKey, {
        undo: () => useEditorStore.getState().removeNode(editorKey, newId),
        redo: () => useEditorStore.getState().addNodeWithId(editorKey, node),
      });
    }
    return newId;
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
    const unit = pendingUnits[editorKey];
    delete pendingUnits[editorKey];
    if (unit) useHistoryStore.getState().pushUnit(editorKey, unit);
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
