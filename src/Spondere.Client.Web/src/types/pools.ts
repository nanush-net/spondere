// Wire types for pools and the entries they hold.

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
  componentScope: "Client" | "Server";
}

// One editable property of a pool entry. The type declares these, so the entry
// editor renders labelled inputs and a user never enters a raw property key.
export interface PoolEntryFieldDto {
  key: string;
  label: string;
  tooltip: string | null;
  placeholder: string | null;
  required: boolean;
  widget: string | null; // "TextField" | "TextBox" | "MdBox" | "CheckBox" | "PoolEntry" | "AdapterKey" | "FilePath" | "ModelList"
  // Set only on a "PoolEntry" field: the pool type whose entries the picker
  // offers, so a cross-pool reference needs no per-field UI code.
  targetTypeName: string | null;
}

// A graph type that can hold pools, with the entry fields it declares. The pool
// creation flow picks from these, so a type that gains pool support appears
// without a UI change.
// The outcome of probing a provider's model list endpoint, as the host reports it.
// "Ok" carries the ids; every other outcome carries a user-presentable reason instead.
export interface ModelListResultDto {
  outcome: "Ok" | "Unauthorized" | "NotFound" | "Unreachable" | "Unexpected";
  models: string[];
  reason: string | null;
}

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
