import { useLayoutEffect, useRef, type RefObject } from "react";

// A row this close to the top counts as the top, where the pane follows arrivals
// instead of holding a row still. Sub-pixel positions sit just above zero.
const TOP_BAND = 1;

interface ScrollAnchor {
  // The row's key: an event's seq, which the stream never reuses.
  key: string;
  // Its position at capture, for a key the window has evicted.
  index: number;
  // Its top edge in pixels, from the list's top edge.
  offset: number;
}

// Holds the row a reader is looking at in place while newer rows insert above it.
// At the top of the list the pane follows the arrivals instead, which is the point
// of reading newest first.
//
// The correction runs in a layout effect, so the reader never sees the list move
// and move back. The row count is the projection's window, so finding the anchor
// costs at most one pass over that window.
export function useEventScrollAnchor(
  listRef: RefObject<HTMLDivElement | null>,
  rowKeys: readonly string[],
): void {
  const anchorRef = useRef<ScrollAnchor | null>(null);
  const keysRef = useRef<readonly string[]>(rowKeys);

  // One listener for the life of the list: the keys are read through a ref, so an
  // arrival does not re-subscribe.
  useLayoutEffect(() => {
    const list = listRef.current;
    if (!list) return;

    const capture = () => {
      anchorRef.current = readAnchor(list, keysRef.current);
    };

    capture();
    list.addEventListener("scroll", capture, { passive: true });
    return () => list.removeEventListener("scroll", capture);
  }, [listRef]);

  useLayoutEffect(() => {
    keysRef.current = rowKeys;

    const list = listRef.current;
    const anchor = anchorRef.current;
    if (!list || !anchor || rowKeys.length === 0) return;

    const rows = list.children;
    if (rows.length === 0) return;

    const target = findAnchorRow(rows, rowKeys, anchor);
    if (!target) return;

    const drift = target.getBoundingClientRect().top - list.getBoundingClientRect().top - anchor.offset;
    if (drift !== 0) list.scrollTop += drift;
  }, [listRef, rowKeys]);
}

// Null at the top, where the reader wants to follow arrivals.
//
// The first row whose bottom edge is still below the list's top edge is the one
// under the reader's eye.
function readAnchor(
  list: HTMLDivElement,
  rowKeys: readonly string[],
): ScrollAnchor | null {
  if (list.scrollTop <= TOP_BAND) return null;

  const listTop = list.getBoundingClientRect().top;
  const rows = list.children;

  for (let index = 0; index < rows.length && index < rowKeys.length; index++) {
    const rect = rows[index].getBoundingClientRect();
    if (rect.bottom > listTop)
      return { key: rowKeys[index], index, offset: rect.top - listTop };
  }

  return null;
}

// A key that is gone was evicted by the window, which drops from the oldest end and
// so from the bottom of this list. The nearest surviving row is held instead.
function findAnchorRow(
  rows: HTMLCollection,
  rowKeys: readonly string[],
  anchor: ScrollAnchor,
): Element | null {
  const index = rowKeys.indexOf(anchor.key);
  if (index >= 0) return rows[index] ?? null;

  return rows[Math.min(anchor.index, rows.length - 1)] ?? null;
}
