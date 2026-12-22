import { useRoster } from "../../queries/useRoster";
import { useStreamStatus } from "../../queries/useStreamStatus";

// The unread indicator: a dot on a stream's outer tab while the stream holds
// a finished run the user has not seen. The flag lives on the stream entity
// (the server owns it), so the dot reads the roster entry; a failed run paints
// the dot red. Subscribes to both caches itself, so it updates without
// re-rendering the layout.
export function UnreadDot({ streamId }: { streamId: string }) {
  const { data: roster } = useRoster();
  const status = useStreamStatus(streamId);
  const unread = roster?.streams.find((s) => s.id === streamId)?.unread ?? false;
  if (!unread) return null;
  const failed = status === "Aborted";
  return (
    <span
      className={failed ? "viewport-tab-unread viewport-tab-unread--aborted" : "viewport-tab-unread"}
      aria-label={failed ? "Run failed" : "Unread"}
    />
  );
}
