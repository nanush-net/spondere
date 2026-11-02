import { useState, type ReactNode } from 'react';
import { ChevronDown, ChevronRight } from 'lucide-react';

interface ProjectSectionProps {
  title: string;
  // Open on first render. Every section is folded by default, so the surface
  // reads as a list of folds rather than a wall of content.
  defaultOpen?: boolean;
  children: ReactNode;
}

// One fold of the project detail surface. The fold is always visible, one click
// opens it, and the same click closes it - the same gesture everywhere on the
// surface.
export function ProjectSection({ title, defaultOpen = false, children }: ProjectSectionProps) {
  const [open, setOpen] = useState(defaultOpen);

  return (
    <section className="project-section">
      <button
        className="project-section-header"
        aria-expanded={open}
        onClick={() => setOpen((current) => !current)}
      >
        <span className="project-section-caret" aria-hidden="true">
          {open ? <ChevronDown size={12} /> : <ChevronRight size={12} />}
        </span>
        <span className="project-section-title">{title}</span>
      </button>
      {open && <div className="project-section-body">{children}</div>}
    </section>
  );
}
