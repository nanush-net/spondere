import { useState } from "react";
import { Undo2, Pencil, TriangleAlert } from "lucide-react";
import {
  Tooltip,
  TooltipTrigger,
  TooltipPortal,
  TooltipContent,
  TooltipArrow,
} from "@radix-ui/react-tooltip";
import { ModelRefPicker } from "./ModelRefPicker";
import { SystemPromptInput } from "./SystemPromptInput";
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
          <Tooltip>
            <TooltipTrigger asChild>
              <span className="config-field-error-icon" aria-label="Validation error">
                <TriangleAlert size={12} />
              </span>
            </TooltipTrigger>
            <TooltipPortal>
              <TooltipContent
                className="spondere-tooltip-content config-field-error-tooltip"
                side="top"
                sideOffset={4}
              >
                <ul className="config-field-error-list">
                  {issues.map((issue, i) => (
                    <li key={`${issue.issueType}-${i}`}>{issue.message}</li>
                  ))}
                </ul>
                <TooltipArrow className="spondere-tooltip-arrow" />
              </TooltipContent>
            </TooltipPortal>
          </Tooltip>
        )}

        {!isPoolOnly && (
          <button
            type="button"
            className="config-field-edit"
            onClick={() => setEditing((e) => !e)}
          >
            {editing ? "Done" : <><Pencil size={11} /> Edit</>}
          </button>
        )}

        {overridden && (
          <Tooltip>
            <TooltipTrigger asChild>
              <button
                type="button"
                className="config-field-revert"
                onClick={onRevert}
                aria-label="Revert override"
              >
                <Undo2 size={12} />
              </button>
            </TooltipTrigger>
            <TooltipPortal>
              <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
                Revert override
                <TooltipArrow className="spondere-tooltip-arrow" />
              </TooltipContent>
            </TooltipPortal>
          </Tooltip>
        )}
      </div>

      {isPoolOnly ? (
        <ModelRefPicker
          poolName={typeDefinition.poolName ?? "spondere.models"}
          value={value}
          onChange={handleChange}
        />
      ) : (
        <SystemPromptInput value={value} editing={editing} onChange={handleChange} />
      )}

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
