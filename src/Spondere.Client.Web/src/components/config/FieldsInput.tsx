import { useEffect, useState } from "react";
import { ScalarInput } from "./ScalarInput";
import { LabeledField } from "./LabeledField";
import { TriStateToggle } from "./TriStateToggle";
import { humanizeName } from "../../lib/humanize";
import type { EmbeddedFieldDto } from "../../types/config";

interface FieldsInputProps {
  fields: EmbeddedFieldDto[];
  value: unknown;
  onChange: (value: unknown) => void;
}

// A type's embedded value: one control per member the type declares. The record it
// emits carries the same keys the C# record serializes to, so the profile value
// matches the contract the resolver reads.
//
// One label per field. A value with several members labels each one, because the
// member name is the only thing that says which part of the record a control writes.
// A value with a single member carries no member label: the surface already names
// the input above the whole control, and the member name would say the same thing
// twice - for a boolean constant both are literally "value". The surface's name is
// also the more useful of the two, naming the input ("System Prompt") rather than its
// single member ("Text").
//
// An empty member is omitted from the record rather than written as a default, so
// a member the author left alone stays unset all the way to the resolver. When
// every member is empty the whole value is undefined - the value is absent, not an
// empty record, because an empty record would deserialize to a record of defaults
// and read as an author's choice.
//
// An optional member renders with an enable toggle at the far edge of its label
// row, where the node inspector puts a field's badges. Unchecking it deletes the
// key, so the provider decides. A boolean optional renders as a single tri-state
// control (unset / off / on) instead of a toggle next to a checkbox.
export function FieldsInput({ fields, value, onChange }: FieldsInputProps) {
  const record = readRecord(value);
  const labelled = fields.length > 1;

  const update = (key: string, memberValue: unknown) => {
    const next: Record<string, unknown> = { ...record };
    if (memberValue === undefined) delete next[key];
    else next[key] = memberValue;

    onChange(Object.keys(next).length === 0 ? undefined : next);
  };

  return (
    <div className="fields-input">
      {fields.map((field) => (
        // Not a label element: a member can hold a button (the markdown member's
        // edit toggle), and a button inside a label is both invalid markup and a
        // click that also activates the label. The checkbox member wraps its own
        // input in a label, so it stays clickable.
        <MemberField
          key={field.key}
          field={field}
          label={labelled ? humanizeName(field.key) : undefined}
          value={record[field.key]}
          present={field.key in record}
          onChange={(memberValue) => update(field.key, memberValue)}
        />
      ))}
    </div>
  );
}

interface MemberFieldProps {
  field: EmbeddedFieldDto;
  label?: string;
  value: unknown;
  present: boolean;
  onChange: (value: unknown) => void;
}

// One member: its label row and its control. An optional non-boolean member carries
// its enable checkbox at the far edge of the label row; everything else renders the
// control alone.
//
// Presence of the key is the source of truth for "enabled", but a member can be
// enabled before it holds a value (there is no neutral value for a number), so the
// toggle keeps a local enabled state that resyncs whenever the key appears or
// disappears.
function MemberField({ field, label, value, present, onChange }: MemberFieldProps) {
  const [enabled, setEnabled] = useState(present);

  useEffect(() => {
    setEnabled(present);
  }, [present]);

  if (field.optional && field.widget === "CheckBox") {
    return (
      <LabeledField label={label}>
        <TriStateToggle
          value={typeof value === "boolean" ? value : undefined}
          onChange={onChange}
        />
      </LabeledField>
    );
  }

  if (!field.optional) {
    return (
      <LabeledField label={label}>
        <ScalarInput
          widget={field.widget}
          value={value}
          options={field.selectOptions}
          onChange={onChange}
        />
      </LabeledField>
    );
  }

  const shown = present || enabled;

  const toggle = (checked: boolean) => {
    setEnabled(checked);
    if (!checked) {
      onChange(undefined);
      return;
    }
    if (field.widget === "Select" && field.selectOptions?.length) {
      onChange(field.selectOptions[0]);
    }
  };

  return (
    <LabeledField
      label={label}
      accessory={
        <input
          type="checkbox"
          className="optional-member__enable"
          checked={shown}
          aria-label="Enable member"
          onChange={(event) => toggle(event.target.checked)}
        />
      }
    >
      <ScalarInput
        widget={field.widget}
        value={value}
        options={field.selectOptions}
        disabled={!shown}
        onChange={onChange}
      />
    </LabeledField>
  );
}

// Reads the stored value as a plain record. Anything that is not an object reads
// as empty, so a value of the wrong shape shows as blank fields rather than
// crashing the surface.
function readRecord(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) return {};
  return value as Record<string, unknown>;
}
