import { useEffect, useRef, useState, type ComponentType, type KeyboardEvent } from "react";
import { Check, MoreHorizontal } from "lucide-react";
import { IconButton } from "./IconButton";
import { cx } from "../../lib/cx";

export interface OverflowMenuItem {
  label: string;
  icon?: ComponentType<{ size?: number }>;
  danger?: boolean;
  // Renders a trailing check mark. For menus whose items are a set of mutually
  // exclusive choices (e.g. the theme picker), not for actions.
  checked?: boolean;
  onSelect: () => void;
}

interface OverflowMenuProps {
  // The actions the menu offers, in render order.
  items: OverflowMenuItem[];
  // Accessible name for the trigger button.
  label?: string;
  // Trigger glyph. Defaults to the ellipsis.
  triggerIcon?: ComponentType<{ size?: number }>;
  // Called each time the menu opens. Use for menus whose items are read from a source that can change behind the app's back.
  onOpen?: () => void;
}

// The "..." menu: a trigger button and a popover panel anchored to its bottom
// end. Closes on outside click, Escape, or item selection; focus returns to
// the trigger. Arrow keys move between items, Enter activates; Home and End
// jump to the ends.
export function OverflowMenu({ items, label = "More actions", triggerIcon: TriggerIcon = MoreHorizontal, onOpen }: OverflowMenuProps) {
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
          icon={TriggerIcon}
          tooltip={label}
          size={20}
          iconSize={14}
          active={open}
          onClick={() => {
            if (!open) onOpen?.();
            setOpen((value) => !value);
          }}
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
                {item.checked && <Check size={13} className="overflow-menu-check" aria-hidden="true" />}
              </button>
            );
          })}
        </div>
      )}
    </span>
  );
}
