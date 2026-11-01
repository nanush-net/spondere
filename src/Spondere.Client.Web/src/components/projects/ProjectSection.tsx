import * as Collapsible from '@radix-ui/react-collapsible';
import { ChevronRight } from 'lucide-react';
import type { ReactNode } from 'react';

interface ProjectSectionProps {
  title: string;
  // How many items the section holds. Stays visible while folded, so a folded
  // section still says what is in it.
  count?: number;
  // Open on first render. Every section is folded by default, so the surface
  // reads as a list of folds rather than a wall of content.
  defaultOpen?: boolean;
  children: ReactNode;
}

// One fold of the project detail surface. The fold is always visible, one click
// opens it, and the same click closes it - the same gesture everywhere on the
// surface, and the same caret every other fold in the app uses.
//
// The header is a name, not a machine label: the body face at body size in the
// ordinary text color, so a section heading outranks the content beneath it
// instead of reading as a quiet eyebrow above it.
//
// The header carries nothing but the fold and the count. An action that makes one
// of the section's items belongs with those items, in the body, where the new one
// will appear.
export function ProjectSection({
  title,
  count,
  defaultOpen = false,
  children,
}: ProjectSectionProps) {
  return (
    <section className="project-section">
      <Collapsible.Root defaultOpen={defaultOpen}>
        <header className="project-section-header">
          <Collapsible.Trigger className="project-section-trigger">
            <ChevronRight className="project-section-caret" size={12} />
            <span className="project-section-title">{title}</span>
            {/* The count sits beside the name it counts, not at the far edge of
                the row: it is a property of this heading, and a figure stranded
                across the width reads as belonging to something else. It rides
                inside the trigger so the whole header still folds on a click. */}
            {count !== undefined && <span className="project-section-count">{count}</span>}
          </Collapsible.Trigger>
        </header>
        <Collapsible.Content className="project-section-body">{children}</Collapsible.Content>
      </Collapsible.Root>
    </section>
  );
}
