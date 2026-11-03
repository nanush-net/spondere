import { Undo2, TriangleAlert, X } from "lucide-react";
import { Tooltip } from "../ui/Tooltip";
import { IconButton } from "../ui/IconButton";
import { FieldWidget } from "./FieldWidget";
import { PoolEntryPicker } from "./PoolEntryPicker";
import { humanizeName } from "../../lib/humanize";
import { isSetValue } from "../../lib/configUtils";
import type { ConfigInputDto, ConfigIssueDto } from "../../types/config";

interface ConfigFieldProps {
  input: ConfigInputDto;
  label: string | null;
  value: unknown;
  // The source the stored entry resolves through, or null when the level holds
  // no value for this key.
  source: string | null;
  issues: ConfigIssueDto[];
  overridden: boolean;
  // This field carries a value of its own rather than inheriting one from below,
  // by either route: an instance profile setting or a stream override. Computed
  // by the form, which also reads it to color the field's group heading, so the
  // two cannot disagree.
  marked: boolean;
  onRevert: () => void;
  // Absent where the level has no inherited value to fall back to.
  onUnset?: () => void;
  onChange: (key: string, value: unknown, source: string) => void;
}

// Why a claimed field takes no value. Naming both the projection and the control
// tells the author where the field went, which is what they need to decide
// whether to unbind it.
function boundNote(projectionId: string, controlId: string): string {
  return `Bound to ${projectionId}.${controlId}`;
}

// One config input. A pool-only type renders the pool picker; a type that
// supports both a pool and an embedded value carries a source switch, and the
// widget follows the chosen source. A field carrying a stream override gets a
// revert icon. The widget shows the value this level inherits until someone
// sets one here, so the field reads as the value in force rather than blank.
// An unset control drops the level's own value, so the field inherits again.
// Field-level issues render below.
//
// A field a projection input control claims renders read-only, naming the
// control that owns it. It keeps its place in the form so the author can see why
// it takes no value, and it becomes editable again when the binding is dropped.
export function ConfigField({
  input,
  label,
  value,
  source,
  issues,
  overridden,
  marked,
  onRevert,
  onUnset,
  onChange,
}: ConfigFieldProps) {
  const { typeDefinition } = input;
  const displayLabel = label ?? humanizeName(input.inputName);

  if (input.controlBinding !== null) {
    return (
      <div className="config-field config-field--bound">
        <div className="config-field-label-row">
          <label className="config-field-label">{displayLabel}</label>
          <span className="config-field-bound-note">
            {boundNote(input.controlBinding.projectionId, input.controlBinding.controlId)}
          </span>
        </div>
      </div>
    );
  }

  const isSet = isSetValue(value);
  const shown = isSet ? value : (input.graphDefaultValue ?? input.nodeDefaultValue);

  const isPoolOnly = typeDefinition.supportsPool && !typeDefinition.supportsEmbedded;
  const isBoth = typeDefinition.supportsPool && typeDefinition.supportsEmbedded;

  // The source in force: the stored entry's source when this level records one,
  // otherwise the type's default - a pool-only type resolves through a pool and
  // every other type through an embedded value. The recorded source stands on
  // its own: switching to the pool before picking an entry records the source
  // with no value yet, and that state must read back as the pool choice.
  const sourceInForce: string = source ?? (isPoolOnly ? "Pool" : "Embedded");
  const usingPool = sourceInForce === "Pool";

  const handleChange = (next: unknown) => {
    onChange(input.key, next, sourceInForce);
  };

  // Switching source changes what the value means - a pool entry id or an
  // embedded value - so the previous value is dropped and the field starts empty
  // in the new source.
  const handleSourceChange = (nextPool: boolean) => {
    onChange(input.key, null, nextPool ? "Pool" : "Embedded");
  };

  const hasError = issues.length > 0;

  // The unset control exists where this level holds a value and the caller
  // supplied a way to drop it. That is the instance-profile route to a marked
  // field; the form's `marked` is the union of this and a stream override.
  const canUnset = isSet && onUnset !== undefined;

  return (
    <div
      className={`config-field${marked ? " config-field--set" : ""}${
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

        {isBoth && (
          <Tooltip
            content="Choose where this value comes from: a pool entry, or a value entered here."
            side="top"
          >
            <label className="config-field-source">
              <input
                type="checkbox"
                checked={usingPool}
                onChange={(event) => handleSourceChange(event.target.checked)}
              />
              <span>From pool</span>
            </label>
          </Tooltip>
        )}

        {/* The level's own actions sit at the far end of the row, apart from the
            field controls that read left to right with the label. */}
        <div className="config-field-actions">
          {overridden && (
            <IconButton
              icon={Undo2}
              tooltip="Revert override"
              framed
              size={22}
              iconSize={12}
              onClick={onRevert}
            />
          )}

          {canUnset && (
            <IconButton
              icon={X}
              tooltip="Unset value - inherit from the level below"
              framed
              size={22}
              iconSize={12}
              onClick={onUnset}
            />
          )}
        </div>
      </div>

      {isBoth && usingPool ? (
        <PoolEntryPicker typeName={input.typeName} value={shown} onChange={handleChange} />
      ) : (
        <FieldWidget
          typeDefinition={typeDefinition}
          typeName={input.typeName}
          value={shown}
          onChange={handleChange}
        />
      )}
    </div>
  );
}
