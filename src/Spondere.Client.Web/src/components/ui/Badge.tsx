import type { ReactNode } from "react";
import { Tooltip } from "./Tooltip";
import { cx } from "../../lib/cx";

// Badge tone - the semantic color. Maps to the Spondere palette tokens.
export type BadgeTone = "neutral" | "primary" | "info" | "detail" | "danger" | "warning";

// Badge shape - pill (fully rounded, for status/promoted) or tag (small radius,
// for the compact labels in the inspector).
export type BadgeShape = "tag" | "pill";

interface BadgeProps {
  children: ReactNode; // the label (a string, or a string + icon)
  tone?: BadgeTone;
  shape?: BadgeShape;
  tooltip?: ReactNode; // optional hover hint; uses the shared Tooltip
  tooltipSide?: "top" | "right" | "bottom" | "left";
  className?: string; // escape hatch for layout-only tweaks
}

// The shared badge. One component for every small label in the app: a mono,
// uppercase chip with a tone color and a shape. Give it a `tooltip` and it
// wraps itself in the shared Tooltip - callers never compose either primitive.
export function Badge({
  children,
  tone = "neutral",
  shape = "tag",
  tooltip,
  tooltipSide = "top",
  className,
}: BadgeProps) {
  const badgeClass = cx("badge", `badge--${tone}`, `badge--${shape}`, className);

  const node = <span className={badgeClass}>{children}</span>;

  if (tooltip === undefined) return node;

  // Badge hints are explanatory sentences - cap the width (badge.css).
  return (
    <Tooltip content={tooltip} side={tooltipSide} contentClassName="badge-tooltip">
      {node}
    </Tooltip>
  );
}
