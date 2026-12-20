import { useState } from "react";
import { Button } from "../ui/Button";
import { MarkdownContent } from "../chat/MarkdownContent";
import { VariableNameInput } from "./VariableNameInput";

interface ScalarInputProps {
  widget: string;
  value: unknown;
  onChange: (value: unknown) => void;
  options?: string[] | null;
  disabled?: boolean;
}

// One member of a type's embedded value. The member declares its widget, so this
// renders whatever control that member needs and never learns which type it
// belongs to. It emits the member's value on its own; the caller assembles the
// members into the record the profile stores.
//
// Clearing a field emits undefined rather than an empty value: a member the author
// cleared is absent from the stored value, which is how the resolver reads it as
// unset. An empty string or a zero would be a value the author never chose.
export function ScalarInput({ widget, value, onChange, options, disabled }: ScalarInputProps) {
  switch (widget) {
    case "CheckBox":
      return <CheckBoxMember value={value} onChange={onChange} disabled={disabled} />;
    case "IntField":
      return <NumberMember value={value} step="1" onChange={onChange} disabled={disabled} />;
    case "FloatField":
      return <NumberMember value={value} step="0.1" onChange={onChange} disabled={disabled} />;
    case "MdBox":
      return <MarkdownMember value={value} onChange={onChange} disabled={disabled} />;
    case "VariableName":
      return <VariableNameInput value={value} onChange={onChange} />;
    case "Select":
      return <SelectMember value={value} options={options ?? []} onChange={onChange} disabled={disabled} />;
    case "TextField":
      return <TextFieldMember value={value} onChange={onChange} disabled={disabled} />;
    // "TextBox" and anything unrecognized renders as the text box.
    default:
      return <TextBoxMember value={value} onChange={onChange} disabled={disabled} />;
  }
}

interface MemberProps {
  value: unknown;
  onChange: (value: unknown) => void;
  disabled?: boolean;
}

// A text box member: a resizable plain-text box for a passage of text.
function TextBoxMember({ value, onChange, disabled }: MemberProps) {
  return (
    <textarea
      className="text-box"
      rows={3}
      value={readText(value)}
      disabled={disabled}
      onChange={(event) => onChange(clearedOr(event.target.value))}
    />
  );
}

// A text field member: a single-line input for a short name.
function TextFieldMember({ value, onChange, disabled }: MemberProps) {
  return (
    <input
      type="text"
      className="text-input"
      value={readText(value)}
      disabled={disabled}
      onChange={(event) => onChange(clearedOr(event.target.value))}
    />
  );
}

// A checkbox member. Its value is the boolean itself, not a wrapper.
function CheckBoxMember({ value, onChange, disabled }: MemberProps) {
  const checked = typeof value === "boolean" ? value : false;

  return (
    <label className="checkbox-input">
      <input
        type="checkbox"
        checked={checked}
        disabled={disabled}
        onChange={(e) => onChange(e.target.checked)}
      />
      <span className="checkbox-input-label">{checked ? "true" : "false"}</span>
    </label>
  );
}

interface NumberMemberProps extends MemberProps {
  step: string;
}

// A single-number member. An empty input clears the member, so the value reads as
// unset instead of as zero - a zero is a number the author never entered, and for
// a bound like a loop's maximum it would be a bound of zero.
function NumberMember({ value, step, onChange, disabled }: NumberMemberProps) {
  return (
    <input
      type="number"
      step={step}
      className="number-field-input"
      value={typeof value === "number" ? String(value) : ""}
      disabled={disabled}
      onChange={(event) => {
        const raw = event.target.value;
        onChange(raw.trim().length === 0 ? undefined : Number(raw));
      }}
    />
  );
}

interface SelectMemberProps extends MemberProps {
  options: string[];
}

// A fixed-choice member. The options come from the field declaration; the stored
// value is one of them. With no value yet, a placeholder row stands in until the
// author picks one.
function SelectMember({ value, options, onChange, disabled }: SelectMemberProps) {
  const current = typeof value === "string" ? value : "";

  return (
    <select
      className="select-input"
      value={current}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
    >
      {current === "" && <option value="">Select…</option>}
      {options.map((option) => (
        <option key={option} value={option}>
          {option}
        </option>
      ))}
    </select>
  );
}

// A markdown member: the rendered preview until the author enters edit mode.
//
// The toggle belongs to this control rather than to the field's label row, because
// this is the only widget with two modes. Owning it here means a compound type can
// carry a markdown member without the surface growing a field-level toggle that
// would mean nothing for the type's other members.
function MarkdownMember({ value, onChange, disabled }: MemberProps) {
  const [editing, setEditing] = useState(false);
  const text = readText(value);

  return (
    <div className="md-member">
      <div className="md-member__actions">
        <Button
          size="s"
          variant="ghost"
          disabled={disabled}
          onClick={() => setEditing((current) => !current)}
        >
          {editing ? "Done" : "Edit"}
        </Button>
      </div>

      {editing ? (
        <textarea
          className="md-input"
          rows={6}
          autoFocus
          value={text}
          disabled={disabled}
          onChange={(event) => onChange(clearedOr(event.target.value))}
        />
      ) : (
        <div className="md-input-rendered">
          {text.trim().length > 0 ? (
            <MarkdownContent text={text} />
          ) : (
            <span className="md-input-empty">No content.</span>
          )}
        </div>
      )}
    </div>
  );
}

// An emptied text input clears the member rather than storing an empty string.
function clearedOr(text: string): string | undefined {
  return text.length === 0 ? undefined : text;
}

// A text member's value. Anything that is not a string reads as empty, so a shape
// mismatch shows as an empty field rather than as "[object Object]".
function readText(value: unknown): string {
  return typeof value === "string" ? value : "";
}
