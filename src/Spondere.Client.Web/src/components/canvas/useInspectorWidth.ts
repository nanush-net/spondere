import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";

// Left-edge resize for a docked inspector pane. Width grows as the pointer
// moves left, so the delta is the negated horizontal travel; clamped to the
// bounds. Both inspectors (node and note) resize the same way.
export function useInspectorWidth(defaultWidth: number, minWidth: number, maxWidth: number) {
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
    const onMove = (move: PointerEvent) => {
      const next = startWidth - (move.clientX - startX);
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
