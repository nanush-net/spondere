import {
  Collapsible,
  CollapsibleTrigger,
  CollapsibleContent,
} from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import type { ReactNode } from "react";
import { Chip } from "./Chip";

interface CollapsibleChipProps {
  header: ReactNode;
  children: ReactNode;
  defaultOpen?: boolean;
  className?: string;
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
}

// The collapsible form of the shared Chip shell. Radix Collapsible supplies the
// toggle behavior; the Chip supplies the shared box, so the static and
// collapsible forms cannot drift apart visually. The caret is owned here
// (it rotates on data-state); callers supply the header content and the
// expanded body.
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
    <Collapsible asChild defaultOpen={defaultOpen} open={open} onOpenChange={onOpenChange}>
      <Chip className={className}>
        <CollapsibleTrigger className="chip-header">
          <ChevronRight className="collapsible-chip-caret" size={12} />
          <span className="chip-header-content">{header}</span>
        </CollapsibleTrigger>
        <CollapsibleContent className="collapsible-chip-content">
          {children}
        </CollapsibleContent>
      </Chip>
    </Collapsible>
  );
}
