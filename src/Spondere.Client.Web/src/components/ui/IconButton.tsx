import { useState, type ComponentType, type CSSProperties } from "react";
import { Tooltip } from "./Tooltip";
import { cx } from "../../lib/cx";

interface IconButtonProps {
  icon: ComponentType<{ size?: number }>;
  // Glyph shown while hovered or focused, in place of `icon`. For a control
  // whose meaning flips on hover (power on -> power off). Omit to keep `icon`.
  hoverIcon?: ComponentType<{ size?: number }>;
  tooltip: string; // hover hint, and the accessible name
  onClick?: () => void;
  tooltipSide?: "top" | "right" | "bottom" | "left";
  framed?: boolean; // 1px hairline border
  active?: boolean; // toggle state; omit for a plain action
  // Colours the glyph for actions whose weight the default subtle glyph does
  // not carry. Omit for the default.
  tone?: "danger" | "success" | "warning";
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
  hoverIcon,
  tooltip,
  onClick,
  tooltipSide = "top",
  framed = false,
  active,
  tone,
  disabled = false,
  size = 24,
  iconSize = 14,
  className,
}: IconButtonProps) {
  const [hovered, setHovered] = useState(false);

  const HoverIcon = hoverIcon;
  const Glyph = hovered && HoverIcon ? HoverIcon : Icon;

  return (
    <Tooltip content={tooltip} side={tooltipSide}>
      <button
        type="button"
        className={cx(
          "icon-button",
          framed && "icon-button--framed",
          active && "icon-button--active",
          tone && `icon-button--tone-${tone}`,
          className,
        )}
        style={{ "--icon-button-size": `${size}px` } as CSSProperties}
        onClick={onClick}
        onMouseEnter={() => setHovered(true)}
        onMouseLeave={() => setHovered(false)}
        onFocus={() => setHovered(true)}
        onBlur={() => setHovered(false)}
        disabled={disabled}
        aria-label={tooltip}
        aria-pressed={active === undefined ? undefined : active}
      >
        <Glyph size={iconSize} />
      </button>
    </Tooltip>
  );
}
