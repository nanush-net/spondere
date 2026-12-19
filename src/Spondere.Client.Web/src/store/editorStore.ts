import { create } from "zustand";
import type { ArchetypeNote, ConfigPageLayout, ControlTriggerBinding, ControlTriggerBindings } from "../types/entities";
import type {
  ArchetypeGraph,
  EdgeWaypoint,
  GraphEdge,
  GraphNode,
  NodeConfig,
  VariableDeclaration,
} from "../types/graph";
import { edgeKey, generateNodeId } from "../lib/graphTranslate";
import {
  VARIABLE_FIELD_NAME,
  VARIABLE_NAME_MEMBER,
  readVariableReference,
} from "../lib/variableReference";
import type { ClipboardPayload, PasteResult } from "../lib/editorClipboard";

// Default size of a freshly created note.
const DEFAULT_NOTE_WIDTH = 220;
const DEFAULT_NOTE_HEIGHT = 140;

// The editing copy of an archetype - one document per open editor, keyed by
// editorKey (the archetype ID). This is the single writer of the editing copy:
// views emit intents by calling these mutations and never reshape
// the graph by hand. Plain Zustand, no persist - positions travel with the
// archetype; zoom/pan stay client-side.
export interface EditorDocument {
  name: string;
  nodes: GraphNode[];
  edges: GraphEdge[];
  // The variables the graph declares. A variable node references one by id, so
  // the name has one owner here rather than a copy on every node.
  variables: VariableDeclaration[];
  layout: ConfigPageLayout;
  // Projection ids the archetype uses. Empty = no projection panes.
  projections: string[];
  // One binding per projection input control, flat. Empty = nothing bound.
  controlTriggerBindings: ControlTriggerBinding[];
  // The entry node's trigger node id, or null when no entry node is declared.
  entryNodeId: string | null;
  // Author-placed canvas notes. Annotation, not graph data: invisible to the
  // graph hash and to validation, so note edits never clear the validated badge.
  notes: ArchetypeNote[];
  isDirty: boolean; // true for new/imported, false after save or clean reopen
  lastValidatedHash: string | null; // null = unvalidated/stale; set by validation
}

// What a node removal took with it, captured so the history layer can build a
// composite undo unit. Undo re-adds the node, the edges that touched it, the
// bindings that named it, and re-points the entry node when it named this one.
export interface RemovedNode {
  node: GraphNode;
  edges: GraphEdge[];
  bindings: ControlTriggerBinding[];
  entryNodeId: string | null;
}

// The document holds bindings flat (one entry per control, which is what the
// mutations address); the wire wraps them. Null on the wire means "binds none".
export function toControlTriggerBindings(
  bindings: ControlTriggerBinding[],
): ControlTriggerBindings | null {
  return bindings.length === 0 ? null : { bindings };
}


interface EditorState {
  editors: Record<string, EditorDocument>;

  // Seed an editor from a fetched archetype. No-op when the editor is already
  // open, so a refetch never clobbers the user's unsaved edits. validationHash
  // is the archetype's saved validation hash (null when unvalidated) - seeding
  // it lets a validated badge survive reload. projections and bindings arrive
  // null from the wire when the archetype declares none. dirty is true for a
  // new/imported archetype (opens dirty until first save) and false when
  // reopening a persisted archetype (the editing copy already matches the
  // persisted copy).
  openEditor: (
    editorKey: string,
    name: string,
    graph: ArchetypeGraph,
    layout: ConfigPageLayout,
    validationHash: string | null,
    projections: string[] | null,
    controlTriggerBindings: ControlTriggerBindings | null,
    entryNodeId: string | null,
    dirty: boolean,
    notes: ArchetypeNote[] | null,
  ) => void;

  // Overwrite an editor document from a recovered crash draft. openEditor no-ops
  // on an editor that is already open; recovery means the draft wins, so this
  // never no-ops. The recovered document is unsaved, so it opens dirty.
  recoverEditor: (
    editorKey: string,
    name: string,
    graph: ArchetypeGraph,
    layout: ConfigPageLayout,
    lastValidatedHash: string | null,
    projections: string[] | null,
    controlTriggerBindings: ControlTriggerBindings | null,
    entryNodeId: string | null,
    notes: ArchetypeNote[] | null,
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
  // Removes a node and everything naming it (incident edges, control bindings,
  // the entry pointer). Returns what was removed, or null when the node is
  // missing - callers restore through RemovedNode.
  removeNode: (editorKey: string, nodeId: string) => RemovedNode | null;
  moveNode: (editorKey: string, nodeId: string, x: number, y: number) => void;
  connectPorts: (editorKey: string, edge: GraphEdge, replaceEdgeKey?: string) => void;
  disconnectPorts: (editorKey: string, edgeKeyStr: string) => void;

  // Replace an edge's route. Presentation only: the points bend the drawing and
  // change nothing the graph means, so the validated badge survives.
  setEdgeWaypoints: (editorKey: string, edgeKeyStr: string, waypoints: EdgeWaypoint[]) => void;

  // Set the order an edge is delivered in at an AND-convergent input port. Part
  // of what the graph means, so the validated badge does not survive.
  setEdgeOrder: (editorKey: string, edgeKeyStr: string, order: number | null) => void;

  // Rename a node's display name. Null reverts to the type name.
  renameNode: (editorKey: string, nodeId: string, displayName: string | null) => void;

  // Paste a clipboard payload: fresh ids for every node and note, positions
  // offset by (dx, dy), internal edges remapped to the new ids. One atomic
  // document update; marks the editor unvalidated. Returns what was created.
  pasteSelection: (
    editorKey: string,
    payload: ClipboardPayload,
    dx: number,
    dy: number,
  ) => PasteResult;

  // Update a node's config (surfacing choices + fixed values). Null when the
  // node has no graph-author choices, keeping the graph clean.
  updateNodeConfig: (editorKey: string, nodeId: string, config: NodeConfig | null) => void;

  // Replace the archetype's projection associations.
  setProjections: (editorKey: string, projections: string[]) => void;

  // Bind one projection input control to a trigger node, replacing any binding
  // the control already had. Bindings are keyed by control id, so a control
  // never holds two.
  setControlBinding: (editorKey: string, controlId: string, triggerNodeId: string) => void;

  // Drop a control's binding, leaving it unbound.
  clearControlBinding: (editorKey: string, controlId: string) => void;

  // Set the entry node, or clear it with null. One node serves dispatch and reply.
  setEntryNodeId: (editorKey: string, entryNodeId: string | null) => void;

  // Declare a variable on the graph and return its minted id. The id is the
  // reference a variable node carries, so it is minted once and never changes.
  addVariable: (editorKey: string, name: string, typeName: string, defaultValue: string) => string;

  // Rename a declared variable. The label lives on the declaration alone, so this
  // is one write - every node references the id and needs no update.
  renameVariable: (editorKey: string, variableId: string, name: string) => void;

  // Set a declared variable's default value. The default seeds the stream at
  // first runtime build, so a read before the first write finds a value.
  setVariableDefault: (editorKey: string, variableId: string, defaultValue: string) => void;

  // Delete a declared variable. References to it are left in place so validation
  // reports them; a silent repair would hide the author's deletion from them.
  removeVariable: (editorKey: string, variableId: string) => void;

  // Notes: author-placed canvas annotations. Not graph data, so every note
  // mutation keeps the validated badge (preserveValidated: true) - note edits
  // cannot affect the graph hash.
  // Add a note at the given canvas position with the default size and empty
  // text. Returns the minted id.
  addNote: (editorKey: string, x: number, y: number) => string;

  // Re-insert a full note record under its original id. The undo path after a
  // removeNote uses this to restore the exact record.
  addNoteWithId: (editorKey: string, note: ArchetypeNote) => void;

  // Move a note to a new canvas position.
  moveNote: (editorKey: string, noteId: string, x: number, y: number) => void;

  // Resize a note. x/y travel with the size because a top/left-edge resize
  // moves the origin; one call is one gesture, so one undo unit. Both dimensions
  // are persisted; a note never auto-heights.
  resizeNote: (
    editorKey: string,
    noteId: string,
    x: number,
    y: number,
    width: number,
    height: number,
  ) => void;

  // Set a note's markdown text.
  setNoteText: (editorKey: string, noteId: string, text: string) => void;

  // Remove a note.
  removeNote: (editorKey: string, noteId: string) => void;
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
// document dirty and clears the validated hash (a mutation
// invalidates the badge, it never recomputes the hash) - except a
// preserveValidated mutation (position, display name, or config), which leaves
// the badge intact because none of those are part of the graph hash.
// A mutator that returns the same doc reference is a no-op and leaves the state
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

  // Opens dirty for a new/imported archetype; clean for a reopened
  // persisted one (the editing copy already matches the persisted copy). The
  // caller knows which case it is.
  openEditor: (
    editorKey,
    name,
    graph,
    layout,
    validationHash,
    projections,
    controlTriggerBindings,
    entryNodeId,
    dirty,
    notes,
  ) =>
    set((s) => {
      if (s.editors[editorKey]) return s;
      return {
        editors: withDocument(s.editors, editorKey, {
          name,
          nodes: [...graph.nodes],
          edges: [...graph.edges],
          variables: [...(graph.variables ?? [])],
          layout,
          projections: [...(projections ?? [])],
          controlTriggerBindings: [...(controlTriggerBindings?.bindings ?? [])],
          entryNodeId,
          notes: notes ? [...notes] : [],
          isDirty: dirty,
          lastValidatedHash: validationHash,
        }),
      };
    }),

  // The draft wins: the document is replaced whole, whatever it held before.
  recoverEditor: (
    editorKey,
    name,
    graph,
    layout,
    lastValidatedHash,
    projections,
    controlTriggerBindings,
    entryNodeId,
    notes,
  ) =>
    set((s) => ({
      editors: withDocument(s.editors, editorKey, {
        name,
        nodes: [...graph.nodes],
        edges: [...graph.edges],
        variables: [...(graph.variables ?? [])],
        layout,
        projections: [...(projections ?? [])],
        controlTriggerBindings: [...(controlTriggerBindings?.bindings ?? [])],
        entryNodeId,
        notes: notes ? [...notes] : [],
        isDirty: true,
        lastValidatedHash,
      }),
    })),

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

  // A new node gets its ID at creation and keeps it forever. No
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
  // restores a removed node (the ID is immutable once minted).
  addNodeWithId: (editorKey, node) =>
    updateDoc(set, editorKey, (doc) => ({ ...doc, nodes: [...doc.nodes, node] })),

  // Removing a node removes every edge that touches it and every control or
  // entry binding naming it - a dangling edge or binding would be invalid.
  // The removed records are returned so the caller can restore them.
  removeNode: (editorKey, nodeId) => {
    let removed: RemovedNode | null = null;
    updateDoc(set, editorKey, (doc) => {
      const node = doc.nodes.find((n) => n.nodeId === nodeId);
      if (!node) return doc;
      removed = {
        node,
        edges: doc.edges.filter((e) => e.sourceNodeId === nodeId || e.targetNodeId === nodeId),
        bindings: doc.controlTriggerBindings.filter((b) => b.triggerNodeId === nodeId),
        entryNodeId: doc.entryNodeId === nodeId ? nodeId : null,
      };
      const edges = doc.edges.filter(
        (e) => e.sourceNodeId !== nodeId && e.targetNodeId !== nodeId,
      );
      return {
        ...doc,
        nodes: doc.nodes.filter((n) => n.nodeId !== nodeId),
        edges,
        controlTriggerBindings: doc.controlTriggerBindings.filter(
          (b) => b.triggerNodeId !== nodeId,
        ),
        entryNodeId: doc.entryNodeId === nodeId ? null : doc.entryNodeId,
      };
    });
    return removed;
  },

  // Position only: marks dirty but keeps the validated badge. Node position is
  // not part of the graph hash - moving a node cannot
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

  // A route edit keeps the validated badge: waypoints route the drawing and are
  // not part of the graph hash, the same way node position is not.
  setEdgeWaypoints: (editorKey, edgeKeyStr, waypoints) =>
    updateDoc(
      set,
      editorKey,
      (doc) => {
        const edge = doc.edges.find((e) => edgeKey(e) === edgeKeyStr);
        if (!edge) return doc;

        return {
          ...doc,
          edges: doc.edges.map((e) => (edgeKey(e) === edgeKeyStr ? { ...e, waypoints } : e)),
        };
      },
      { preserveValidated: true },
    ),

  // The order an edge is delivered in at an AND-convergent input port. Part of
  // the graph hash, so the validated badge does not survive.
  setEdgeOrder: (editorKey, edgeKeyStr, order) =>
    updateDoc(set, editorKey, (doc) => {
      const edge = doc.edges.find((e) => edgeKey(e) === edgeKeyStr);
      if (!edge) return doc;

      return {
        ...doc,
        edges: doc.edges.map((e) => (edgeKey(e) === edgeKeyStr ? { ...e, order } : e)),
      };
    }),

  // Display name only: marks dirty but keeps the validated badge. The name is
  // not part of the graph hash - renaming a node cannot change graph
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

  pasteSelection: (editorKey, payload, dx, dy) => {
    const created: PasteResult = { nodes: [], notes: [], edges: [] };
    updateDoc(set, editorKey, (doc) => {
      const idMap = new Map<string, string>();
      const nodes = payload.nodes.map((n) => {
        const nodeId = generateNodeId();
        idMap.set(n.nodeId, nodeId);
        return {
          ...n,
          nodeId,
          x: n.x + dx,
          y: n.y + dy,
          config: n.config
            ? {
                surfacedInputs: [...n.config.surfacedInputs],
                values: structuredClone(n.config.values),
              }
            : null,
        };
      });
      const notes = payload.notes.map((n) => ({
        ...n,
        id: generateNodeId(),
        x: n.x + dx,
        y: n.y + dy,
      }));
      // Internal edges carry both endpoints in the id map by construction
      // (the clipboard only holds edges fully inside the selection).
      const edges = payload.edges.map((e) => {
        const sourceNodeId = idMap.get(e.sourceNodeId);
        const targetNodeId = idMap.get(e.targetNodeId);
        if (!sourceNodeId || !targetNodeId) {
          throw new Error("paste payload carries an edge with an endpoint outside the selection");
        }
        return {
          ...e,
          sourceNodeId,
          targetNodeId,
          waypoints: e.waypoints.map((w) => ({ x: w.x + dx, y: w.y + dy })),
        };
      });
      created.nodes.push(...nodes);
      created.notes.push(...notes);
      created.edges.push(...edges);
      return {
        ...doc,
        nodes: [...doc.nodes, ...nodes],
        notes: [...doc.notes, ...notes],
        edges: [...doc.edges, ...edges],
      };
    });
    return created;
  },

  // Config values only: marks dirty but keeps the validated badge. Config is
  // profile data, not graph structure - a config edit cannot change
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

  // Projections and bindings are part of the graph hash, so these three clear
  // the validated badge - unlike position, display name, and config.
  setProjections: (editorKey, projections) =>
    updateDoc(set, editorKey, (doc) => {
      const unchanged =
        doc.projections.length === projections.length &&
        doc.projections.every((id, index) => id === projections[index]);
      if (unchanged) return doc;
      return { ...doc, projections: [...projections] };
    }),

  setControlBinding: (editorKey, controlId, triggerNodeId) =>
    updateDoc(set, editorKey, (doc) => {
      const existing = doc.controlTriggerBindings.find((b) => b.controlId === controlId);
      if (existing?.triggerNodeId === triggerNodeId) return doc;
      const others = doc.controlTriggerBindings.filter((b) => b.controlId !== controlId);
      return { ...doc, controlTriggerBindings: [...others, { controlId, triggerNodeId }] };
    }),

  clearControlBinding: (editorKey, controlId) =>
    updateDoc(set, editorKey, (doc) => {
      const remaining = doc.controlTriggerBindings.filter((b) => b.controlId !== controlId);
      if (remaining.length === doc.controlTriggerBindings.length) return doc;
      return { ...doc, controlTriggerBindings: remaining };
    }),

  setEntryNodeId: (editorKey, entryNodeId) =>
    updateDoc(set, editorKey, (doc) => {
      if (doc.entryNodeId === entryNodeId) return doc;
      return { ...doc, entryNodeId };
    }),

  // Variables are part of the graph hash, so these four clear the validated
  // badge - unlike position, display name, and config.
  addVariable: (editorKey, name, typeName, defaultValue) => {
    const variableId = generateNodeId();
    updateDoc(set, editorKey, (doc) => ({
      ...doc,
      variables: [...doc.variables, { variableId, name, typeName, defaultValue }],
    }));
    return variableId;
  },

  setVariableDefault: (editorKey, variableId, defaultValue) =>
    updateDoc(set, editorKey, (doc) => {
      const existing = doc.variables.find((v) => v.variableId === variableId);
      if (!existing || existing.defaultValue === defaultValue) return doc;

      return {
        ...doc,
        variables: doc.variables.map((v) =>
          v.variableId === variableId ? { ...v, defaultValue } : v,
        ),
      };
    }),

  renameVariable: (editorKey, variableId, name) =>
    updateDoc(set, editorKey, (doc) => {
      const existing = doc.variables.find((v) => v.variableId === variableId);
      if (!existing || existing.name === name) return doc;

      return {
        ...doc,
        variables: doc.variables.map((v) => (v.variableId === variableId ? { ...v, name } : v)),
        // The name a node records on the stream comes from the node, because a node
        // cannot read the graph's declarations. Renaming rewrites that copy so the
        // tape carries the current name; the reference itself is by id and never
        // moves, so nothing can be orphaned by a rename.
        nodes: doc.nodes.map((node) => {
          const config = node.config;
          if (!config) return node;
          if (!(VARIABLE_FIELD_NAME in config.values)) return node;

          const reference = readVariableReference(config.values[VARIABLE_FIELD_NAME]);
          if (reference.variableId !== variableId) return node;

          return {
            ...node,
            config: {
              ...config,
              values: {
                ...config.values,
                [VARIABLE_FIELD_NAME]: {
                  ...(config.values[VARIABLE_FIELD_NAME] as Record<string, unknown>),
                  [VARIABLE_NAME_MEMBER]: name,
                },
              },
            },
          };
        }),
      };
    }),

  removeVariable: (editorKey, variableId) =>
    updateDoc(set, editorKey, (doc) => {
      const remaining = doc.variables.filter((v) => v.variableId !== variableId);
      if (remaining.length === doc.variables.length) return doc;
      return { ...doc, variables: remaining };
    }),

  // Notes are not part of the graph hash, so every note mutation preserves the
  // validated badge.
  addNote: (editorKey, x, y) => {
    const noteId = generateNodeId();
    updateDoc(
      set,
      editorKey,
      (doc) => {
        const note: ArchetypeNote = {
          id: noteId,
          x,
          y,
          width: DEFAULT_NOTE_WIDTH,
          height: DEFAULT_NOTE_HEIGHT,
          text: "",
        };
        return { ...doc, notes: [...doc.notes, note] };
      },
      { preserveValidated: true },
    );
    return noteId;
  },

  // Re-add a note under its original id and full state. The undo path after a
  // removeNote restores the exact record.
  addNoteWithId: (editorKey, note) =>
    updateDoc(
      set,
      editorKey,
      (doc) => {
        if (doc.notes.some((n) => n.id === note.id)) return doc;
        return { ...doc, notes: [...doc.notes, note] };
      },
      { preserveValidated: true },
    ),

  moveNote: (editorKey, noteId, x, y) =>
    updateDoc(
      set,
      editorKey,
      (doc) => ({
        ...doc,
        notes: doc.notes.map((n) => (n.id === noteId ? { ...n, x, y } : n)),
      }),
      { preserveValidated: true },
    ),

  resizeNote: (editorKey, noteId, x, y, width, height) =>
    updateDoc(
      set,
      editorKey,
      (doc) => ({
        ...doc,
        notes: doc.notes.map((n) => (n.id === noteId ? { ...n, x, y, width, height } : n)),
      }),
      { preserveValidated: true },
    ),

  setNoteText: (editorKey, noteId, text) =>
    updateDoc(
      set,
      editorKey,
      (doc) => {
        const existing = doc.notes.find((n) => n.id === noteId);
        if (!existing || existing.text === text) return doc;
        return {
          ...doc,
          notes: doc.notes.map((n) => (n.id === noteId ? { ...n, text } : n)),
        };
      },
      { preserveValidated: true },
    ),

  removeNote: (editorKey, noteId) =>
    updateDoc(
      set,
      editorKey,
      (doc) => ({ ...doc, notes: doc.notes.filter((n) => n.id !== noteId) }),
      { preserveValidated: true },
    ),
}));
