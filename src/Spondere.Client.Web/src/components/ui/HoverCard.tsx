import {
  HoverCard as RadixHoverCard,
  HoverCardTrigger,
  HoverCardPortal,
  HoverCardContent,
  HoverCardArrow,
} from "@radix-ui/react-hover-card";
import type { ReactNode } from "react";
import { cx } from "../../lib/cx";

interface HoverCardProps {
  children: ReactNode; // the trigger element (rendered via asChild)
  content: ReactNode; // the card body - a string or an element
  side?: "top" | "right" | "bottom" | "left";
  sideOffset?: number;
  contentClassName?: string; // extra class appended to the shared hover card style
}

// The shared hover card. A tooltip closes as soon as the pointer leaves its
// trigger, which makes long content unreadable; a hover card keeps the pointer
// inside its body, so the reader can move into the card, scroll it, and select
// text. The Radix primitive is composed here once so callers pass only the
// trigger and the content, never the five-part plumbing. Unlike the tooltip it
// needs no provider: hover card state lives on the card itself.
export function HoverCard({
  children,
  content,
  side = "right",
  sideOffset = 6,
  contentClassName,
}: HoverCardProps) {
  const contentClass = cx("spondere-hover-card-content", contentClassName);

  return (
    <RadixHoverCard openDelay={120} closeDelay={80}>
      <HoverCardTrigger asChild>{children}</HoverCardTrigger>
      <HoverCardPortal>
        <HoverCardContent className={contentClass} side={side} sideOffset={sideOffset}>
          {content}
          <HoverCardArrow className="spondere-hover-card-arrow" />
        </HoverCardContent>
      </HoverCardPortal>
    </RadixHoverCard>
  );
}
