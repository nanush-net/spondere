import { useState } from "react";
import {
  Popover,
  PopoverContent,
  PopoverPortal,
  PopoverTrigger,
} from "@radix-ui/react-popover";
import { DayPicker, type DateRange } from "react-day-picker";
import { CalendarDays, X } from "lucide-react";
import { dateOf, isoDateOf, type EventDateRange, type IsoDate } from "./eventFilter";

interface DateRangeFieldProps {
  value: EventDateRange | null;
  onChange: (next: EventDateRange | null) => void;
}

const dayFormatter = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
});

// The date filter: one day, or a range of days. Two clicks pick a range and the
// same day twice picks a single day, which is what leaves the hour field something
// to narrow.
export function DateRangeField({ value, onChange }: DateRangeFieldProps) {
  const [open, setOpen] = useState(false);

  const selected = toDateRange(value);

  const handleSelect = (range: DateRange | undefined) => {
    if (!range?.from) {
      onChange(null);
      return;
    }

    const from = isoDateOf(range.from);
    const to = range.to ? isoDateOf(range.to) : null;
    onChange({ from, to: to === from ? null : to });

    if (range.to) setOpen(false);
  };

  return (
    <div className="labeled-field event-filter-date">
      <span className="labeled-field__label">Date</span>

      <div className="event-filter-date-control">
        <Popover open={open} onOpenChange={setOpen}>
          <PopoverTrigger asChild>
            <button
              type="button"
              className="event-filter-date-trigger"
              aria-label="Filter by date"
            >
              <CalendarDays size={11} aria-hidden="true" />
              <span className={value ? "event-filter-date-value" : "event-filter-date-empty"}>
                {formatDateRange(value)}
              </span>
            </button>
          </PopoverTrigger>

          {/* Portalled: the list's overflow would clip a calendar anchored inside it. */}
          <PopoverPortal>
            <PopoverContent className="event-filter-calendar" align="start" sideOffset={4}>
              <DayPicker mode="range" selected={selected} onSelect={handleSelect} showOutsideDays />
            </PopoverContent>
          </PopoverPortal>
        </Popover>

        {value && (
          <button
            type="button"
            className="event-filter-clear-one"
            onClick={() => onChange(null)}
            aria-label="Clear the date filter"
          >
            <X size={10} />
          </button>
        )}
      </div>
    </div>
  );
}

// The picker's `to` is optional, which is exactly a single day.
function toDateRange(value: EventDateRange | null): DateRange | undefined {
  if (value === null) return undefined;

  const from = dateOf(value.from) ?? undefined;
  const to = value.to === null ? undefined : (dateOf(value.to) ?? undefined);

  return { from, to };
}

function formatDateRange(value: EventDateRange | null): string {
  if (value === null) return "Any date";

  const from = formatDay(value.from);
  if (value.to === null) return from;

  return `${from} – ${formatDay(value.to)}`;
}

function formatDay(date: IsoDate): string {
  const day = dateOf(date);

  return day === null ? date : dayFormatter.format(day);
}
