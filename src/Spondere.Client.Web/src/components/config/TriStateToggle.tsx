interface TriStateToggleProps {
  value: boolean | undefined;
  onChange: (value: boolean | undefined) => void;
}

const OPTIONS: { label: string; value: boolean | undefined }[] = [
  { label: "Unset", value: undefined },
  { label: "Off", value: false },
  { label: "On", value: true },
];

// A three-state control for an optional boolean member: unset (the provider decides),
// off, on. One control instead of an enable checkbox plus a value checkbox.
export function TriStateToggle({ value, onChange }: TriStateToggleProps) {
  return (
    <div className="tri-state-toggle" role="group">
      {OPTIONS.map((option) => {
        const active = option.value === value;
        return (
          <button
            key={option.label}
            type="button"
            className={active ? "tri-state-toggle__option tri-state-toggle__option--active" : "tri-state-toggle__option"}
            aria-pressed={active}
            onClick={() => onChange(option.value)}
          >
            {option.label}
          </button>
        );
      })}
    </div>
  );
}
