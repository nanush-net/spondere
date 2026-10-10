import type { ComponentType, CSSProperties } from "react";
import { Tooltip } from "./Tooltip";
import { cx } from "../../lib/cx";

interface IconButtonProps {
  icon: ComponentType<{ size?: number }>;
  tooltip: string; // hover hint, and the accessible name
  onClick?: () => void;
  tooltipSide?: "top" | "right" | "bottom" | "left";
  framed?: boolean; // 1px hairline border
  active?: boolean; // toggle state; omit for a plain action
  disabled?: boolean;
  size?: number; // box size, px
  iconSize?: number; // glyph size, px
  className?: string; // layout escape (e.g. margin-left: auto)
}

// The shared icon button: a square cell holding one glyph, with a tooltip.
// Wraps the shared Tooltip (callers never compose either primitive) and derives
// the accessible name from the tooltip. `active` is tri-state: omit it for a
// plain action; pass it for a toggle (renders aria-pressed).
export function IconButton({
  icon: Icon,
  tooltip,
  onClick,
  tooltipSide = "top",
  framed = false,
  active,
  disabled = false,
  size = 24,
  iconSize = 14,
  className,
}: IconButtonProps) {
  return (
    <Tooltip content={tooltip} side={tooltipSide}>
      <button
        type="button"
        className={cx(
          "icon-button",
          framed && "icon-button--framed",
          active && "icon-button--active",
          className,
        )}
        style={{ "--icon-button-size": `${size}px` } as CSSProperties}
        onClick={onClick}
        disabled={disabled}
        aria-label={tooltip}
        aria-pressed={active === undefined ? undefined : active}
      >
        <Icon size={iconSize} />
      </button>
    </Tooltip>
  );
}
