// Wire types matching C# DTOs. These are the browser's contract with
// the client process - every type the hub sends or receives.
// Server-to-browser: System.Text.Json serializes object? by runtime type,
// producing clean plain JSON. Browser receives native JS values.
// (Resolved design point 1: no DTO needed for push direction.)

// A per-user roster entry referencing an instance. Carries no display name -
// the instance's own Name (D-CS-051) is the single shared label.
export interface Promoted {
  id: string;
  userId: string;
  instanceRef: string;
}

export interface Instance {
  id: string;
  name: string | null; // D-CS-051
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
  instanceRef: string | null;
}

export interface Archetype {
  id: string;
  name: string | null; // D-CS-051
  graph: ArchetypeGraph;
  layout: ConfigPageLayout;
  validationHash: string;
}

// --- Graph model (Archetype.graph) ---

export interface ArchetypeGraph {
  nodes: GraphNode[];
  edges: GraphEdge[];
  graphHash: string;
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
}

// --- Node descriptors (RosterHub.GetNodeDescriptors) ---

export interface NodeDescriptorDto {
  nodeType: string;
  category: string;
  description: string;
  inputPorts: PortDescriptorDto[];
  outputPorts: PortDescriptorDto[];
}

export interface PortDescriptorDto {
  name: string;
  typeName: string;
  direction: "Input" | "Output";
  convergence: "And" | "Or";
  required: boolean;
  typeDefinition: TypeDefinitionDto | null; // null when type not registered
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
}

export interface TypeDefinitionDto {
  surfacing: string; // "Auto" | "Authored"
  supportsPool: boolean;
  supportsFreeForm: boolean;
  poolName: string | null;
  widget: string | null; // "TextBox" | "MdBox" | null (CLR default)
}

export interface ConfigIssueDto {
  key: string;
  issueType: string;
  message: string;
}

// --- Local pool (RosterHub.GetPoolEntries) ---

export interface PoolEntryDto {
  id: string;
  properties: Record<string, string> | null;
}

// --- Instance profile update (RosterHub.UpdateInstanceProfile) ---

export interface UpdateProfileResult {
  success: boolean;
  instance: Instance | null;
  issues: ConfigIssueDto[];
}

// --- Config page layout (Archetype.layout, D-UI-033/D-UI-034) ---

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

// Serialized C# ModelRef - the value stored in a profile entry for model
// reference fields. Snake_case because the server serializes verbatim.
export interface ModelRef {
  model_id: string;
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

export interface ValidationResultDto {
  passed: boolean;
  hash: string; // empty when validation failed
  issues: ValidationIssueDto[];
}

// --- Crash draft (RosterHub.SaveCrashDraft / LoadCrashDraft / ListCrashDrafts) ---

export interface DraftPayloadDto {
  archetypeId: string;
  name: string;
  graph: ArchetypeGraph;
  layout: ConfigPageLayout;
  lastValidatedHash: string | null;
}

export interface DraftEntryDto {
  archetypeId: string;
  name: string;
  savedAt: string;
}
