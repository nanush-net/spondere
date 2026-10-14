interface NumberFieldsInputProps {
  value: unknown;
  onChange: (value: unknown) => void;
}

interface Params {
  temperature?: number;
  max_tokens?: number;
}

// Compound numeric input for InferenceParameters (the only compound free-form
// type in alpha). Renders the type's known numeric fields and emits the
// InferenceParameters shape ({ temperature, max_tokens }) so the profile value
// matches the C# contract (ConfigResolver reads the record). Clearing a field
// omits it, so the resolver leaves it null.
export function NumberFieldsInput({ value, onChange }: NumberFieldsInputProps) {
  const params = readParams(value);

  const update = (field: keyof Params, raw: string) => {
    const next: Params = { ...params };
    if (raw.trim() === "") delete next[field];
    else next[field] = Number(raw);
    onChange(next);
  };

  return (
    <div className="number-fields-input">
      <label className="number-field">
        <span className="number-field-label">Temperature</span>
        <input
          type="number"
          step="0.1"
          className="number-field-input"
          value={params.temperature ?? ""}
          onChange={(e) => update("temperature", e.target.value)}
        />
      </label>
      <label className="number-field">
        <span className="number-field-label">Max tokens</span>
        <input
          type="number"
          step="1"
          className="number-field-input"
          value={params.max_tokens ?? ""}
          onChange={(e) => update("max_tokens", e.target.value)}
        />
      </label>
    </div>
  );
}

// Reads the numeric fields from the InferenceParameters serialized shape. Only
// numeric values are kept; the shape is snake_case (the C# record's keys).
function readParams(value: unknown): Params {
  if (!value || typeof value !== "object") return {};

  const source = value as Record<string, unknown>;
  const params: Params = {};
  if (typeof source.temperature === "number") params.temperature = source.temperature;
  if (typeof source.max_tokens === "number") params.max_tokens = source.max_tokens;
  return params;
}
