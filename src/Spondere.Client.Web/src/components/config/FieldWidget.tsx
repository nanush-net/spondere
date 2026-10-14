import { ModelRefPicker } from "./ModelRefPicker";
import { SystemPromptInput } from "./SystemPromptInput";
import { TextBoxInput } from "./TextBoxInput";
import { CheckBoxInput } from "./CheckBoxInput";
import { NumberFieldsInput } from "./NumberFieldsInput";
import type { TypeDefinitionDto } from "../../types/wire";

interface FieldWidgetProps {
  typeDefinition: TypeDefinitionDto;
  value: unknown;
  editing: boolean;
  onChange: (value: unknown) => void;
}

// The widget dispatch shared by ConfigField (step 7) and the node inspector
// (step 10). Pool-only types render the pool picker; otherwise the type's
// default widget (D-UI-019) decides - MdBox renders the markdown input with its
// preview/edit toggle, CheckBox a checkbox, NumberFields a compound numeric
// editor, and any other value (TextBox or the null CLR default) renders the
// plain text input. Pure rendering - label, required marker, issues, override,
// and surfacing concerns stay on the consumer.
export function FieldWidget({ typeDefinition, value, editing, onChange }: FieldWidgetProps) {
  const isPoolOnly = typeDefinition.supportsPool && !typeDefinition.supportsFreeForm;

  if (isPoolOnly) {
    return (
      <ModelRefPicker
        poolName={typeDefinition.poolName ?? "spondere.models"}
        value={value}
        onChange={onChange}
      />
    );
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
