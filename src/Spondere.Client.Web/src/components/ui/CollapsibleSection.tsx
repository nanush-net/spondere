import type { ReactNode } from "react";
import * as Collapsible from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import { cx } from "../../lib/cx";

interface CollapsibleSectionProps {
  // The section's heading, printed in its band.
  title: ReactNode;
  // How many items the section holds. Stays visible while folded, so a folded
  // section still says what is in it.
  count?: number;
  // Whether the band folds. A layout may mark a section as always open; the band
  // is the same band, without a caret and with the body always shown.
  collapsible?: boolean;
  // Open on first render. Read once, when the section mounts.
  defaultOpen?: boolean;
  // A group inside another section: the same band at the same size, indented one
  // step, so the nesting reads from the left edge rather than from a second
  // heading weight.
  nested?: boolean;
  // Whether the group holds at least one field that carries its own value, which
  // tints the heading with the affordance hue - a folded group then still answers
  // "is anything set in here". A group whose fields all inherit keeps the
  // ordinary heading color.
  marked?: boolean;
  // Room for contents that paint in the gutter beside them: a config field's
  // accent stripe sits outside the field, so the body has to leave it that much
  // room. Absent, the body sits flush with its heading.
  bodyInset?: boolean;
  className?: string;
  children: ReactNode;
}

// One section: a band carrying the heading, closed by a hairline, with the
// section's contents beneath it.
//
// A section is a divider-separated band, not a card. The surface already frames
// the items inside a section, and a frame around a frame would give every section
// the same weight as the content it holds - cards are for the items themselves.
//
// The heading is a name, not a machine label: the body face at body size in the
// ordinary text color, so a section heading outranks the content beneath it
// instead of reading as a quiet eyebrow above it.
//
// A sub-section is the same band one step in. It keeps the heading's size, so the
// nesting is read from the left edge rather than from a smaller, quieter heading -
// one primitive, one look, at two depths.
export function CollapsibleSection({
  title,
  count,
  collapsible = true,
  defaultOpen = true,
  nested = false,
  marked = false,
  bodyInset = false,
  className,
  children,
}: CollapsibleSectionProps) {
  const rootClass = cx("section", nested && "section--nested", className);
  const bodyClass = cx("section__body", bodyInset && "section__body--inset");
  const titleClass = cx("section__title", marked && "section__title--marked");

  // The heading's contents, shared by the fold trigger and by a band that cannot
  // fold, so the two render the same name in the same place.
  const heading = (
    <>
      <span className={titleClass}>{title}</span>
      {/* The count sits beside the name it counts, not at the far edge of the
          row: it is a property of this heading, and a figure stranded across the
          width reads as belonging to something else. */}
      {count !== undefined && <span className="section__count">{count}</span>}
    </>
  );

  if (!collapsible) {
    return (
      <section className={rootClass}>
        <div className="section__band">
          {/* A section that cannot fold has no caret, but its heading still lines
              up with the headings above and below it. */}
          <ChevronRight className="section__caret section__caret--placeholder" size={12} />
          {heading}
        </div>
        <div className={bodyClass}>{children}</div>
      </section>
    );
  }

  return (
    <Collapsible.Root asChild defaultOpen={defaultOpen}>
      <section className={rootClass}>
        <div className="section__band">
          {/* The whole band folds on a click, so the trigger fills it. */}
          <Collapsible.Trigger className="section__trigger">
            <ChevronRight className="section__caret" size={12} />
            {heading}
          </Collapsible.Trigger>
        </div>
        <Collapsible.Content className={bodyClass}>{children}</Collapsible.Content>
      </section>
    </Collapsible.Root>
  );
}
