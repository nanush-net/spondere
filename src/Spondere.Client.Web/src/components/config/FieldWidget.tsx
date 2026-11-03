import { FieldsInput } from "./FieldsInput";
import { PoolEntryPicker } from "./PoolEntryPicker";
import { VariableNameInput } from "./VariableNameInput";
import type { TypeDefinitionDto } from "../../types/config";

interface FieldWidgetProps {
  typeDefinition: TypeDefinitionDto;
  typeName: string;
  value: unknown;
  onChange: (value: unknown) => void;
}

// The widget dispatch shared by ConfigField and the node inspector.
// A pool-backed type renders the pool picker; otherwise the type's declared fields
// render, one control per member. The type states its value's shape and each
// member states its own widget, so nothing here knows any type by name.
// Pure rendering - label, required marker, issues, override, and unset concerns
// stay on the consumer.
export function FieldWidget({ typeDefinition, typeName, value, onChange }: FieldWidgetProps) {
  // A pool-only type has no embedded value to enter, so the picker is its only
  // widget. A type that supports both keeps its value fields: the author enters
  // a value directly, and the profile entry's source decides the resolution path.
  if (isPoolOnly(typeDefinition)) {
    return <PoolEntryPicker typeName={typeName} value={value} onChange={onChange} />;
  }

  // A type whose value is chosen rather than composed carries one widget that
  // enters the whole value. It sits here rather than in the per-member dispatch
  // because the value is more than its declared member: a variable reference
  // carries the id it matches on beside the name a surface shows.
  if (isChosenValue(typeDefinition)) {
    return <VariableNameInput value={value} onChange={onChange} />;
  }

  if (typeDefinition.fields.length === 0) {
    // A type that accepts an embedded value declares the fields that value carries,
    // and the registry rejects one that does not. Reaching this means the type
    // arrived on the wire without its declaration, so the surface says so instead of
    // writing a shape the type never described.
    return (
      <span className="field-widget__undeclared">
        This type declares no fields, so it has no control to enter a value with.
      </span>
    );
  }

  return <FieldsInput fields={typeDefinition.fields} value={value} onChange={onChange} />;
}

// Whether a type resolves only through a pool. A pool-only value is a reference
// to a pool entry, and the reference is completed by pool validation, so it is
// profile data: a graph value would carry an unvalidated reference.
export function isPoolOnly(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return typeDefinition.supportsPool && !typeDefinition.supportsEmbedded;
}

// Whether a type's value is chosen as a whole rather than entered member by
// member. The type declares the one widget that enters it, so nothing here knows
// a type by name.
function isChosenValue(typeDefinition: TypeDefinitionDto): boolean {
  return typeDefinition.fields.length === 1 && typeDefinition.fields[0].widget === "VariableName";
}
