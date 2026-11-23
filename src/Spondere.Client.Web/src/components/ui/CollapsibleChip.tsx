import {
  Collapsible,
  CollapsibleTrigger,
  CollapsibleContent,
} from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import type { ReactNode } from "react";
import { cx } from "../../lib/cx";

interface CollapsibleChipProps {
  header: ReactNode;
  children: ReactNode;
  defaultOpen?: boolean;
  className?: string;
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
}

// Generic collapsible chip - the shared primitive for any small togglable
// chat info (thinking traces, tool calls, system messages). Radix Collapsible
// plus a composed header slot. The caret is owned by the primitive (rotates on
// data-state); callers supply the header content and the expanded body, so the
// same primitive is styled and constructed differently per use.
//
// header must be phrasing content (it lives inside the trigger button) - pass
// spans and icons, not divs. A tool call header, for example:
//   <><ToolIcon /> <span>{name}</span> <span className="...">{detail}</span></>
export function CollapsibleChip({
  header,
  children,
  defaultOpen = false,
  className,
  open,
  onOpenChange,
}: CollapsibleChipProps) {
  return (
    <Collapsible
      className={cx("collapsible-chip", className)}
      defaultOpen={defaultOpen}
      open={open}
      onOpenChange={onOpenChange}
    >
      <CollapsibleTrigger className="collapsible-chip-header">
        <ChevronRight className="collapsible-chip-caret" size={12} />
        <span className="collapsible-chip-header-content">{header}</span>
      </CollapsibleTrigger>
      <CollapsibleContent className="collapsible-chip-content">
        {children}
      </CollapsibleContent>
    </Collapsible>
  );
}
