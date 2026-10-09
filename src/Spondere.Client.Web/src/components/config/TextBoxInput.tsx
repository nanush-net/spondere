interface TextBoxInputProps {
  value: unknown;
  onChange: (value: unknown) => void;
}

// Plain text input - the CLR-default widget for a string (D-UI-019). Unlike
// SystemPromptInput this has no markdown preview and no edit toggle: it is a
// bare textarea, always editable.
export function TextBoxInput({ value, onChange }: TextBoxInputProps) {
  const text = typeof value === "string" ? value : "";

  return (
    <textarea
      className="text-input"
      rows={3}
      value={text}
      onChange={(e) => onChange(e.target.value)}
    />
  );
}
