// Wire types for the stream's live surface: projection state, the pushes that
// change it, the controls it fires, and the runtime behind it.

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

// --- Projections (EditorHub.GetProjections) ---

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

// A control a projection declares. Carried on the wire for validation; the
// browser renders controls by kind and never reads a binding's node id.
export interface ProjectionControlDescriptor {
  id: string;
  kind: string;
  payloadTypeName: string;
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

// --- Runtime lifecycle (RunHub.CreateRuntime / DisposeRuntime) ---

// The runtime's state after the request. The names arrive verbatim from the C#
// enum: Exists, Absent, Failed.
export interface BuildRuntimeResult {
  status: BuildRuntimeStatus;
  error: string | null;
}

export type BuildRuntimeStatus = "Exists" | "Absent" | "Failed";
