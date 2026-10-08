import { create } from "zustand";
import type {
  ArchetypeGraph,
  ConfigPageLayout,
  GraphEdge,
  GraphNode,
} from "../types/wire";
import { edgeKey, generateNodeId } from "../lib/graphTranslate";

// The editing copy of an archetype - one document per open editor, keyed by
// editorKey (the archetype ID, or a generated key for a new archetype). This is
// the single writer of the editing copy (D-UI-026): views emit intents by
// calling these mutations and never reshape the graph by hand. Plain Zustand,
// no persist - there is no save path in step 9 (D-UI-031: positions travel with
// the archetype; zoom/pan stay client-side).
export interface EditorDocument {
  name: string;
  nodes: GraphNode[];
  edges: GraphEdge[];
  layout: ConfigPageLayout;
  isNew: boolean; // true for a new archetype with no saved entity
}

interface EditorState {
  editors: Record<string, EditorDocument>;

  // Seed an editor from a fetched archetype. No-op when the editor is already
  // open, so a refetch never clobbers the user's unsaved edits.
  openEditor: (
    editorKey: string,
    name: string,
    graph: ArchetypeGraph,
    layout: ConfigPageLayout,
  ) => void;

  // Create a new empty editor (no saved archetype).
  openNewEditor: (editorKey: string, name: string) => void;

  // Close an editor (tab close).
  closeEditor: (editorKey: string) => void;

  // Rename the editing copy. No hub call - there is no save path in step 9.
  renameEditor: (editorKey: string, name: string) => void;

  // Mutations - the single write path.
  addNode: (editorKey: string, nodeType: string, x: number, y: number) => string;
  removeNode: (editorKey: string, nodeId: string) => void;
  moveNode: (editorKey: string, nodeId: string, x: number, y: number) => void;
  connectPorts: (editorKey: string, edge: GraphEdge, replaceEdgeKey?: string) => void;
  disconnectPorts: (editorKey: string, edgeKeyStr: string) => void;
}

// Replace one editor document, leaving the others untouched.
function withDocument(
  editors: Record<string, EditorDocument>,
  editorKey: string,
  next: EditorDocument,
): Record<string, EditorDocument> {
  return { ...editors, [editorKey]: next };
}

export const useEditorStore = create<EditorState>()((set) => ({
  editors: {},

  openEditor: (editorKey, name, graph, layout) =>
    set((s) => {
      if (s.editors[editorKey]) return s;
      return {
        editors: withDocument(s.editors, editorKey, {
          name,
          nodes: [...graph.nodes],
          edges: [...graph.edges],
          layout,
          isNew: false,
        }),
      };
    }),

  openNewEditor: (editorKey, name) =>
    set((s) => {
      if (s.editors[editorKey]) return s;
      return {
        editors: withDocument(s.editors, editorKey, {
          name,
          nodes: [],
          edges: [],
          layout: { sections: [] },
          isNew: true,
        }),
      };
    }),

  closeEditor: (editorKey) =>
    set((s) => {
      if (!s.editors[editorKey]) return s;
      const next = { ...s.editors };
      delete next[editorKey];
      return { editors: next };
    }),

  renameEditor: (editorKey, name) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      return { editors: withDocument(s.editors, editorKey, { ...doc, name }) };
    }),

  // A new node gets its ID at creation and keeps it forever (D-GE-028). No
  // config yet - config authoring is step 10.
  addNode: (editorKey, nodeType, x, y) => {
    const nodeId = generateNodeId();
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      const node: GraphNode = { nodeId, nodeType, x, y, config: null };
      return { editors: withDocument(s.editors, editorKey, { ...doc, nodes: [...doc.nodes, node] }) };
    });
    return nodeId;
  },

  // Removing a node removes every edge that touches it - a dangling edge would
  // be invalid.
  removeNode: (editorKey, nodeId) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      const edges = doc.edges.filter(
        (e) => e.sourceNodeId !== nodeId && e.targetNodeId !== nodeId,
      );
      return {
        editors: withDocument(s.editors, editorKey, {
          ...doc,
          nodes: doc.nodes.filter((n) => n.nodeId !== nodeId),
          edges,
        }),
      };
    }),

  moveNode: (editorKey, nodeId, x, y) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      return {
        editors: withDocument(s.editors, editorKey, {
          ...doc,
          nodes: doc.nodes.map((n) => (n.nodeId === nodeId ? { ...n, x, y } : n)),
        }),
      };
    }),

  // Add an edge. When replaceEdgeKey is given (a second edge into a
  // non-convergent input), the old edge is removed and the new one added in a
  // single set() - atomic replacement. Convergence is the view's call: it has
  // the descriptor data.
  connectPorts: (editorKey, edge, replaceEdgeKey) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      const edges = replaceEdgeKey
        ? doc.edges.filter((e) => edgeKey(e) !== replaceEdgeKey)
        : doc.edges;
      return { editors: withDocument(s.editors, editorKey, { ...doc, edges: [...edges, edge] }) };
    }),

  disconnectPorts: (editorKey, edgeKeyStr) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      return {
        editors: withDocument(s.editors, editorKey, {
          ...doc,
          edges: doc.edges.filter((e) => edgeKey(e) !== edgeKeyStr),
        }),
      };
    }),
}));
