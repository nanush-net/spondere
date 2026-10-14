import { useState } from "react";
import { Undo2, Pencil, TriangleAlert } from "lucide-react";
import { Tooltip } from "../ui/Tooltip";
import { FieldWidget, hasEditToggle } from "./FieldWidget";
import { humanizeName } from "./fieldLabels";
import type { ConfigInputDto, ConfigIssueDto } from "../../types/wire";

interface ConfigFieldProps {
  input: ConfigInputDto;
  label: string | null;
  value: unknown;
  issues: ConfigIssueDto[];
  overridden: boolean;
  onRevert: () => void;
  onChange: (key: string, value: unknown, source: string) => void;
}

// One config input. Dispatches to a widget by the input's type definition:
// pool-only -> ModelRefPicker; free-form (including types that support both)
// -> SystemPromptInput. The label row carries the label (layout override or
// humanized input name), a required marker, the Edit/Done toggle for free-form
// fields, and - when the field carries a stream override - a revert icon
// button. Field-level issues render below.
export function ConfigField({
  input,
  label,
  value,
  issues,
  overridden,
  onRevert,
  onChange,
}: ConfigFieldProps) {
  const { typeDefinition } = input;
  const displayLabel = label ?? humanizeName(input.inputName);
  const [editing, setEditing] = useState(false);

  const isPoolOnly = typeDefinition.supportsPool && !typeDefinition.supportsFreeForm;
  const handleChange = (next: unknown) => {
    onChange(input.key, next, isPoolOnly ? "Pool" : "FreeForm");
  };

  const hint = defaultHint(input);
  const hasError = issues.length > 0;

  return (
    <div
      className={`config-field${overridden ? " config-field--overridden" : ""}${
        hasError ? " config-field--error" : ""
      }`}
    >
      <div className="config-field-label-row">
        <label className="config-field-label">
          {displayLabel}
          {input.required && <span className="config-field-required"> *</span>}
        </label>

        {hasError && (
          <Tooltip
            content={
              <ul className="config-field-error-list">
                {issues.map((issue, i) => (
                  <li key={`${issue.issueType}-${i}`}>{issue.message}</li>
                ))}
              </ul>
            }
            side="top"
            contentClassName="config-field-error-tooltip"
          >
            <span className="config-field-error-icon" aria-label="Validation error">
              <TriangleAlert size={12} />
            </span>
          </Tooltip>
        )}

        {hasEditToggle(typeDefinition) && (
          <button
            type="button"
            className="config-field-edit"
            onClick={() => setEditing((e) => !e)}
          >
            {editing ? "Done" : <><Pencil size={11} /> Edit</>}
          </button>
        )}

        {overridden && (
          <Tooltip content="Revert override" side="top">
            <button
              type="button"
              className="config-field-revert"
              onClick={onRevert}
              aria-label="Revert override"
            >
              <Undo2 size={12} />
            </button>
          </Tooltip>
        )}
      </div>

      <FieldWidget
        typeDefinition={typeDefinition}
        value={value}
        editing={editing}
        onChange={handleChange}
      />

      {hint && <span className="config-field-default">{hint}</span>}
    </div>
  );
}

// Default hint from the graph default, falling back to the node default.
function defaultHint(input: ConfigInputDto): string | null {
  const def = input.graphDefaultValue ?? input.nodeDefaultValue;
  if (def === null || def === undefined) return null;
  return `default: ${JSON.stringify(def)}`;
}
