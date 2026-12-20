// Wire types for an instance's config: the surface, the profile it edits, and
// the stream overrides layered on top of it.

import type { Instance, Profile } from "./entities";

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
  // "TextField" | "TextBox" | "MdBox" | "CheckBox" | "IntField" | "FloatField" | "VariableName" | "Select"
  widget: string;
  // A member the author may leave unset. Unset means the key is absent from the stored value.
  optional: boolean;
  // The values a "Select" member offers, in display order.
  selectOptions?: string[] | null;
}

// --- Config surface (ConfigHub.GetConfigSurface) ---

export interface ConfigSurface {
  inputs: ConfigInputDto[];
  issues: ConfigIssue[];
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

export interface ConfigIssue {
  key: string;
  issueType: string;
  message: string;
}

// --- Instance profile update (ConfigHub.UpdateInstanceProfile) ---

export interface UpdateProfileResult {
  success: boolean;
  instance: Instance | null;
  issues: ConfigIssue[];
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

// --- Stream config (StreamHub.GetStreamConfig) ---

export interface StreamConfigDto {
  baseProfile: Profile;
  effectiveProfile: Profile;
}
