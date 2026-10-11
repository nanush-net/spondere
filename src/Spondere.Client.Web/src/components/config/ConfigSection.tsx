import * as Collapsible from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import type { ReactNode } from "react";

interface ConfigSectionProps {
  label: string;
  collapsible: boolean;
  // "section" is a top-level container; "subsection" is a nested group inside
  // one (the per-node groups of the Default container).
  variant?: "section" | "subsection";
  children: ReactNode;
}

// Class names per variant - one collapsible group, two visual weights.
const CLASSES = {
  section: {
    root: "config-section",
    trigger: "config-section-trigger",
    caret: "config-section-caret",
    label: "config-section-label",
    body: "config-section-body",
  },
  subsection: {
    root: "config-subsection",
    trigger: "config-subsection-trigger",
    caret: "config-subsection-caret",
    label: "config-subsection-label",
    body: "config-subsection-body",
  },
} as const;

// One config section (or subsection). A collapsible Radix group when marked
// collapsible; a plain block otherwise. The label comes from the layout
// override or falls back to the node display name (resolved by ConfigForm).
export function ConfigSection({
  label,
  collapsible,
  variant = "section",
  children,
}: ConfigSectionProps) {
  const cls = CLASSES[variant];

  if (!collapsible) {
    return (
      <div className={cls.root}>
        <span className={cls.label}>{label}</span>
        <div className={cls.body}>{children}</div>
      </div>
    );
  }

  return (
    <Collapsible.Root className={cls.root} defaultOpen>
      <Collapsible.Trigger className={cls.trigger}>
        <ChevronRight className={cls.caret} size={12} />
        <span className={cls.label}>{label}</span>
      </Collapsible.Trigger>
      <Collapsible.Content className={cls.body}>{children}</Collapsible.Content>
    </Collapsible.Root>
  );
}
