// Formats an ISO-8601 timestamp as a chat-style label: "Oct 6 15:31".
// Local time, 24-hour clock, no year. Returns null for missing/invalid input
// so callers can omit the label.
export function formatMessageTime(iso: string | null): string | null {
  if (!iso) return null;

  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return null;

  const day = new Intl.DateTimeFormat("en-US", { month: "short" }).format(date);
  const dayOfMonth = date.getDate();
  const time = new Intl.DateTimeFormat("en-GB", {
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  }).format(date);

  return `${day} ${dayOfMonth} ${time}`;
}
