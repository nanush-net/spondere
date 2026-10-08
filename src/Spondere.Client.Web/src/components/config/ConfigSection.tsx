import * as Collapsible from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import type { ReactNode } from "react";

interface ConfigSectionProps {
  label: string;
  collapsible: boolean;
  children: ReactNode;
}

// One config section. A collapsible Radix section when the layout marks it
// collapsible; a plain block otherwise. The label comes from the layout
// override or falls back to the node display name (resolved by ConfigForm).
export function ConfigSection({ label, collapsible, children }: ConfigSectionProps) {
  if (!collapsible) {
    return (
      <div className="config-section">
        <span className="config-section-label">{label}</span>
        <div className="config-section-body">{children}</div>
      </div>
    );
  }

  return (
    <Collapsible.Root className="config-section" defaultOpen>
      <Collapsible.Trigger className="config-section-trigger">
        <ChevronRight className="config-section-caret" size={12} />
        <span className="config-section-label">{label}</span>
      </Collapsible.Trigger>
      <Collapsible.Content className="config-section-body">
        {children}
      </Collapsible.Content>
    </Collapsible.Root>
  );
}
