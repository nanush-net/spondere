// Wire types for the entity catalog: the roster, the entities it lists, and the
// project the work belongs to. Matching C# DTOs, as the client process sends them.

import type { ArchetypeGraph } from "./graph";
import type { ValidationIssueDto } from "./editor";

// The kind of shared entity a sharing operation targets. Mirrors the client's
// SharedEntityKind; the wire value is the enum name.
export type SharedEntityKind = "Archetype" | "Instance";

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
  // The instance's folder registry: names in creation order. Includes folders
  // with no streams filed under them. Empty when the instance has no folders.
  streamFolders: string[];
  // Shared-catalog flags stamped by the client process. The browser renders
  // them and never derives them. Absent on payloads that predate the flags.
  isShared?: boolean;
  // Whether the caller may edit. False for shared entities the caller does not own.
  canEdit?: boolean;
  // Whether the caller may archive a shared entity. Admin only.
  canArchive?: boolean;
  // The display name of the user who published a shared entity. Null on private ones.
  ownerName?: string | null;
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
  // The folder this stream is filed under in its instance's roster list.
  // Null = unfiled.
  folder: string | null;
  // Timestamp of the last event on the stream's tape. A cache of tape state:
  // set at creation and updated on every append. Null when the stream carries
  // no stored value, in which case no age label renders.
  lastEventDateTime: string | null;
  // A finished run's outcome has not been seen yet. Set when a run ends,
  // cleared when the stream's tab is focused.
  unread: boolean;
}

// A user-owned unit of work: organizes streams and carries the work's standing
// data. Never carries tools, archetypes, or instances.
export interface Project {
  id: string;
  name: string;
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

// One dispatch grant: an instance the calling instance may dispatch to. The
// grant covers every stream of the target, including ones created later.
export interface DispatchRule {
  instanceId: string;
}

// One dispatch grant as the policy hub reports it: the grant plus whether this
// client can resolve the target instance. An unavailable grant is still stored;
// it is shown so the user can revoke it.
export interface DispatchPolicyDto {
  instanceId: string;
  available: boolean;
}

// One tool's policy as the browser renders it. The instance surface reads
// instancePolicyRule only. The stream surface reads all three: streamOverride is
// null when the stream has no override for the tool, streamEffective is the
// strictest of the instance base and the stream override. Tools the instance's
// graph provides with userOverridable false render locked: visible, but not editable.
// Tools this client cannot run (for example, an MCP tool served by another
// machine) arrive with available false: visible, not editable, not counted.
export interface ToolPolicyDto {
  toolName: string;
  displayName: string;
  description: string;
  category: string;
  instancePolicyRule: ToolPolicyRuleType;
  streamOverride: ToolPolicyRuleType | null;
  streamEffective: ToolPolicyRuleType | null;
  userOverridable: boolean;
  available: boolean;
}

// The outcome of a project archive request. Blocked names the streams whose runs
// stopped it, so the surface can say which ones to stop.
export interface ArchiveProjectResult {
  status: "Archived" | "Blocked" | "Missing";
  runningStreamNames: string[];
}

// An author's note on the archetype canvas. Annotation, not graph data: it
// never reaches the engine, the graph hash, or validation. Position and size
// are canvas pixels; both are persisted (a note does not auto-height). Text is
// markdown, rendered read-only on the canvas.
export interface ArchetypeNote {
  id: string; // crypto.randomUUID(), same convention as graph nodes
  x: number;
  y: number;
  width: number;
  height: number;
  text: string;
}

export interface Archetype {
  id: string;
  name: string | null;
  graph: ArchetypeGraph;
  layout: ConfigPageLayout;
  validationHash: string;
  // Author-placed canvas notes. Absent or null when the archetype carries
  // none; old archetype files load unchanged.
  notes?: ArchetypeNote[] | null;
  // Projection IDs the archetype uses. Absent or null = no projection panes.
  projections?: string[] | null;
  // Structural authoring choice: projection input control id -> trigger node id.
  // Absent or null when the archetype binds none.
  controlTriggerBindings?: ControlTriggerBindings | null;
  // The id of the trigger node the dispatcher invokes to hand the graph its
  // entry payloads. One node serves dispatch and reply alike. Absent or null
  // when the archetype declares no entry node.
  entryNodeId?: string | null;
  // Shared-catalog flags stamped by the client process. The browser renders
  // them and never derives them. Absent on payloads that predate the flags.
  isShared?: boolean;
  // Whether the caller may edit. False for shared entities the caller does not own.
  canEdit?: boolean;
  // Whether the caller may archive a shared entity. Admin only.
  canArchive?: boolean;
  // The display name of the user who published a shared entity. Null on private ones.
  ownerName?: string | null;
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

// --- Archetype file transfer (EntityHub.ExportArchetype / ImportArchetype) ---
// The file's format is storage JSON throughout. The browser never parses it;
// it downloads what the client produces and sends what it reads.

export interface ExportArchetypeResult {
  // The archetype's name. The download's file name derives from it.
  name: string;
  json: string;
}

// The names arrive verbatim from the C# enum.
export type ImportArchetypeStatus = "Imported" | "ImportedWithIssues" | "Rejected";

export interface ImportArchetypeResult {
  status: ImportArchetypeStatus;
  // Set on Imported and ImportedWithIssues.
  archetypeId: string | null;
  name: string | null;
  // Set on Rejected.
  reason: string | null;
  // Set on ImportedWithIssues: what to fix in the editor.
  issues: ValidationIssueDto[];
}

// --- Archetype deletion (EntityHub.DeleteArchetype) ---

// The status names arrive verbatim from the C# enum: Deleted, Referenced,
// Missing. Referenced carries the instances that must be removed first.
export interface DeleteArchetypeResult {
  status: DeleteArchetypeStatus;
  referencingInstanceIds: string[];
}

export type DeleteArchetypeStatus = "Deleted" | "Referenced" | "Missing";
