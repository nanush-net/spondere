// Wire types matching C# DTOs. These are the browser's contract with
// the client process - every type the hub sends or receives.
// Server-to-browser: System.Text.Json serializes object? by runtime type,
// producing clean plain JSON. Browser receives native JS values.
// (No DTO is needed for the push direction.)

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
// identity. The type and access names arrive verbatim from the C# enums.
export interface PathRule {
  path: string;
  type: "Allow" | "Deny";
  includeSubfolders: boolean;
  access: "ReadOnly" | "ReadWrite";
}

// The outcome of a project archive request. Blocked names the streams whose runs
// stopped it, so the surface can say which ones to stop.
export interface ArchiveProjectResult {
  status: "Archived" | "Blocked" | "Missing";
  runningStreamNames: string[];
}

// How a request to the machine's own folder dialog ended. Mirrors the client's
// PathPickStatus. "Unavailable" is an expected outcome - a machine with no desktop
// session, or a browser that is not on the same machine as the client process -
// and the surface falls back to the in-browser picker for it.
export type PathPickStatus = 'Picked' | 'Cancelled' | 'Unavailable' | 'Busy' | 'Failed';

// The outcome of one request to the machine's folder dialog. Path is set only for
// "Picked"; Reason is set for the two outcomes a person may need to act on.
export interface PathPickResult {
  status: PathPickStatus;
  path: string | null;
  reason: string | null;
}

// One entry in a directory listing. Name and kind only: a listing never returns
// file content.
export interface FileSystemEntry {
  name: string;
  isDirectory: boolean;
  fullPath: string;
}

// A directory listing. The path and the parent come from the client process, so
// the browser never works out a separator or a filesystem root itself.
export interface DirectoryListing {
  path: string;
  parentPath: string | null;
  entries: FileSystemEntry[];
}

// The outcome of a knowledge base bind or unbind. A refusal carries its reason
// in words; nothing branches on a kind.
export interface KnowledgeBaseBindResult {
  succeeded: boolean;
  message: string | null;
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

// A control a projection declares. Carried on the wire for validation; the
// browser renders controls by kind and never reads a binding's node id.
export interface ProjectionControlDescriptor {
  id: string;
  kind: string;
  payloadTypeName: string;
}

// --- Graph model (Archetype.graph) ---

export interface ArchetypeGraph {
  nodes: GraphNode[];
  edges: GraphEdge[];
  graphHash: string;
  // The variables the graph declares. A variable node references one by id, so
  // the name has one owner and a rename leaves every reference intact.
  variables: VariableDeclaration[];
}

export interface VariableDeclaration {
  variableId: string;
  name: string;
  typeName: string; // the graph type the variable holds, e.g. "StringValue"
}

export interface GraphNode {
  nodeId: string;
  nodeType: string;
  displayName: string | null; // null = use nodeType as label
  x: number;
  y: number;
  config: NodeConfig | null;
}

export interface NodeConfig {
  surfacedInputs: string[];
  values: Record<string, unknown>;
}

export interface GraphEdge {
  sourceNodeId: string;
  sourcePort: string;
  targetNodeId: string;
  targetPort: string;
  // Points the edge is routed through on the canvas, in order. Presentation
  // only - empty means the edge is drawn straight from its ports.
  waypoints: EdgeWaypoint[];
}

export interface EdgeWaypoint {
  x: number;
  y: number;
}

// --- Node descriptors (RosterHub.GetNodeDescriptors) ---

export interface NodeDescriptorDto {
  nodeType: string;
  category: string;
  description: string;
  inputPorts: PortDescriptorDto[];
  outputPorts: PortDescriptorDto[];
  valueFields: ValueFieldDto[];
  defaults: Record<string, unknown>; // the node's declared defaults, by input name
  isTrigger: boolean; // true when the node type can be bound to a projection control
}

// --- Projections (RosterHub.GetProjections) ---

export interface ProjectionDto {
  id: string;
  displayName: string;
  controls: ProjectionControlDto[];
}

export interface ProjectionControlDto {
  id: string;
  kind: string;
  payloadTypeName: string;
}

// A value field is not a port: it carries no direction and no edge, so it
// travels beside the ports rather than among them.
export interface ValueFieldDto {
  name: string;
  typeName: string;
  typeDefinition: TypeDefinitionDto | null; // null when type not registered
  defaultValue: unknown;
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

// The editor layout as the client process stores it (GlobalHub.GetEditorLayout).
// The layout is the FlexLayout model serialized as a string - the model's keys
// are camelCase and the shared serializer would rename them.
export interface EditorLayoutDto {
  outerLayout: string;
}

export interface ProjectionState {
  valueSlots: Record<string, unknown>;
  collectionSlots: Record<string, CollectionItem[]>;
  lastSeq: number;
}

export interface CollectionItem {
  fields: Record<string, unknown>;
}

export interface ProjectionChange {
  changedValueSlots: string[];
  changedCollectionSlots: CollectionChange[];
  isFull: boolean;
}

// --- Firing a projection input control (StreamHub.FireControl) ---

// The status names arrive verbatim from the C# enum.
export interface FireControlResult {
  status: FireControlStatus;
  controlId: string;
  error: string | null;
}

export type FireControlStatus =
  | "Fired"
  | "NoBinding"
  | "RuntimeCreationFailed"
  | "Failed";

export interface CollectionChange {
  slotName: string;
  addedItems: CollectionItem[];
  updatedItems: CollectionItem[];
}

// Browser-to-client hub link state, tracked on the roster (global) connection.
// "Server connection" in the UI - the browser never reaches the server directly.
export type ConnectionState =
  | "Connecting"
  | "Connected"
  | "Reconnecting"
  | "Disconnected";

// --- Config surface (RosterHub.GetConfigSurface) ---

export interface ConfigSurface {
  inputs: ConfigInputDto[];
  issues: ConfigIssueDto[];
}

export interface ConfigInputDto {
  key: string;
  nodeId: string;
  nodeDisplayName: string;
  inputName: string;
  typeName: string;
  typeDefinition: TypeDefinitionDto;
  required: boolean;
  nodeDefaultValue: unknown;
  graphDefaultValue: unknown;
  fixedValue: boolean; // the graph author pinned the value; the profile cannot override it
  // Set when a projection input control fires this input's node. The control owns
  // the node, so the input takes no value and the field reads as bound.
  controlBinding: ControlBindingClaim | null;
}

export interface ControlBindingClaim {
  projectionId: string;
  controlId: string;
}

// --- Archetype deletion (RosterHub.DeleteArchetype) ---

// The status names arrive verbatim from the C# enum: Deleted, Referenced,
// Missing. Referenced carries the instances that must be removed first.
export interface DeleteArchetypeResult {
  status: DeleteArchetypeStatus;
  referencingInstanceIds: string[];
}

export type DeleteArchetypeStatus = "Deleted" | "Referenced" | "Missing";

// Surfacing is derived from the value-kind flags, not sent: a pool type always
// surfaces, an embedded type surfaces when the author flags it, and a type with
// neither never surfaces. A graph-only type carries an embedded value the graph
// alone supplies, so it never surfaces and no profile reaches it.
export interface TypeDefinitionDto {
  supportsPool: boolean;
  supportsEmbedded: boolean;
  isGraphOnly: boolean;
  // The members of the type's embedded value, in display order. Empty when the
  // type carries none. This is the type's whole statement of its value's shape:
  // each member names the record member it enters and the widget that enters it.
  fields: EmbeddedFieldDto[];
}

// One member of a type's embedded value. The key is the storage key the value is
// written under, converted by the server with the serializer's naming policy, so
// the browser never derives it.
export interface EmbeddedFieldDto {
  key: string;
  // "TextBox" | "MdBox" | "CheckBox" | "IntField" | "FloatField" | "VariableName"
  widget: string;
}

export interface ConfigIssueDto {
  key: string;
  issueType: string;
  message: string;
}

// --- Pools (GlobalHub.GetPools / GetPoolEntries / GetPoolTypes) ---

export interface PoolEntryDto {
  id: string;
  properties: Record<string, string> | null;
}

// A pool's identity and metadata. The id is immutable and is what the entry
// reads address; the name is a mutable display label. The scope names arrive
// verbatim from the C# ComponentScope enum.
export interface PoolDescriptorDto {
  id: string;
  name: string;
  typeName: string;
  componentScope: "Local" | "Server";
}

// One editable property of a pool entry. The type declares these, so the entry
// editor renders labelled inputs and a user never enters a raw property key.
export interface PoolEntryFieldDto {
  key: string;
  label: string;
  tooltip: string | null;
  placeholder: string | null;
  required: boolean;
  widget: string | null; // "TextBox" | "MdBox" | "CheckBox" | "PoolEntry" | "AdapterKey"
  // Set only on a "PoolEntry" field: the pool type whose entries the picker
  // offers, so a cross-pool reference needs no per-field UI code.
  targetTypeName: string | null;
}

// A graph type that can hold pools, with the entry fields it declares. The pool
// creation flow picks from these, so a type that gains pool support appears
// without a UI change.
export interface PoolTypeSummaryDto {
  typeName: string;
  // The label the pools pane shows for the type. Falls back to the type name,
  // which stays the pool key and the wire identity.
  displayName: string;
  // The example id the entry editor shows. The type declares it, so an endpoint
  // entry offers a short handle and a model entry offers a model name - an id is
  // the key a profile binds to, and the placeholder is where that gets taught.
  entryIdPlaceholder: string;
  fields: PoolEntryFieldDto[];
}

// --- Instance profile update (RosterHub.UpdateInstanceProfile) ---

export interface UpdateProfileResult {
  success: boolean;
  instance: Instance | null;
  issues: ConfigIssueDto[];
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

// --- Stream config (StreamHub.GetStreamConfig) ---

export interface ConfigOverrideDto {
  seq: number;
  key: string;
  oldValue: unknown;
  newValue: unknown;
}

export interface StreamConfigDto {
  baseProfile: Profile;
  overrides: ConfigOverrideDto[];
  effectiveProfile: Profile;
}

// Serialized C# pool reference - the value stored in a profile entry for any
// pool-typed field. Every pool type carries its entry id on the same member
// (the C# IPoolReference.PoolEntryId contract), so one shape covers them all.
// Snake_case because the server serializes verbatim.
export interface PoolReference {
  pool_entry_id: string;
}

// Serialized C# SystemPrompt - the value stored in a profile entry for the
// system prompt field. Snake_case because the server serializes verbatim.
export interface SystemPrompt {
  text: string;
}

// --- Graph validation (RosterHub.ValidateGraph / RunCheck) ---

export interface ValidationIssueDto {
  check: string;
  key: string | null; // node id, or edge key; null for graph-wide issues
  problem: string;
  resolution: string;
}

// --- Runtime lifecycle (RosterHub.CreateRuntime / DisposeRuntime) ---

// The runtime's state after the request. The names arrive verbatim from the C#
// enum: Exists, Absent, Failed.
export interface BuildRuntimeResult {
  status: BuildRuntimeStatus;
  error: string | null;
}

export type BuildRuntimeStatus = "Exists" | "Absent" | "Failed";

export interface ValidationResultDto {
  passed: boolean;
  hash: string; // empty when validation failed
  issues: ValidationIssueDto[];
  // Keys of the edges that close a loop, in the same form an issue keys an edge.
  // Empty when the graph has no loops, or when validation failed.
  backEdges: string[];
}

// --- Crash draft (RosterHub.SaveCrashDraft / LoadCrashDraft / ListCrashDrafts) ---

export interface DraftPayloadDto {
  archetypeId: string;
  name: string;
  graph: ArchetypeGraph;
  layout: ConfigPageLayout;
  lastValidatedHash: string | null;
  projections: string[] | null;
  controlTriggerBindings: ControlTriggerBindings | null;
}

export interface DraftEntryDto {
  archetypeId: string;
  name: string;
  savedAt: string;
}
