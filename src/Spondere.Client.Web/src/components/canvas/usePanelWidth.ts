import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";

// Docked-pane resize for a side panel. The pane grows toward its docked side's
// opposite edge: a left-docked pane (handle on its right edge) widens as the
// pointer moves right; a right-docked pane (handle on its left edge) widens as
// the pointer moves left. Clamped to the bounds. The node inspector and the
// node palette both resize the same way.
export function usePanelWidth(
  defaultWidth: number,
  minWidth: number,
  maxWidth: number,
  edge: "left" | "right",
) {
  const [width, setWidth] = useState(defaultWidth);
  const resizeCleanupRef = useRef<(() => void) | null>(null);

  // Remove any in-flight resize listeners on unmount (tab switch mid-drag).
  useEffect(() => {
    return () => {
      resizeCleanupRef.current?.();
    };
  }, []);

  const startResize = (event: ReactPointerEvent<HTMLDivElement>) => {
    event.preventDefault();
    const startX = event.clientX;
    const startWidth = width;
    const sign = edge === "right" ? 1 : -1;
    const onMove = (move: PointerEvent) => {
      const next = startWidth + sign * (move.clientX - startX);
      setWidth(Math.min(maxWidth, Math.max(minWidth, next)));
    };
    const onUp = () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      resizeCleanupRef.current = null;
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    resizeCleanupRef.current = onUp;
  };

  return { width, startResize };
}
