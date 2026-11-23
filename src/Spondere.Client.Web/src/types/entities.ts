// Wire types for the entity catalog: the roster, the entities it lists, and the
// project the work belongs to. Matching C# DTOs, as the client process sends them.

import type { ArchetypeGraph } from "./graph";

// A per-user roster entry referencing an instance. Carries no display name -
// the instance's own Name is the single shared label.
export interface Promoted {
  id: string;
  userId: string;
  instanceRef: string;
}

export interface Instance {
  id: string;
  name: string | null;
  archetypeRef: string;
  profile: Profile;
  isPublic: boolean;
  description: string | null;
  category: string | null;
  tags: string[];
}

export interface EventStream {
  id: string;
  name: string;
  // Always set: a stream cannot exist without an instance.
  instanceRef: string;
  // Always set: a stream cannot exist without a project.
  projectRef: string;
  // The saved arrangement of the panes inside the viewport, as the FlexLayout
  // model serialized to a string. Absent or null = the factory arrangement.
  paneLayout?: string | null;
}

// A user-owned unit of work: organizes streams and carries the work's standing
// data. Never carries tools, archetypes, or instances.
export interface Project {
  id: string;
  name: string;
  directives: Directive[];
  // Path of the blackboard file. Empty when none is designated.
  blackboardPath: string;
  knowledgeBaseSlots: KnowledgeBaseSlot[];
}

// One named set of standing instructions on a project.
export interface Directive {
  name: string;
  text: string;
}

// A named knowledge base slot. An unbound slot stays visible and is not an
// error until something reads it.
export interface KnowledgeBaseSlot {
  name: string;
  bindings: KnowledgeBaseBinding[];
}

// Where a slot's content lives: one location and the component it resolves on.
// Spondere stores locations, never content. The scope names arrive verbatim from
// the C# ComponentScope enum.
export interface KnowledgeBaseBinding {
  scope: "Local" | "Server";
  path: string;
  // Whether the location is part of the slot's content or taken out of it.
  mode: "Include" | "Exclude";
  // Whether the binding reaches into what is under the path.
  includeSubfolders: boolean;
}

// One filesystem access rule for a (user, project) pair. The path is the rule's
// identity, and one rule carries a read cell and a write cell. Both cells are
// concrete whenever the rule exists: a row with no entry is inheritance, which is
// the absence of a rule rather than a stored value. The level names arrive verbatim
// from the C# PolicyRuleType enum.
export interface PathRule {
  path: string;
  includeSubfolders: boolean;
  readType: "Allow" | "Hitl" | "Deny";
  writeType: "Allow" | "Hitl" | "Deny";
}

export type ToolPolicyRuleType = "Allow" | "Hitl" | "Deny";

// One tool's policy as the browser renders it. The instance surface reads
// instancePolicyRule only. The stream surface reads all three: streamOverride is
// null when the stream has no override for the tool, streamEffective is the
// strictest of the instance base and the stream override.
export interface ToolPolicyDto {
  toolName: string;
  displayName: string;
  description: string;
  instancePolicyRule: ToolPolicyRuleType;
  streamOverride: ToolPolicyRuleType | null;
  streamEffective: ToolPolicyRuleType | null;
}

// The outcome of a project archive request. Blocked names the streams whose runs
// stopped it, so the surface can say which ones to stop.
export interface ArchiveProjectResult {
  status: "Archived" | "Blocked" | "Missing";
  runningStreamNames: string[];
}

export interface Archetype {
  id: string;
  name: string | null;
  graph: ArchetypeGraph;
  layout: ConfigPageLayout;
  validationHash: string;
  // Projection IDs the archetype uses. Absent or null = no projection panes.
  projections?: string[] | null;
  // Structural authoring choice: projection input control id -> trigger node id.
  // Absent or null when the archetype binds none.
  controlTriggerBindings?: ControlTriggerBindings | null;
}

export interface ControlTriggerBindings {
  bindings: ControlTriggerBinding[];
}

export interface ControlTriggerBinding {
  controlId: string;
  triggerNodeId: string;
}

// --- Config page layout (Archetype.layout) ---

export interface ConfigPageLayout {
  sections: LayoutSection[];
}

export interface LayoutSection {
  id: string;
  labelOverride: string | null;
  collapsible: boolean;
  items: LayoutItem[];
}

export interface LayoutItem {
  key: string;
  labelOverride: string | null;
}

export interface Profile {
  values: Record<string, ConfigEntry>;
}

export interface ConfigEntry {
  value: unknown;
  source: string;
}

export interface RosterDto {
  promoted: Promoted[];
  streams: EventStream[];
  // instances removed - the catalog has its own fetch (ListInstances).
}

// --- Archetype deletion (EntityHub.DeleteArchetype) ---

// The status names arrive verbatim from the C# enum: Deleted, Referenced,
// Missing. Referenced carries the instances that must be removed first.
export interface DeleteArchetypeResult {
  status: DeleteArchetypeStatus;
  referencingInstanceIds: string[];
}

export type DeleteArchetypeStatus = "Deleted" | "Referenced" | "Missing";
