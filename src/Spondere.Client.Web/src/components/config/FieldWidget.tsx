import { SystemPromptInput } from "./SystemPromptInput";
import { TextBoxInput } from "./TextBoxInput";
import { CheckBoxInput } from "./CheckBoxInput";
import { NumberFieldsInput } from "./NumberFieldsInput";
import { PoolEntryPicker } from "./PoolEntryPicker";
import type { TypeDefinitionDto } from "../../types/wire";

interface FieldWidgetProps {
  typeDefinition: TypeDefinitionDto;
  typeName: string;
  value: unknown;
  editing: boolean;
  onChange: (value: unknown) => void;
}

// The widget dispatch shared by ConfigField and the node inspector.
// A pool-backed type renders the pool picker; otherwise the type's default
// widget decides - MdBox renders the markdown input with its preview/edit
// toggle, CheckBox a checkbox, NumberFields a compound numeric editor, and
// TextBox (or the null CLR default) renders the plain text input. Pure
// rendering - label, required marker, issues, override, and unset concerns
// stay on the consumer.
export function FieldWidget({ typeDefinition, typeName, value, editing, onChange }: FieldWidgetProps) {
  // A pool-only type has no embedded value to enter, so the picker is its only
  // widget. A type that supports both keeps its value widget: the author enters
  // a value directly, and the profile entry's source decides the resolution path.
  if (isPoolOnly(typeDefinition)) {
    return <PoolEntryPicker typeName={typeName} value={value} onChange={onChange} />;
  }

  switch (typeDefinition.widget) {
    case "MdBox":
      return <SystemPromptInput value={value} editing={editing} onChange={onChange} />;
    case "CheckBox":
      return <CheckBoxInput value={value} onChange={onChange} />;
    case "NumberFields":
      return <NumberFieldsInput value={value} onChange={onChange} />;
    default:
      return <TextBoxInput value={value} onChange={onChange} />;
  }
}

// Whether a widget has a preview/edit toggle. Only MdBox does - it shows a
// preview until the user enters edit mode. Every other widget is always
// directly editable, so its field carries no Edit button (a toggle there would
// be inert - the widget ignores the editing state).
export function hasEditToggle(typeDefinition: TypeDefinitionDto | null): boolean {
  return typeDefinition?.widget === "MdBox";
}

// Whether a type resolves only through a pool. A pool-only value is a reference
// to a pool entry, and the reference is completed by pool validation, so it is
// profile data: a graph value would carry an unvalidated reference.
export function isPoolOnly(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return typeDefinition.supportsPool && !typeDefinition.supportsEmbedded;
}
