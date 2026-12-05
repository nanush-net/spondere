// Wire types for the stream's live surface: projection state, the pushes that
// change it, the controls it fires, and the runtime behind it.

// The control kinds the built-in vocabulary defines. Mirrors ControlKinds on
// the client process; a control's kind decides the component that renders it
// and the hub method it fires.
export const ControlKinds = {
  TextInput: "text-input",
  MultimodalInput: "multimodal-input",
} as const;

export interface ProjectionState {
  valueSlots: Record<string, unknown>;
  collectionSlots: Record<string, CollectionItem[]>;
  lastSeq: number;
}

export interface CollectionItem {
  fields: Record<string, unknown>;
}

export interface ProjectionChange {
  changedValueSlots: ValueSlotChange[];
  changedCollectionSlots: CollectionChange[];
  lastSeq: number;
  isFull: boolean;
}

// One value slot a change touched, carrying the slot's value after the mutation
// so a delta applies to cached state without the full state.
export interface ValueSlotChange {
  slotName: string;
  value: unknown;
}

export interface CollectionChange {
  slotName: string;
  addedItems: CollectionItem[];
  updatedItems: CollectionItem[];
  removedItems: CollectionItem[];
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
export interface FireControlReport {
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

// The runtime's state after the request. The status names arrive verbatim from
// the C# enum: Exists, Absent, Failed.
export interface RuntimeProvisionReport {
  provisionStatus: RuntimeProvisionStatus;
  error: string | null;
}

export type RuntimeProvisionStatus = "Exists" | "Absent" | "Failed";
