// The tail of an id, for display. Ids arrive full length (GUIDs, node ids), and
// a row that printed them whole would be unreadable and would hide the part that
// distinguishes one row from the next. The last four characters are what the eye
// compares, so that is what a surface shows; the full value stays reachable as
// the element's title.
const VISIBLE_ID_LENGTH = 4;

// The last four characters of an id, marked as truncated. Returns an empty string
// for a missing id, so a caller can render the result without a further check.
export function truncateId(id: string | null | undefined): string {
  if (!id) return "";
  if (id.length <= VISIBLE_ID_LENGTH) return id;
  return `…${id.slice(-VISIBLE_ID_LENGTH)}`;
}
