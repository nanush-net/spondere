import { useState } from "react";
import { X } from "lucide-react";
import { DateRangeField } from "./DateRangeField";
import { HourRangeField } from "./HourRangeField";
import {
  EMPTY_EVENT_FILTER,
  isEventFilterEmpty,
  parseClockMinutes,
  type EventFilter,
} from "./eventFilter";

interface EventFilterBarProps {
  filter: EventFilter;
  onChange: (next: EventFilter) => void;
}

// The pane's filter row. The hour fields keep their own text rather than reading it
// back from the filter, because half-typed text is not yet something the tape can be
// asked for; the filter carries the parsed range.
export function EventFilterBar({ filter, onChange }: EventFilterBarProps) {
  const [hourFrom, setHourFrom] = useState("");
  const [hourTo, setHourTo] = useState("");

  const updateHours = (next: { from: string; to: string }) => {
    setHourFrom(next.from);
    setHourTo(next.to);
    onChange({ ...filter, hourRange: readHourRange(next.from, next.to) });
  };

  const clear = () => {
    setHourFrom("");
    setHourTo("");
    onChange(EMPTY_EVENT_FILTER);
  };

  return (
    <div className="events-filter-bar">
      <FilterTextField
        label="Event"
        placeholder="Any, comma-separated"
        value={filter.eventName}
        onChange={(eventName) => onChange({ ...filter, eventName })}
      />
      <FilterTextField
        label="Node name"
        placeholder="Any, comma-separated"
        value={filter.nodeName}
        onChange={(nodeName) => onChange({ ...filter, nodeName })}
      />
      <FilterTextField
        label="Node type"
        placeholder="Any, comma-separated"
        value={filter.nodeType}
        onChange={(nodeType) => onChange({ ...filter, nodeType })}
      />
      <FilterTextField
        label="Seq"
        placeholder="e.g. 12-20, 22"
        value={filter.seq}
        onChange={(seq) => onChange({ ...filter, seq })}
      />

      <DateRangeField
        value={filter.dateRange}
        onChange={(dateRange) => {
          // The hour range narrows one day, so anything else clears it, text and all.
          const keepsHours = dateRange !== null && dateRange.to === null;
          if (!keepsHours) {
            setHourFrom("");
            setHourTo("");
          }

          onChange({
            ...filter,
            dateRange,
            hourRange: keepsHours ? filter.hourRange : null,
          });
        }}
      />

      <HourRangeField
        from={hourFrom}
        to={hourTo}
        enabled={filter.dateRange !== null && filter.dateRange.to === null}
        onChange={updateHours}
      />

      {!isEventFilterEmpty(filter) && (
        <button type="button" className="event-filter-clear-all" onClick={clear}>
          <X size={10} aria-hidden="true" />
          Clear
        </button>
      )}
    </div>
  );
}

interface FilterTextFieldProps {
  label: string;
  placeholder: string;
  value: string;
  onChange: (next: string) => void;
}

function FilterTextField({ label, placeholder, value, onChange }: FilterTextFieldProps) {
  return (
    <label className="labeled-field event-filter-text">
      <span className="labeled-field__label">{label}</span>
      <input
        type="text"
        className="text-input text-input--single"
        value={value}
        placeholder={placeholder}
        onChange={(event) => onChange(event.target.value)}
      />
    </label>
  );
}

// Null while the text asks for nothing: unfinished or malformed text asks for
// nothing, and the date filter still narrows the day.
function readHourRange(from: string, to: string): EventFilter["hourRange"] {
  const fromMinutes = parseClockMinutes(from);
  const toMinutes = parseClockMinutes(to);

  if (fromMinutes === null || toMinutes === null || fromMinutes > toMinutes) return null;

  return { fromMinutes, toMinutes };
}
