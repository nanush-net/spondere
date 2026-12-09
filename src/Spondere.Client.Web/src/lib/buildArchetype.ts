import type { Archetype, ArchetypeNote, ConfigPageLayout, ControlTriggerBinding } from "../types/entities";
import type { GraphEdge, GraphNode, VariableDeclaration } from "../types/graph";
import { toControlTriggerBindings } from "../store/editorStore";

// The editor document's fields, as the archetype builder reads them. Structural
// shape only - the builder never inspects the editing state.
export interface ArchetypeDocumentFields {
  name: string;
  nodes: GraphNode[];
  edges: GraphEdge[];
  variables: VariableDeclaration[];
  layout: ConfigPageLayout;
  projections: string[];
  controlTriggerBindings: ControlTriggerBinding[];
  entryNodeId: string | null;
  notes: ArchetypeNote[];
  lastValidatedHash: string | null;
}

// Builds the Archetype wire entity from the open editor document.
//
// The single builder for every path that sends an Archetype to the client
// process (save, validate, export). It reads every field the archetype carries
// from the document, so a path that adds a field to the document cannot drop it
// on the way out - building the literal in each path instead is how the
// projections and bindings went missing before.
//
// graphHash stays empty: the client process computes it. validationHash is the
// editor's last validated hash, empty when the document is unvalidated or was
// edited since.
export function buildArchetype(archetypeId: string, doc: ArchetypeDocumentFields): Archetype {
  return {
    id: archetypeId,
    name: doc.name,
    graph: { nodes: doc.nodes, edges: doc.edges, graphHash: "", variables: doc.variables },
    layout: doc.layout,
    validationHash: doc.lastValidatedHash ?? "",
    projections: doc.projections.length === 0 ? null : doc.projections,
    controlTriggerBindings: toControlTriggerBindings(doc.controlTriggerBindings),
    entryNodeId: doc.entryNodeId,
    notes: doc.notes.length === 0 ? null : doc.notes,
  };
}
