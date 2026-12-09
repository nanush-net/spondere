import { useEffect, useRef, type CSSProperties } from "react";
import { Plus } from "lucide-react";

export interface PaneContextMenuProps {
  x: number;
  y: number;
  onAddNote: () => void;
  onClose: () => void;
}

// Roughly the menu's rendered size, used to flip it when it would open past the
// viewport edge (the same approach as the node context menu).
const MENU_WIDTH = 140;
const MENU_HEIGHT = 40;

// Pane context menu: opened by right-clicking empty canvas. One item - Add
// note. Styled and behaved like the node context menu (positioned at the
// pointer, closes on outside-pointer-down / Escape).
export function PaneContextMenu({ x, y, onAddNote, onClose }: PaneContextMenuProps) {
  const menuRef = useRef<HTMLDivElement>(null);

  // Dismiss on outside pointer-down or Escape, matching the node menu.
  useEffect(() => {
    const handlePointerDown = (event: PointerEvent) => {
      if (menuRef.current && !menuRef.current.contains(event.target as Node)) onClose();
    };
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") onClose();
    };
    window.addEventListener("pointerdown", handlePointerDown);
    window.addEventListener("keydown", handleKeyDown);
    return () => {
      window.removeEventListener("pointerdown", handlePointerDown);
      window.removeEventListener("keydown", handleKeyDown);
    };
  }, [onClose]);

  const flipLeft = x + MENU_WIDTH > window.innerWidth;
  const flipUp = y + MENU_HEIGHT > window.innerHeight;
  const style: CSSProperties = {
    position: "fixed",
    left: flipLeft ? undefined : x,
    right: flipLeft ? window.innerWidth - x : undefined,
    top: flipUp ? undefined : y,
    bottom: flipUp ? window.innerHeight - y : undefined,
  };

  return (
    <div ref={menuRef} className="node-context-menu" style={style} role="menu">
      <button
        type="button"
        className="node-context-menu__item"
        role="menuitem"
        onClick={() => {
          onAddNote();
          onClose();
        }}
      >
        <Plus size={12} />
        Add note
      </button>
    </div>
  );
}
