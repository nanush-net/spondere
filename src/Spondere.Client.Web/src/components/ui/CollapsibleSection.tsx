import type { ReactNode } from "react";
import * as Collapsible from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import { cx } from "../../lib/cx";

interface CollapsibleSectionProps {
  // The section's heading, printed in its band.
  title: ReactNode;
  // How many items the section holds. Stays visible while folded, so a folded
  // section still says what is in it. When countLabel is set, the caption and
  // the number right-align as a group at the far edge of the band.
  count?: number;
  countLabel?: string;
  // Whether the band folds. A layout may mark a section as always open; the band
  // is the same band, without a caret and with the body always shown.
  collapsible?: boolean;
  // Open on first render. Read once, when the section mounts.
  defaultOpen?: boolean;
  // Whether the group holds at least one field that carries its own value, which
  // tints the heading with the affordance hue - a folded group then still answers
  // "is anything set in here". A group whose fields all inherit keeps the
  // ordinary heading color.
  marked?: boolean;
  // What sits at the far edge of the band: a small control that acts on the
  // section's contents. Rendered after the fold trigger, outside it, so a
  // click on the control does not fold the section.
  headerTrailing?: ReactNode;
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
// A sub-section is this same section, placed inside another one's body. Its band
// keeps the heading's size and the body indents one step further, so depth is read
// from the left edge rather than from a smaller, quieter heading - one primitive,
// one look, at any depth.
export function CollapsibleSection({
  title,
  count,
  countLabel,
  collapsible = true,
  defaultOpen = true,
  marked = false,
  headerTrailing,
  className,
  children,
}: CollapsibleSectionProps) {
  const rootClass = cx("section", className);
  const titleClass = cx("section__title", marked && "section__title--marked");

  // The heading's contents, shared by the fold trigger and by a band that cannot
  // fold, so the two render the same name in the same place.
  const heading = (
    <>
      <span className={titleClass}>{title}</span>
      {/* The count sits beside the name it counts, not at the far edge of the
          row: it is a property of this heading, and a figure stranded across the
          width reads as belonging to something else. */}
      {count !== undefined &&
        (countLabel ? (
          <span className="section__count-group">
            <span className="section__count-label">{countLabel}</span>
            <span className="section__count">{count}</span>
          </span>
        ) : (
          <span className="section__count">{count}</span>
        ))}
    </>
  );

  const trailing = headerTrailing && <div className="section__trailing">{headerTrailing}</div>;

  if (!collapsible) {
    return (
      <section className={rootClass}>
        <div className="section__band">
          {/* A section that cannot fold has no caret, but its heading still lines
              up with the headings above and below it. */}
          <ChevronRight className="section__caret section__caret--placeholder" size={12} />
          {heading}
          {trailing}
        </div>
        <div className="section__body">{children}</div>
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
          {trailing}
        </div>
        <Collapsible.Content className="section__body">{children}</Collapsible.Content>
      </section>
    </Collapsible.Root>
  );
}
