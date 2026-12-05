import { parseClockMinutes, readClockFieldState } from "./eventFilter";

interface HourRangeFieldProps {
  from: string;
  to: string;
  // The hour range narrows one day, so it is disabled while the date spans several
  // or names none.
  enabled: boolean;
  onChange: (next: { from: string; to: string }) => void;
}

// The hour filter: a range within one day, on the 24-hour clock. The text is free
// and each field reports its own state, so unfinished text is not flagged as a
// mistake. A range that ends before it starts is flagged rather than swapped.
export function HourRangeField({ from, to, enabled, onChange }: HourRangeFieldProps) {
  const fromMinutes = parseClockMinutes(from);
  const toMinutes = parseClockMinutes(to);
  const reversed = fromMinutes !== null && toMinutes !== null && fromMinutes > toMinutes;

  const hint = enabled ? undefined : "Pick a single date to filter by hour";

  return (
    <div className="labeled-field event-filter-hours" title={hint}>
      <span className="labeled-field__label">Hour</span>

      <div className="event-filter-hours-control">
        <HourInput
          label="Hour from"
          value={from}
          disabled={!enabled}
          invalid={readClockFieldState(from) === "invalid" || reversed}
          onChange={(next) => onChange({ from: next, to })}
        />

        <span className="event-filter-hours-separator" aria-hidden="true">
          –
        </span>

        <HourInput
          label="Hour to"
          value={to}
          disabled={!enabled}
          invalid={readClockFieldState(to) === "invalid" || reversed}
          onChange={(next) => onChange({ from, to: next })}
        />
      </div>
    </div>
  );
}

interface HourInputProps {
  label: string;
  value: string;
  disabled: boolean;
  invalid: boolean;
  onChange: (next: string) => void;
}

function HourInput({ label, value, disabled, invalid, onChange }: HourInputProps) {
  return (
    <input
      type="text"
      className={`text-input text-input--single event-filter-hour${invalid ? " event-filter-hour--invalid" : ""}`}
      value={value}
      placeholder="00:00"
      disabled={disabled}
      aria-label={label}
      aria-invalid={invalid}
      inputMode="numeric"
      onChange={(event) => onChange(event.target.value)}
    />
  );
}
