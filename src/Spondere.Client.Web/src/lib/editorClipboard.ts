import type { ArchetypeNote } from "../types/entities";
import type { GraphEdge, GraphNode } from "../types/graph";

// The in-memory clipboard: a self-contained snapshot of a copied selection.
// Single window, never serialized, dies with the app. Holds only what a paste
// needs - nodes, the notes they were copied with, and the edges whose both
// endpoints are inside the copied set (pasting one half of an edge copies
// nothing, matching duplicate-the-canvas semantics).
export interface ClipboardPayload {
  nodes: GraphNode[];
  notes: ArchetypeNote[];
  edges: GraphEdge[];
}

// What a paste created, returned by the store mutation so the history layer
// can build the undo unit from the exact records that were added.
export interface PasteResult {
  nodes: GraphNode[];
  notes: ArchetypeNote[];
  edges: GraphEdge[];
}

// Keyboard paste steps diagonally so successive pastes don't stack. Also the
// duplicate offset for an otherwise-single-shot repeat of a copied slice.
export const PASTE_OFFSET = 40;

let clipboard: ClipboardPayload | null = null;
let pasteCount = 0;

// Build a payload from a document slice. Edges keep their waypoints and
// delivery order; both endpoints must be in the selection. Config values are
// deep-cloned - they hold nested records (variable references), so a spread is
// not enough.
export function buildClipboardPayload(
  doc: { nodes: GraphNode[]; notes: ArchetypeNote[]; edges: GraphEdge[] },
  nodeIds: string[],
  noteIds: string[],
): ClipboardPayload {
  const selected = new Set(nodeIds);
  const noteIdSet = new Set(noteIds);
  return {
    nodes: doc.nodes
      .filter((n) => selected.has(n.nodeId))
      .map((n) => ({
        ...n,
        config: n.config
          ? {
              surfacedInputs: [...n.config.surfacedInputs],
              values: structuredClone(n.config.values),
            }
          : null,
      })),
    notes: doc.notes
      .filter((n) => noteIdSet.has(n.id))
      .map((n) => ({ ...n })),
    edges: doc.edges
      .filter((e) => selected.has(e.sourceNodeId) && selected.has(e.targetNodeId))
      .map((e) => ({ ...e, waypoints: e.waypoints.map((w) => ({ ...w })) })),
  };
}

// Copy: replaces the clipboard and resets the paste counter (a fresh copy
// pastes at +1 offset, not after however many pastes the previous copy took).
export function copyToClipboard(payload: ClipboardPayload): void {
  clipboard = payload;
  pasteCount = 0;
}

export function readClipboard(): ClipboardPayload | null {
  return clipboard;
}

export function hasClipboard(): boolean {
  return clipboard !== null;
}

// The offset for the next keyboard paste: PASTE_OFFSET * n where n counts
// pastes since the last copy. Pane-menu pastes anchor to the click point and
// do not consume the counter.
export function nextPasteOffset(): { dx: number; dy: number } {
  pasteCount += 1;
  return { dx: PASTE_OFFSET * pasteCount, dy: PASTE_OFFSET * pasteCount };
}
