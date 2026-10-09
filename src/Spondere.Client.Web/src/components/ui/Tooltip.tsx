import {
  Tooltip as RadixTooltip,
  TooltipTrigger,
  TooltipPortal,
  TooltipContent,
  TooltipArrow,
} from "@radix-ui/react-tooltip";
import type { ReactNode } from "react";

interface TooltipProps {
  children: ReactNode; // the trigger element (rendered via asChild)
  content: ReactNode; // the tooltip body - a string or an element
  side?: "top" | "right" | "bottom" | "left";
  sideOffset?: number;
  contentClassName?: string; // extra class appended to the shared tooltip style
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
}: TooltipProps) {
  const contentClass = contentClassName
    ? `spondere-tooltip-content ${contentClassName}`
    : "spondere-tooltip-content";

  return (
    <RadixTooltip>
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
