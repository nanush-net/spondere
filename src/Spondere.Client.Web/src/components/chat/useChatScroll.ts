import { useCallback, useLayoutEffect, useRef, useState } from "react";
import type { RunTimeline } from "../../domain/timelineModel";

// Distance from the bottom (px) at or below which the view counts as following
// the stream. Following is derived from this geometry - never set by a command -
// so reaching the bottom by hand or via the jump control re-arms it.
const BOTTOM_THRESHOLD_PX = 24;

// Reserved blank area on the newest run, as a multiple of the pane height. Kept
// above 0.5 so the blank below a freshly sent message is more than half the
// pane: the view can then never rest at the bottom while an answer streams,
// which is what keeps following off and the jump control visible. The run grows
// past it only once content does, so a longer answer is never clipped.
const FILL_FACTOR = 0.6;

// Whether the stream has more content than fits the pane.
function hasOverflow(el: HTMLElement): boolean {
  return el.scrollHeight > el.clientHeight;
}

// The view follows the stream only when there is content below the fold to
// follow and the view sits at the bottom. A conversation that fits the pane has
// nothing to follow, so it never counts as following - which also keeps the jump
// control hidden when there is nowhere to jump.
function isFollowing(el: HTMLElement): boolean {
  if (!hasOverflow(el)) return false;
  return el.scrollHeight - el.scrollTop - el.clientHeight < BOTTOM_THRESHOLD_PX;
}

function scrollToBottom(el: HTMLElement, smooth: boolean): void {
  if (smooth) el.scrollTo({ top: el.scrollHeight, behavior: "smooth" });
  else el.scrollTop = el.scrollHeight;
}

export interface ChatScroll {
  scrollerRef: React.RefObject<HTMLDivElement | null>;
  following: boolean;
  // Content below the fold exists, so the jump control has somewhere to go.
  hasOverflow: boolean;
  onScroll: () => void;
  jumpToBottom: () => void;
  // Arm a reposition to the next run. Called on a user send; the effect below
  // consumes it when that run appears in the timeline.
  requestYank: () => void;
}

// Chat scroll behavior: position a freshly sent message at half the pane, hold
// the view while the answer streams, and follow the stream only from the
// bottom. The reserved blank area is the `chat-run--filling` class on the last
// run (ChatView) - this hook only measures the pane, detects new runs, and owns
// the scroll position.
//
// pendingSendCount is the number of optimistic (not yet projection-confirmed)
// user messages rendered below the timeline. When it grows and the view was
// following the stream, the view scrolls to the bottom so the pending bubble
// is visible; the run-based reposition below takes over once the projection
// push creates the real run.
export function useChatScroll(timeline: RunTimeline[], pendingSendCount: number): ChatScroll {
  const scrollerRef = useRef<HTMLDivElement | null>(null);
  const [following, setFollowing] = useState(true);
  const [overflowing, setOverflowing] = useState(false);
  const followingRef = useRef(true);
  const pendingYankRef = useRef(false);
  const lastRunIdRef = useRef<string | null>(null);

  // Set both the ref (read by the layout effect) and the state (drives the jump
  // control). The ref avoids re-running the effect when following flips.
  const applyFollowing = useCallback((value: boolean) => {
    followingRef.current = value;
    setFollowing(value);
  }, []);

  // Reserved-area height + overflow flag. Written to the element (not React
  // state) for the height so a resize never re-renders the message list.
  const measure = useCallback((el: HTMLElement) => {
    el.style.setProperty(
      "--chat-fill-min",
      `${el.clientHeight * FILL_FACTOR}px`,
    );
    setOverflowing(hasOverflow(el));
  }, []);

  // Keep the reserved-area height and the overflow flag in sync with the pane.
  useLayoutEffect(() => {
    const el = scrollerRef.current;
    if (!el) return;
    measure(el);
    const observer = new ResizeObserver(() => measure(el));
    observer.observe(el);
    return () => observer.disconnect();
  }, [measure]);

  const onScroll = useCallback(() => {
    const el = scrollerRef.current;
    if (!el) return;
    applyFollowing(isFollowing(el));
  }, [applyFollowing]);

  // A pending bubble grew the content below the fold. Scroll to the bottom
  // when the view was following; never move a view the user scrolled up.
  const prevPendingCountRef = useRef(pendingSendCount);
  useLayoutEffect(() => {
    const grew = pendingSendCount > prevPendingCountRef.current;
    prevPendingCountRef.current = pendingSendCount;
    const el = scrollerRef.current;
    if (!el) return;
    // The pending bubble grew the content; refresh the overflow flag and the
    // reserved-area height even when the view was not following.
    measure(el);
    if (!grew || !followingRef.current) return;
    el.scrollTop = el.scrollHeight;
  }, [pendingSendCount, measure]);

  // Smooth, so the view glides to the bottom rather than popping. Following
  // re-arms from geometry as the scroll lands at the bottom (no flag set here).
  const jumpToBottom = useCallback(() => {
    const el = scrollerRef.current;
    if (!el) return;
    scrollToBottom(el, true);
  }, []);

  const requestYank = useCallback(() => {
    pendingYankRef.current = true;
  }, []);

  // Runs per token (the timeline array identity changes on every push). A
  // user send repositions to half the pane and stops following; otherwise the
  // view moves only while following.
  useLayoutEffect(() => {
    const el = scrollerRef.current;
    if (!el) return;
    measure(el);

    const newest = timeline[timeline.length - 1];
    const newestId = newest ? newest.runId : null;

    if (newestId !== lastRunIdRef.current) {
      lastRunIdRef.current = newestId;

      if (pendingYankRef.current && newest) {
        pendingYankRef.current = false;
        const node = el.querySelector<HTMLElement>(
          `[data-run-id="${CSS.escape(newest.runId)}"]`,
        );
        if (node) {
          const top =
            node.getBoundingClientRect().top -
            el.getBoundingClientRect().top +
            el.scrollTop;
          const maxScroll = el.scrollHeight - el.clientHeight;
          el.scrollTop = Math.min(
            Math.max(top - el.clientHeight / 2, 0),
            maxScroll,
          );
          // The reserved area puts content below the fold, so the view is no
          // longer at the bottom: following ends here, by geometry.
          applyFollowing(isFollowing(el));
          return;
        }
      }
    }

    if (followingRef.current) scrollToBottom(el, false);
  }, [timeline, applyFollowing, measure]);

  return {
    scrollerRef,
    following,
    hasOverflow: overflowing,
    onScroll,
    jumpToBottom,
    requestYank,
  };
}
