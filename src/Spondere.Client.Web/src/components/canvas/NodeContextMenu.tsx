import { useEffect, useRef, type CSSProperties } from "react";
import { Clipboard, Copy, Pencil, Trash2 } from "lucide-react";

interface NodeContextMenuProps {
  x: number;
  y: number;
  onRename: () => void;
  onCopy: () => void;
  onDuplicate: () => void;
  onDelete: () => void;
  // Rename is a single-node action; disabled when the menu acts on a
  // multi-selection (Copy/Duplicate/Delete all apply to the whole set).
  renameDisabled?: boolean;
  onClose: () => void;
}

// Roughly the menu's rendered size, used to flip it when it would open past the
// viewport edge (the same approach as React Flow's own context-menu example).
const MENU_WIDTH = 160;
const MENU_HEIGHT = 148;

// Canvas object menu. A positioned menu at the cursor, opened either by a
// node's onNodeContextMenu or by a right-click on a multi-selection, and
// closed on action or click-away. Emits intents only - the viewport decides
// what they target (single node or the selection). Plain div, following React
// Flow's documented context-menu pattern rather than a menu primitive, so
// positioning comes straight from the pointer coordinates.
export function NodeContextMenu({
  x,
  y,
  onRename,
  onCopy,
  onDuplicate,
  onDelete,
  renameDisabled = false,
  onClose,
}: NodeContextMenuProps) {
  const menuRef = useRef<HTMLDivElement>(null);

  // Dismiss on outside pointer-down or Escape. Pointer-down (not click) so a
  // press anywhere closes the menu before it can act elsewhere.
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

  const run = (action: () => void) => () => {
    action();
    onClose();
  };

  return (
    <div ref={menuRef} className="node-context-menu" style={style} role="menu">
      <button
        type="button"
        className="node-context-menu__item"
        role="menuitem"
        disabled={renameDisabled}
        title={renameDisabled ? "Rename works on a single node" : undefined}
        onClick={run(onRename)}
      >
        <Pencil size={12} />
        Rename
      </button>
      <button
        type="button"
        className="node-context-menu__item"
        role="menuitem"
        onClick={run(onCopy)}
      >
        <Clipboard size={12} />
        Copy
      </button>
      <button
        type="button"
        className="node-context-menu__item"
        role="menuitem"
        onClick={run(onDuplicate)}
      >
        <Copy size={12} />
        Duplicate
      </button>
      <button
        type="button"
        className="node-context-menu__item node-context-menu__item--danger"
        role="menuitem"
        onClick={run(onDelete)}
      >
        <Trash2 size={12} />
        Delete
      </button>
    </div>
  );
}
