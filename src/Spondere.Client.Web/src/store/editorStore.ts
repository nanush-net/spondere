import { create } from "zustand";
import type {
  ArchetypeGraph,
  ConfigPageLayout,
  GraphEdge,
  GraphNode,
  NodeConfig,
} from "../types/wire";
import { edgeKey, generateNodeId } from "../lib/graphTranslate";

// The editing copy of an archetype - one document per open editor, keyed by
// editorKey (the archetype ID). This is the single writer of the editing copy
// (D-UI-026): views emit intents by calling these mutations and never reshape
// the graph by hand. Plain Zustand, no persist - positions travel with the
// archetype; zoom/pan stay client-side (D-UI-031).
export interface EditorDocument {
  name: string;
  nodes: GraphNode[];
  edges: GraphEdge[];
  layout: ConfigPageLayout;
  isDirty: boolean; // true for new/imported (D-UI-028), false after save or clean reopen
  lastValidatedHash: string | null; // null = unvalidated/stale; set by validation
}

interface EditorState {
  editors: Record<string, EditorDocument>;

  // Seed an editor from a fetched archetype. No-op when the editor is already
  // open, so a refetch never clobbers the user's unsaved edits. validationHash
  // is the archetype's saved validation hash (null when unvalidated) - seeding
  // it lets a validated badge survive reload. dirty is true for a new/imported
  // archetype (D-UI-028: opens dirty until first save) and false when reopening
  // a persisted archetype (the editing copy already matches the persisted copy).
  openEditor: (
    editorKey: string,
    name: string,
    graph: ArchetypeGraph,
    layout: ConfigPageLayout,
    validationHash: string | null,
    dirty: boolean,
  ) => void;

  // Close an editor (tab close).
  closeEditor: (editorKey: string) => void;

  // Rename the editing copy. No hub call - save is a separate action.
  renameEditor: (editorKey: string, name: string) => void;

  // Save landed: the editing copy matches the persisted archetype.
  markSaved: (editorKey: string) => void;

  // Validation landed with a hash. Does not touch isDirty - validating is not
  // an edit.
  markValidated: (editorKey: string, hash: string) => void;

  // Mutations - the single write path.
  addNode: (editorKey: string, nodeType: string, x: number, y: number) => string;
  addNodeWithId: (editorKey: string, node: GraphNode) => void;
  removeNode: (editorKey: string, nodeId: string) => void;
  moveNode: (editorKey: string, nodeId: string, x: number, y: number) => void;
  connectPorts: (editorKey: string, edge: GraphEdge, replaceEdgeKey?: string) => void;
  disconnectPorts: (editorKey: string, edgeKeyStr: string) => void;

  // Rename a node's display name. Null reverts to the type name.
  renameNode: (editorKey: string, nodeId: string, displayName: string | null) => void;

  // Duplicate a node - new ID, offset position, same type, display name, and
  // config. Returns the new ID, or null when the source or editor is missing.
  duplicateNode: (editorKey: string, nodeId: string) => string | null;

  // Update a node's config (L2 surfacing choices + fixed values). Null when the
  // node has no graph-author choices, keeping the graph clean.
  updateNodeConfig: (editorKey: string, nodeId: string, config: NodeConfig | null) => void;
}

// Replace one editor document, leaving the others untouched.
function withDocument(
  editors: Record<string, EditorDocument>,
  editorKey: string,
  next: EditorDocument,
): Record<string, EditorDocument> {
  return { ...editors, [editorKey]: next };
}

// Apply a mutation to one editor document. Looks up the doc, bails if missing,
// and calls the mutator to produce the next doc. Every mutation marks the
// document dirty and clears the validated hash (D-UI-030 amended: a mutation
// invalidates the badge, it never recomputes the hash) - except a
// preserveValidated mutation (position, display name, or config), which leaves
// the badge intact because none of those are part of the graph hash
// (D-UI-030, D-UI-034). A
// mutator that returns the same doc reference is a no-op and leaves the state
// untouched.
function updateDoc(
  set: (fn: (s: EditorState) => Partial<EditorState>) => void,
  editorKey: string,
  fn: (doc: EditorDocument) => EditorDocument,
  opts: { preserveValidated?: boolean } = {},
): void {
  set((s) => {
    const doc = s.editors[editorKey];
    if (!doc) return s;
    const next = fn(doc);
    if (next === doc) return s;
    return {
      editors: withDocument(s.editors, editorKey, {
        ...next,
        isDirty: true,
        lastValidatedHash: opts.preserveValidated ? next.lastValidatedHash : null,
      }),
    };
  });
}

export const useEditorStore = create<EditorState>()((set) => ({
  editors: {},

  // Opens dirty for a new/imported archetype (D-UI-028); clean for a reopened
  // persisted one (the editing copy already matches the persisted copy). The
  // caller knows which case it is.
  openEditor: (editorKey, name, graph, layout, validationHash, dirty) =>
    set((s) => {
      if (s.editors[editorKey]) return s;
      return {
        editors: withDocument(s.editors, editorKey, {
          name,
          nodes: [...graph.nodes],
          edges: [...graph.edges],
          layout,
          isDirty: dirty,
          lastValidatedHash: validationHash,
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

  markSaved: (editorKey) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      return { editors: withDocument(s.editors, editorKey, { ...doc, isDirty: false }) };
    }),

  markValidated: (editorKey, hash) =>
    set((s) => {
      const doc = s.editors[editorKey];
      if (!doc) return s;
      return {
        editors: withDocument(s.editors, editorKey, { ...doc, lastValidatedHash: hash }),
      };
    }),

  renameEditor: (editorKey, name) =>
    updateDoc(set, editorKey, (doc) => ({ ...doc, name })),

  // A new node gets its ID at creation and keeps it forever (D-GE-028). No
  // config yet - config authoring follows in the inspector.
  addNode: (editorKey, nodeType, x, y) => {
    const nodeId = generateNodeId();
    updateDoc(set, editorKey, (doc) => {
      const node: GraphNode = { nodeId, nodeType, displayName: null, x, y, config: null };
      return { ...doc, nodes: [...doc.nodes, node] };
    });
    return nodeId;
  },

  // Re-add a node under its original ID and full state. The undo/redo path
  // restores a removed node (D-GE-028: the ID is immutable once minted).
  addNodeWithId: (editorKey, node) =>
    updateDoc(set, editorKey, (doc) => ({ ...doc, nodes: [...doc.nodes, node] })),

  // Removing a node removes every edge that touches it - a dangling edge would
  // be invalid.
  removeNode: (editorKey, nodeId) =>
    updateDoc(set, editorKey, (doc) => {
      const edges = doc.edges.filter(
        (e) => e.sourceNodeId !== nodeId && e.targetNodeId !== nodeId,
      );
      return {
        ...doc,
        nodes: doc.nodes.filter((n) => n.nodeId !== nodeId),
        edges,
      };
    }),

  // Position only: marks dirty but keeps the validated badge. Node position is
  // not part of the graph hash (D-UI-030, D-UI-034) - moving a node cannot
  // change graph validity, so the badge stays.
  moveNode: (editorKey, nodeId, x, y) =>
    updateDoc(
      set,
      editorKey,
      (doc) => ({
        ...doc,
        nodes: doc.nodes.map((n) => (n.nodeId === nodeId ? { ...n, x, y } : n)),
      }),
      { preserveValidated: true },
    ),

  // Add an edge. When replaceEdgeKey is given (a second edge into a
  // non-convergent input), the old edge is removed and the new one added in a
  // single set() - atomic replacement. Convergence is the view's call: it has
  // the descriptor data.
  connectPorts: (editorKey, edge, replaceEdgeKey) =>
    updateDoc(set, editorKey, (doc) => {
      const edges = replaceEdgeKey
        ? doc.edges.filter((e) => edgeKey(e) !== replaceEdgeKey)
        : doc.edges;
      return { ...doc, edges: [...edges, edge] };
    }),

  disconnectPorts: (editorKey, edgeKeyStr) =>
    updateDoc(set, editorKey, (doc) => ({
      ...doc,
      edges: doc.edges.filter((e) => edgeKey(e) !== edgeKeyStr),
    })),

  // Display name only: marks dirty but keeps the validated badge. The name is
  // not part of the graph hash (D-UI-030) - renaming a node cannot change graph
  // validity, so the badge stays.
  renameNode: (editorKey, nodeId, displayName) =>
    updateDoc(
      set,
      editorKey,
      (doc) => ({
        ...doc,
        nodes: doc.nodes.map((n) => (n.nodeId === nodeId ? { ...n, displayName } : n)),
      }),
      { preserveValidated: true },
    ),

  duplicateNode: (editorKey, nodeId) => {
    let newId: string | null = null;
    updateDoc(set, editorKey, (doc) => {
      const source = doc.nodes.find((n) => n.nodeId === nodeId);
      if (!source) return doc;
      newId = generateNodeId();
      const clone: GraphNode = {
        nodeId: newId,
        nodeType: source.nodeType,
        displayName: source.displayName,
        x: source.x + 40, // offset so the clone is visible
        y: source.y + 40,
        config: source.config
          ? {
              surfacedInputs: [...source.config.surfacedInputs],
              values: { ...source.config.values },
            }
          : null,
      };
      return { ...doc, nodes: [...doc.nodes, clone] };
    });
    return newId;
  },

  // Config values only: marks dirty but keeps the validated badge. Config is
  // profile data, not graph structure (D-UI-030) - a config edit cannot change
  // graph validity, so the badge stays.
  updateNodeConfig: (editorKey, nodeId, config) =>
    updateDoc(
      set,
      editorKey,
      (doc) => ({
        ...doc,
        nodes: doc.nodes.map((n) => (n.nodeId === nodeId ? { ...n, config } : n)),
      }),
      { preserveValidated: true },
    ),
}));
