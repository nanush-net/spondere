import { useEffect, useRef, useState, type ComponentType, type KeyboardEvent } from "react";
import { MoreHorizontal } from "lucide-react";
import { IconButton } from "./IconButton";
import { cx } from "../../lib/cx";

export interface OverflowMenuItem {
  label: string;
  icon?: ComponentType<{ size?: number }>;
  danger?: boolean;
  onSelect: () => void;
}

interface OverflowMenuProps {
  // The actions the menu offers, in render order.
  items: OverflowMenuItem[];
  // Accessible name for the trigger button.
  label?: string;
}

// The "..." menu: a trigger button and a popover panel anchored to its bottom
// end. Closes on outside click, Escape, or item selection; focus returns to
// the trigger. Arrow keys move between items, Enter activates; Home and End
// jump to the ends.
export function OverflowMenu({ items, label = "More actions" }: OverflowMenuProps) {
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLSpanElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const itemRefs = useRef<(HTMLButtonElement | null)[]>([]);

  // Outside click and Escape close; focus returns to the trigger so keyboard
  // users land where they started.
  useEffect(() => {
    if (!open) return;

    const onPointerDown = (event: MouseEvent) => {
      if (rootRef.current?.contains(event.target as Node)) return;
      setOpen(false);
    };
    const onKeyDown = (event: globalThis.KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.stopPropagation();
      setOpen(false);
      triggerRef.current?.querySelector("button")?.focus();
    };

    document.addEventListener("mousedown", onPointerDown);
    document.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("mousedown", onPointerDown);
      document.removeEventListener("keydown", onKeyDown);
    };
  }, [open]);

  // Focus the first item when the menu opens so the keyboard path starts
  // inside the menu, not back on the trigger.
  useEffect(() => {
    if (open) itemRefs.current[0]?.focus();
  }, [open]);

  const onItemsKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const count = items.length;
    if (count === 0) return;

    const current = itemRefs.current.findIndex((el) => el === document.activeElement);
    const focusAt = (index: number) => itemRefs.current[(index + count) % count]?.focus();

    switch (event.key) {
      case "ArrowDown":
        event.preventDefault();
        focusAt(current < 0 ? 0 : current + 1);
        break;
      case "ArrowUp":
        event.preventDefault();
        focusAt(current < 0 ? count - 1 : current - 1);
        break;
      case "Home":
        event.preventDefault();
        focusAt(0);
        break;
      case "End":
        event.preventDefault();
        focusAt(count - 1);
        break;
    }
  };

  return (
    <span ref={rootRef} className="overflow-menu">
      <span ref={triggerRef}>
        <IconButton
          icon={MoreHorizontal}
          tooltip={label}
          size={20}
          iconSize={14}
          active={open}
          onClick={() => setOpen((value) => !value)}
        />
      </span>
      {open && (
        <div className="overflow-menu-panel" role="menu" onKeyDown={onItemsKeyDown}>
          {items.map((item, index) => {
            const Icon = item.icon;
            return (
              <button
                key={item.label}
                ref={(el) => {
                  itemRefs.current[index] = el;
                }}
                type="button"
                role="menuitem"
                className={cx("overflow-menu-item", item.danger && "overflow-menu-item--danger")}
                onClick={() => {
                  setOpen(false);
                  item.onSelect();
                }}
              >
                {Icon && <Icon size={13} />}
                <span>{item.label}</span>
              </button>
            );
          })}
        </div>
      )}
    </span>
  );
}
