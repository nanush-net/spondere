import type { ReactNode } from "react";

interface LabeledFieldProps {
  // The field's name. Absent when the field's own row already carries it.
  label?: ReactNode;
  // What sits beside the name: a badge saying how the value reaches the run.
  // Beside the name rather than over the control, so it annotates the field
  // instead of competing with the value for the reader's attention.
  accessory?: ReactNode;
  children: ReactNode;
}

// A field's label above the control it names.
//
// The one arrangement every field uses - in the node inspector, in the config
// page, and inside a compound value - so a set of fields lines up and reads the
// same wherever it appears. The name sits directly above its control, and the pair
// is one unit separated from the next field by the container's gap.
//
// The label is optional only because a surface may already name the value above
// the whole control, as the config page does for the input it renders. A field that
// names a member always carries the member's name.
export function LabeledField({ label, accessory, children }: LabeledFieldProps) {
  return (
    <div className="labeled-field">
      {(label !== undefined || accessory !== undefined) && (
        <div className="labeled-field__head">
          {label !== undefined && <span className="labeled-field__label">{label}</span>}
          {accessory}
        </div>
      )}
      {children}
    </div>
  );
}
