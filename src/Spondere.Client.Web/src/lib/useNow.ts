import { useEffect, useState } from "react";

// The current time, re-read on an interval, so anything derived from it (a
// stream row's age label) ages on its own instead of freezing at mount. One
// interval per mounted caller: at a one-minute tick the per-row cost is
// negligible, and a shared ticker would need a provider above every pane that
// renders a label.
export function useNow(intervalMs = 60_000): number {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), intervalMs);
    return () => window.clearInterval(timer);
  }, [intervalMs]);

  return now;
}
