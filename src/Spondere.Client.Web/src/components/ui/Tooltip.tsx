import {
  Tooltip as RadixTooltip,
  TooltipTrigger,
  TooltipPortal,
  TooltipContent,
  TooltipArrow,
} from "@radix-ui/react-tooltip";
import type { ReactNode } from "react";
import { cx } from "../../lib/cx";

interface TooltipProps {
  children: ReactNode; // the trigger element (rendered via asChild)
  content: ReactNode; // the tooltip body - a string or an element
  side?: "top" | "right" | "bottom" | "left";
  sideOffset?: number;
  contentClassName?: string; // extra class appended to the shared tooltip style
  // Pins the tooltip closed without unmounting the trigger. For a hint that must
  // not appear during an interaction the trigger itself drives - a connection
  // drag over a port - where removing the trigger would break that interaction.
  disabled?: boolean;
}

// The shared tooltip. One shape for every hover hint in the app: a Radix
// tooltip with the Spondere content + arrow styling. The Radix primitive is
// composed here once so callers pass only the trigger and the content, never
// the five-part plumbing. (TooltipProvider lives at the app root.)
export function Tooltip({
  children,
  content,
  side = "top",
  sideOffset = 4,
  contentClassName,
  disabled = false,
}: TooltipProps) {
  const contentClass = cx("spondere-tooltip-content", contentClassName);

  return (
    <RadixTooltip open={disabled ? false : undefined}>
      <TooltipTrigger asChild>{children}</TooltipTrigger>
      <TooltipPortal>
        <TooltipContent className={contentClass} side={side} sideOffset={sideOffset}>
          {content}
          <TooltipArrow className="spondere-tooltip-arrow" />
        </TooltipContent>
      </TooltipPortal>
    </RadixTooltip>
  );
}
