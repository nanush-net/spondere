// The shape a variable node stores for its reference to a declared variable.
//
// One statement of the contract, because two sides read it: the control that writes
// it, and the store mutation that keeps the recorded name current when a variable is
// renamed. The keys are the wire form of the record's members, which is what the
// graph stores.
export const VARIABLE_ID_MEMBER = "variable_id";
export const VARIABLE_NAME_MEMBER = "text";

// The value field name every variable node declares for its reference.
export const VARIABLE_FIELD_NAME = "name";

// A stored reference, read defensively: a value of the wrong shape reads as no
// reference, so a stale or hand-edited value shows as unset rather than crashing
// the surface.
export interface VariableReference {
  variableId: string;
  name: string;
}

export function readVariableReference(value: unknown): VariableReference {
  if (!value || typeof value !== "object" || Array.isArray(value)) {
    return { variableId: "", name: "" };
  }

  const record = value as Record<string, unknown>;
  const variableId = typeof record[VARIABLE_ID_MEMBER] === "string" ? record[VARIABLE_ID_MEMBER] : "";
  const name = typeof record[VARIABLE_NAME_MEMBER] === "string" ? record[VARIABLE_NAME_MEMBER] : "";

  return { variableId, name };
}

// The reference a node stores for one declaration: the id it matches a write on,
// and the name it records on the stream.
//
// This is the stored shape, keyed the way the graph carries it - the same keys
// `readVariableReference` reads. Building it with the reader's field names instead
// stores a value nothing can read back, which shows as a selection that never
// sticks.
export function variableReferenceFor(variableId: string, name: string): Record<string, string> {
  return {
    [VARIABLE_ID_MEMBER]: variableId,
    [VARIABLE_NAME_MEMBER]: name,
  };
}
