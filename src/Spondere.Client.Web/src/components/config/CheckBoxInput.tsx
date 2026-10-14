interface CheckBoxInputProps {
  value: unknown;
  onChange: (value: unknown) => void;
}

// Boolean flag input (D-UI-019: bool -> checkbox). Reads the BoolFlag's
// serialized shape ({ value }) and emits the same shape so the profile value
// matches the C# contract (ConfigResolver reads the record). No edit toggle -
// a checkbox is always directly editable.
export function CheckBoxInput({ value, onChange }: CheckBoxInputProps) {
  const checked = readValue(value);

  return (
    <label className="checkbox-input">
      <input
        type="checkbox"
        checked={checked}
        onChange={(e) => onChange({ value: e.target.checked })}
      />
      <span className="checkbox-input-label">{checked ? "true" : "false"}</span>
    </label>
  );
}

// Reads the flag from the C# BoolFlag's serialized shape ({ value }). The
// profile value is stored verbatim, so its key must match the C# contract.
function readValue(value: unknown): boolean {
  if (value && typeof value === "object" && "value" in value) {
    const flag = (value as { value: unknown }).value;
    return typeof flag === "boolean" ? flag : false;
  }
  return false;
}
