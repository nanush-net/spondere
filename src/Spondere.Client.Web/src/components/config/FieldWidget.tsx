import { ModelRefPicker } from "./ModelRefPicker";
import { SystemPromptInput } from "./SystemPromptInput";
import { TextBoxInput } from "./TextBoxInput";
import type { TypeDefinitionDto } from "../../types/wire";

interface FieldWidgetProps {
  typeDefinition: TypeDefinitionDto;
  value: unknown;
  editing: boolean;
  onChange: (value: unknown) => void;
}

// The widget dispatch shared by ConfigField (step 7) and the node inspector
// (step 10). Pool-only types render the pool picker; otherwise the type's
// default widget (D-UI-019) decides - MdBox renders the markdown input, and
// any other value (TextBox or the null CLR default) renders the plain text
// input. Pure rendering - label, required marker, issues, override, and
// surfacing concerns stay on the consumer.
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

  if (typeDefinition.widget === "MdBox") {
    return <SystemPromptInput value={value} editing={editing} onChange={onChange} />;
  }

  return <TextBoxInput value={value} onChange={onChange} />;
}
