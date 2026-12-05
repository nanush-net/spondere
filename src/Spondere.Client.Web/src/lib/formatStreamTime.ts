// The stream row's age label: "just now" under a minute, "5 min" under an
// hour, "12 hrs" under a day, and the shortened date ("Nov 15") past that.
// Local time, en-US short month, no year. The caller passes the current time,
// so the label ages with the caller's ticker rather than at render (a row that
// never re-renders would otherwise freeze its label). Null for missing or
// unparseable input so callers omit the label.

const MINUTE_MS = 60_000;
const HOUR_MS = 60 * MINUTE_MS;
const DAY_MS = 24 * HOUR_MS;

const monthFormatter = new Intl.DateTimeFormat("en-US", { month: "short" });

export function formatStreamTime(iso: string | null, now: number): string | null {
  if (!iso) return null;

  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return null;

  // A timestamp ahead of the clock is clock skew, not a future event: it reads
  // as the most recent one rather than as a negative age.
  const elapsed = now - date.getTime();

  if (elapsed < MINUTE_MS) return "just now";
  if (elapsed < HOUR_MS) return `${Math.floor(elapsed / MINUTE_MS)} min`;
  if (elapsed < DAY_MS) return `${Math.floor(elapsed / HOUR_MS)} hrs`;

  return `${monthFormatter.format(date)} ${date.getDate()}`;
}
