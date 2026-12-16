// Wire types for the archetype editor: node descriptors, validation results,
// crash drafts, and the saved editor layout.

import type { ArchetypeGraph } from "./graph";
import type { ArchetypeNote, ConfigPageLayout, ControlTriggerBindings } from "./entities";
import type { TypeDefinitionDto } from "./config";

// --- Node descriptors (EditorHub.GetNodeDescriptors) ---

export interface NodeDescriptorDto {
  nodeType: string;
  category: string;
  description: string;
  inputPorts: PortDescriptorDto[];
  outputPorts: PortDescriptorDto[];
  valueFields: ValueFieldDto[];
  defaults: Record<string, unknown>; // the node's declared defaults, by input name
  isTrigger: boolean; // true when the node type can be bound to a projection control
  emittedEvents: NodeEventDto[]; // the events on the node's declared surface; empty when it declares none
}

// One event on a node's declared event surface: the type name the projection
// rules filter on, and the description shown to the user.
export interface NodeEventDto {
  type: string;
  description: string;
}

// A value field is not a port: it carries no direction and no edge, so it
// travels beside the ports rather than among them.
export interface ValueFieldDto {
  name: string;
  typeName: string;
  typeDefinition: TypeDefinitionDto | null; // null when type not registered
  defaultValue: unknown;
  tooltip: string; // what the field carries, shown on hover; empty when the field declares no hint
}

export interface PortDescriptorDto {
  name: string;
  typeName: string;
  direction: "Input" | "Output";
  convergence: "And" | "Or";
  required: boolean;
  typeDefinition: TypeDefinitionDto | null; // null when type not registered
  tooltip: string; // what the port carries, shown on hover; empty when the port declares no hint
}

export interface NodeDescriptorListDto {
  descriptors: NodeDescriptorDto[];
}

// --- Graph validation (EditorHub.ValidateGraph / RunCheck) ---

export interface ValidationIssueDto {
  check: string;
  key: string | null; // node id, or edge key; null for graph-wide issues
  problem: string;
  resolution: string;
}

export interface ValidationResultDto {
  passed: boolean;
  hash: string; // empty when validation failed
  issues: ValidationIssueDto[];
  // Keys of the edges that close a loop, in the same form an issue keys an edge.
  // Empty when the graph has no loops, or when validation failed.
  backEdges: string[];
}

// --- Crash draft (EditorHub.SaveCrashDraft / LoadCrashDraft / ListCrashDrafts) ---

export interface DraftPayloadDto {
  archetypeId: string;
  name: string;
  graph: ArchetypeGraph;
  layout: ConfigPageLayout;
  lastValidatedHash: string | null;
  projections: string[] | null;
  controlTriggerBindings: ControlTriggerBindings | null;
  entryNodeId: string | null;
  // Absent or null on drafts written before notes existed.
  notes?: ArchetypeNote[] | null;
}

export interface DraftEntryDto {
  archetypeId: string;
  name: string;
  savedAt: string;
}

// The editor layout as the client process stores it (EditorHub.GetEditorLayout).
// The layout is the FlexLayout model serialized as a string - the model's keys
// are camelCase and the shared serializer would rename them.
export interface EditorLayoutDto {
  outerLayout: string;
}
